using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace WallpaperEngine.Services.Caching;

public readonly record struct CacheStats(long ResidentBytes, long ReservedBytes, long LimitBytes, int Entries,
    long Hits, long Misses, long DiskBytes, long Bypasses, int ActiveLeases, long RetiredBytes);

// One shared cache. All loads happen on background threads; a lease owns a
// separate seek position while keeping the immutable compressed bytes pinned.
public sealed class MediaRamCache
{
    // A committed region on Windows, not a file mapping. Each leased stream
    // uses SafeBuffer's lifetime checks. The finalizer is only a safety net.
    private sealed class NativeBlock : SafeBuffer
    {
        // Avoid retaining large test media in glibc's process heap. These
        // MAP_PRIVATE | MAP_ANONYMOUS values are for Linux x64 and arm64.
        private static readonly bool LinuxMapping = OperatingSystem.IsLinux() &&
            RuntimeInformation.ProcessArchitecture is Architecture.X64 or Architecture.Arm64;
        public long LongLength { get; }
        public NativeBlock(int length) : base(true)
        {
            LongLength = length;
            SetHandle(OperatingSystem.IsWindows()
                ? VirtualAlloc(IntPtr.Zero, (nuint)length, 0x3000, 0x04)
                : LinuxMapping ? mmap(IntPtr.Zero, (nuint)length, 3, 0x22, -1, 0)
                : Marshal.AllocHGlobal(length));
            if (IsInvalid) throw new OutOfMemoryException();
            Initialize((ulong)length);
        }
        protected override bool ReleaseHandle()
        {
            if (OperatingSystem.IsWindows()) return VirtualFree(handle, 0, 0x8000);
            if (LinuxMapping) return munmap(handle, (nuint)LongLength) == 0;
            Marshal.FreeHGlobal(handle);
            return true;
        }

        [DllImport("kernel32.dll", ExactSpelling = true)]
        private static extern IntPtr VirtualAlloc(IntPtr address, nuint bytes, uint type, uint protection);
        [DllImport("kernel32.dll", ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool VirtualFree(IntPtr address, nuint size, uint type);
        [DllImport("libc", ExactSpelling = true)]
        private static extern IntPtr mmap(IntPtr address, nuint size, int protection, int flags, int fd, long offset);
        [DllImport("libc", ExactSpelling = true)]
        private static extern int munmap(IntPtr address, nuint size);
    }

    private sealed class Entry
    {
        public required string Path;
        public required NativeBlock Data;
        public required DateTime Modified;
        public LinkedListNode<Entry>? IdleNode;
        public int Leases;
        public bool Retired;
    }
    private readonly object _gate = new();
    private readonly Dictionary<string, Entry> _entries = new(StringComparer.OrdinalIgnoreCase);
    private readonly LinkedList<Entry> _idle = new();
    private readonly SemaphoreSlim _loads = new(1,1);
    private readonly Func<long> _available;
    private long _retired, _resident, _reserved, _limit, _hits, _misses, _diskBytes, _bypasses;
    private byte[]? _chunk;
    private int _generation, _leases;
    public MediaRamCache(Func<long>? available = null) => _available = available ?? CacheSizeAdvisor.AvailableBytes;
    public CacheStats Stats
    {
        get { lock (_gate) return new(_resident,_reserved,_limit,_entries.Count,_hits,_misses,Interlocked.Read(ref _diskBytes),_bypasses,_leases,_retired); }
    }

    // A rotating playlist larger than an LRU cache can evict every entry
    // just before reuse. Admit a stable subset independent of shuffle order.
    private HashSet<string>? _plan;
    private (string Path, int Epoch)[]? _pending;
    private bool _warming, _pressure;
    private readonly StopPolicy _stop = new();
    internal StopStatus PlaybackStatus { get { lock (_gate) return _stop.Status(_pressure); } }

    internal void UpdatePlayback(bool allStopped, bool hard, CacheRetention retention, long now)
    {
        lock (_gate)
        {
            bool entering = allStopped && !_stop.Stopped;
            if (_stop.Update(allStopped, hard, retention, now)) ClearLocked();
            else if (entering) Invalidate(); // cancel queued and in-flight reads, retain completed entries
        }
    }

    private long _preloaded;
    internal long Preloaded { get { lock (_gate) return _preloaded; } }
    internal bool Warming { get { lock (_gate) return _warming; } }

    internal static HashSet<string> Plan(IEnumerable<FileInfo> files, long budget, CancellationToken ct)
    {
        var candidates = new List<(long Size, string Path)>();
        foreach (var file in files)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                long n = file.Length;
                if (n > 0 && n <= Math.Min(budget, 512 * CacheSizeAdvisor.MiB))
                    candidates.Add((n, file.FullName));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
        candidates.Sort((a,b) => a.Size != b.Size ? a.Size.CompareTo(b.Size)
            : StringComparer.OrdinalIgnoreCase.Compare(a.Path,b.Path));
        var selected = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in candidates)
        {
            ct.ThrowIfCancellationRequested();
            if (item.Size > budget) break;
            if (selected.Add(item.Path)) budget -= item.Size;
        }
        return selected;
    }

