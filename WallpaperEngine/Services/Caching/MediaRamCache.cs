using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;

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

    public void Configure(bool enabled, int limitMiB)
    {
        lock (_gate)
        {
            long limit = enabled && limitMiB > 0 ? CacheSizeAdvisor.ClampLimit(limitMiB)*CacheSizeAdvisor.MiB : 0;
            if (limit == _limit) return;
            _limit = limit; _generation++;
            if (_limit == 0)
                foreach (var entry in _entries.Values.ToArray()) Retire(entry);
            EvictUntil(0);
        }
    }

    public bool TrimForPressure()
    {
        if (_available() >= 512 * CacheSizeAdvisor.MiB) return false;
        lock (_gate)
        {
            _generation++;
            while (_idle.First is { } node) Retire(node.Value);
            return true;
        }
    }

    public void Clear()
    {
        lock (_gate)
        {
            _generation++;
            foreach (var entry in _entries.Values.ToArray()) Retire(entry);
        }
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
    public Stream? TryOpen(string file, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        lock (_gate) if (_limit==0) { _bypasses++; return null; }
        // Hits on one monitor need not queue behind a different slow cache fill.
        // On contention, recheck both metadata and ownership under the cache lock.
        if (!_loads.Wait(0, ct))
        {
            try
            {
                var hit = new FileInfo(file);
                if (hit.Exists)
                {
                    long size = hit.Length;
                    var stamp = hit.LastWriteTimeUtc;
                    lock (_gate)
                        if (_limit > 0 && _entries.TryGetValue(hit.FullName, out var cached) &&
                            cached.Data.LongLength == size && cached.Modified == stamp)
                        {
                            ct.ThrowIfCancellationRequested();
                            _hits++;
                            return Lease(cached);
                        }
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            _loads.Wait(ct);
        }
        try
        {
            string path=Path.GetFullPath(file);
            var info=new FileInfo(path);
            if (!info.Exists) { lock(_gate) if(_entries.TryGetValue(path,out var missing)) Retire(missing); return null; }
            long length=info.Length; DateTime modified=info.LastWriteTimeUtc;
            int generation;
            ct.ThrowIfCancellationRequested();
            lock (_gate)
            {
                if (_entries.TryGetValue(path,out var entry))
                {
                    if (entry.Data.LongLength==length && entry.Modified==modified && _limit>0)
                    { _hits++; return Lease(entry); }
                    Retire(entry);
                }
                _misses++;
                if (length<=0 || length>512*CacheSizeAdvisor.MiB || length>_limit ||
                    _available() < length+512*CacheSizeAdvisor.MiB)
                { _bypasses++; return null; }
                EvictUntil(length);
                if (_resident+_reserved+length>_limit) { _bypasses++;return null; }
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
                var chunk = _chunk ??= new byte[64 * 1024];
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
                    { _bypasses++; return null; }
                    var e=new Entry{Path=path,Data=data,Modified=modified};
                    ct.ThrowIfCancellationRequested();
                    _entries[path]=e;
                    Stream result;
                    try { result=Lease(e); }
                    catch { _entries.Remove(path); throw; }
                    _resident+=length; _reserved-=length; committed=true;
                    return result;
                }
            }
            catch(IOException) { lock(_gate) _bypasses++; return null; }
            catch(UnauthorizedAccessException) { lock(_gate) _bypasses++; return null; }
            catch(OutOfMemoryException) { lock(_gate) _bypasses++; return null; }
            finally
            {
                if (!committed) data?.Dispose();
                lock(_gate) { if(!committed) _reserved-=length; EvictUntil(0); }
            }
        }
        catch(IOException) { lock(_gate) _bypasses++; return null; }
        catch(UnauthorizedAccessException) { lock(_gate) _bypasses++; return null; }
        finally { _loads.Release(); }
    }
}