    internal void SetPlan(HashSet<string>? plan)
    {
        lock (_gate)
        {
            _plan = plan;
            Invalidate();
            if (plan != null)
                foreach (var e in _entries.Values.ToArray())
                    if (!plan.Contains(e.Path)) Retire(e);
        }
    }

    private void Invalidate()
    {
        _generation++;
        _pending = null;
    }

    // Only the most recent upcoming screen group waits behind the current read.
    internal void Preload(string[] files, int start, int count)
    {
        lock (_gate)
        {
            if (_suspendPreload || _stop.Stopped || _pressure || _limit == 0 || _plan == null || files.Length == 0) return;
            _pending = null;
            List<(string, int)>? next = null;
            for (int i = 0; i < Math.Min(count, files.Length); i++)
            {
                string path = files[(start+i) % files.Length];
                if (_plan.Contains(path) && !_entries.ContainsKey(path))
                    (next ??= new()).Add((path, _generation));
            }
            if (next == null) return;
            _pending = next.ToArray();
            if (_warming) return;
            _warming = true;
            _ = Task.Run(Warm);
        }
    }

    private void Warm()
    {
        while (true)
        {
            (string Path, int Epoch)[] batch;
            lock (_gate)
            {
                if (_pending == null) { _warming = false; return; }
                batch = _pending;
                _pending = null;
            }
            foreach (var job in batch)
            {
                lock (_gate) if (_pending != null || job.Epoch != _generation) break;
                try { Open(job.Path, default, job.Epoch)?.Dispose(); }
                catch (Exception ex) when (ex is ArgumentException or NotSupportedException or OutOfMemoryException) { }
            }
        }
    }

    private long _configured;
    private int _percent = 100;
    private bool _suspendPreload;
    internal long ConfiguredBytes { get { lock (_gate) return _configured; } }
    internal void Adjust(int percent, bool suspend)
    {
        lock (_gate)
        {
            percent = Math.Clamp(percent, 25, 100);
            if (_percent == percent && _suspendPreload == suspend) return;
            _percent = percent;
            _suspendPreload = suspend;
            // Keep the original file selection so restoring the budget needs no directory scan.
            _limit = _configured * percent / 100;
            Invalidate();
            EvictUntil(0);
        }
    }

    public void Configure(bool enabled, int limitMiB)
    {
        lock (_gate)
        {
            long limit = enabled && limitMiB > 0 ? CacheSizeAdvisor.ClampLimit(limitMiB)*CacheSizeAdvisor.MiB : 0;
            if (limit == _configured) return;
            _configured = limit;
            _limit = limit * _percent / 100; _plan = null; Invalidate();
            if (_limit == 0)
                foreach (var entry in _entries.Values.ToArray()) Retire(entry);
            EvictUntil(0);
        }
    }

    private const long Critical = 512 * CacheSizeAdvisor.MiB;
    private const long Low = 1024 * CacheSizeAdvisor.MiB;
    private const long Recovery = 1280 * CacheSizeAdvisor.MiB;

    public bool TrimForPressure()
    {
        long free = _available();
        lock (_gate)
        {
            if (free >= Recovery) _pressure = false;
            if (free >= Low) return false;
            _pressure = true;
            if (free < Critical)
            {
                // In-use data will be released only after the last reader closes.
                ClearLocked();
            }
            else
            {
                Invalidate();
                long reclaim = (_resident - _retired + 3) / 4;
                while (reclaim > 0 && _idle.First is { } node)
                {
                    reclaim -= node.Value.Data.LongLength;
                    Retire(node.Value);
                }
            }
            return true;
        }
    }

    private void ClearLocked()
    {
        Invalidate();
        foreach (var entry in _entries.Values.ToArray()) Retire(entry);
    }

    public void Clear()
    {
        lock (_gate) ClearLocked();
    }

    private void Retire(Entry e)
    {
        if (e.Retired) return;
        e.Retired = true;
        if (e.IdleNode?.List != null) _idle.Remove(e.IdleNode);
        e.IdleNode = null;
        if (_entries.TryGetValue(e.Path,out var current) && ReferenceEquals(current,e)) _entries.Remove(e.Path);
        if (e.Leases == 0) ReleaseData(e);
        else _retired += e.Data.LongLength;
    }
    private void ReleaseData(Entry e)
    {
        e.Data.Dispose();
        _resident -= e.Data.LongLength;
    }
    private void EvictUntil(long additional)
    {
        // Only unleased entries are on this list. O(1) removal, no sorting.
        while (_resident + _reserved + additional > _limit && _idle.First is { } oldest)
            Retire(oldest.Value);
    }
    private Stream Lease(Entry e)
    {
        var stream = new LeaseStream(e.Data, () =>
        {
            lock (_gate)
            {
                _leases--;
                if (--e.Leases == 0)
                {
                    if (e.Retired)
                    {
                        _retired -= e.Data.LongLength;
                        ReleaseData(e);
                    }
                    else _idle.AddLast(e.IdleNode ??= new LinkedListNode<Entry>(e));
                }
                EvictUntil(0);
            }
        });
        if (e.IdleNode?.List != null) _idle.Remove(e.IdleNode);
        e.Leases++;
        _leases++;
        return stream;
    }
    private sealed class LeaseStream : UnmanagedMemoryStream
    {
        private Action? _release;
        public LeaseStream(NativeBlock data, Action release) : base(data,0,data.LongLength,FileAccess.Read) => _release=release;
        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if (disposing) Interlocked.Exchange(ref _release,null)?.Invoke();
        }
    }

    // null means use normal file playback. Large files and pinned entries
    // never cause an allocation beyond the configured logical cache budget.
    public Stream? TryOpen(string file, CancellationToken ct) => Open(file, ct, null);

    private Stream? Open(string file, CancellationToken ct, int? epoch)
    {
        ct.ThrowIfCancellationRequested();
        bool warm = epoch.HasValue;
        int requested;
        lock (_gate)
        {
            requested = _generation;
            if (_stop.Stopped || _limit == 0 || (warm && epoch != _generation) || (_plan != null && !_plan.Contains(file)))
            { if (!warm) _bypasses++; return null; }
        }
        // Hits on one monitor need not queue behind a different slow cache fill.
        // On contention, recheck both metadata and ownership under the cache lock.
        if (warm) _loads.Wait(ct);
        else if (!_loads.Wait(0, ct))
        {
            try
            {
                var hit = new FileInfo(file);
                if (hit.Exists)
                {
                    long size = hit.Length;
                    var stamp = hit.LastWriteTimeUtc;
                    lock (_gate)
                        if (requested == _generation && _limit > 0 && _entries.TryGetValue(hit.FullName, out var cached) &&
                            cached.Data.LongLength == size && cached.Modified == stamp)
                        {
                            ct.ThrowIfCancellationRequested();
                            _hits++;
                            return Lease(cached);
                        }
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            // Direct streaming can begin even while another file is being read.
            lock (_gate) if (_plan != null) { _bypasses++; return null; }
            _loads.Wait(ct);
        }
        try
        {
            if (warm && epoch != Volatile.Read(ref _generation)) return null;
            string path=Path.GetFullPath(file);
            var info=new FileInfo(path);
            if (!info.Exists) { lock(_gate) if(_entries.TryGetValue(path,out var missing)) Retire(missing); return null; }
            long length=info.Length; DateTime modified=info.LastWriteTimeUtc;
            int generation;
            ct.ThrowIfCancellationRequested();
            lock (_gate)
            {
                if (requested != _generation || _stop.Stopped || (warm && epoch != _generation) || (_plan != null && !_plan.Contains(path))) return null;
                if (_entries.TryGetValue(path,out var entry))
                {
                    if (entry.Data.LongLength==length && entry.Modified==modified && _limit>0)
                    { if (warm) return null; _hits++; return Lease(entry); }
                    Retire(entry);
                }
                if (!warm)
                {
                    _misses++;
                    if (_plan != null && length > 8 * CacheSizeAdvisor.MiB)
                    { _bypasses++; return null; }
                }
                long free = _available();
                if (free >= Recovery) _pressure = false;
                if (_pressure || free < Low || length<=0 || length>512*CacheSizeAdvisor.MiB || length>_limit ||
                    free < length + Critical)
                { if (!warm) _bypasses++; return null; }
                if (_plan == null) EvictUntil(length);
                if (_resident+_reserved+length>_limit) { if (!warm) _bypasses++;return null; }
                _reserved+=length; generation=_generation;
            }
            NativeBlock? data = null;
            bool committed=false;
            try
            {
                data=new NativeBlock((int)length);
                using var input=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read,1,FileOptions.SequentialScan);
                using var output = new UnmanagedMemoryStream(data, 0, length, FileAccess.Write);
                // One small reusable buffer per cache, protected by _loads.
                var chunk = _chunk ??= new byte[256 * 1024];
                int offset=0;
                while(offset<length)
                {
                    ct.ThrowIfCancellationRequested();
                    if (generation != Volatile.Read(ref _generation)) return null;
                    int n=input.Read(chunk,0,(int)Math.Min(chunk.Length,length-offset));
                    if(n==0) throw new EndOfStreamException("Media changed during cache load.");
                    output.Write(chunk, 0, n);
                    offset+=n; Interlocked.Add(ref _diskBytes, n);
                }
                ct.ThrowIfCancellationRequested();
                info.Refresh();
                if(!info.Exists || info.Length!=length || info.LastWriteTimeUtc!=modified) return null;
                lock(_gate)
                {
                    if(generation!=_generation || _limit==0 || _resident+_reserved>_limit)
                    { if (!warm) _bypasses++; return null; }
                    var e=new Entry{Path=path,Data=data,Modified=modified};
                    ct.ThrowIfCancellationRequested();
                    _entries[path]=e;
                    Stream? result = null;
                    try
                    {
                        if (warm)
                        {
                            e.IdleNode = _idle.AddLast(e);
                            _preloaded++;
                        }
                        else result = Lease(e);
                    }
                    catch { _entries.Remove(path); throw; }
                    _resident+=length; _reserved-=length; committed=true;
                    return result;
                }
            }
            catch(IOException) { lock(_gate) if (!warm) _bypasses++; return null; }
            catch(UnauthorizedAccessException) { lock(_gate) if (!warm) _bypasses++; return null; }
            catch(OutOfMemoryException) { lock(_gate) if (!warm) _bypasses++; return null; }
            finally
            {
                if (!committed) data?.Dispose();
                lock(_gate) { if(!committed) _reserved-=length; EvictUntil(0); }
            }
        }
        catch(IOException) { lock(_gate) if (!warm) _bypasses++; return null; }
        catch(UnauthorizedAccessException) { lock(_gate) if (!warm) _bypasses++; return null; }
        finally { _loads.Release(); }
    }
}
