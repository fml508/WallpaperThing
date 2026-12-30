using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;

namespace WallpaperEngine.Services.Caching;

public readonly record struct CacheStats(long ResidentBytes, long ReservedBytes, long LimitBytes, int Entries,
    long Hits, long Misses, long DiskBytes, long Bypasses, int ActiveLeases);

// One shared cache. All loads happen on background threads; a lease owns a
// separate seek position while keeping the immutable compressed bytes pinned.
public sealed class MediaRamCache
{
    private sealed class Entry
    {
        public required string Path;
        public required byte[] Data;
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
    private long _resident, _reserved, _limit, _hits, _misses, _diskBytes, _bypasses;
    private int _generation, _leases;
    public MediaRamCache(Func<long>? available = null) => _available = available ?? CacheSizeAdvisor.AvailableBytes;
    public CacheStats Stats
    {
        get { lock (_gate) return new(_resident,_reserved,_limit,_entries.Count,_hits,_misses,Interlocked.Read(ref _diskBytes),_bypasses,_leases); }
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
        if (e.Leases == 0) _resident -= e.Data.LongLength;
    }
    private void EvictUntil(long additional)
    {
        // Only unleased entries are on this list. O(1) removal, no sorting.
        while (_resident + _reserved + additional > _limit && _idle.First is { } oldest)
            Retire(oldest.Value);
    }
    private Stream Lease(Entry e)
    {
        if (e.IdleNode?.List != null) _idle.Remove(e.IdleNode);
        e.Leases++;
        _leases++;
        return new LeaseStream(e.Data, () =>
        {
            lock (_gate)
            {
                _leases--;
                if (--e.Leases == 0)
                {
                    if (e.Retired) _resident -= e.Data.LongLength;
                    else _idle.AddLast(e.IdleNode ??= new LinkedListNode<Entry>(e));
                }
                EvictUntil(0);
            }
        });
    }
    private sealed class LeaseStream : MemoryStream
    {
        private Action? _release;
        public LeaseStream(byte[] data, Action release) : base(data,0,data.Length,false,false) => _release=release;
        protected override void Dispose(bool disposing)
        {
            if (disposing) Interlocked.Exchange(ref _release,null)?.Invoke();
            base.Dispose(disposing);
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
            byte[] data;
            bool committed=false;
            try
            {
                // No uninitialized data escapes: publish only after reading every byte.
                data=GC.AllocateUninitializedArray<byte>((int)length);
                using var input=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read,65536,FileOptions.SequentialScan);
                int offset=0;
                while(offset<data.Length)
                {
                    ct.ThrowIfCancellationRequested();
                    if (generation != Volatile.Read(ref _generation)) return null;
                    int n=input.Read(data,offset,Math.Min(65536,data.Length-offset));
                    if(n==0) throw new EndOfStreamException("Media changed during cache load.");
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
                    _entries[path]=e; _resident+=length; _reserved-=length; committed=true;
                    return Lease(e);
                }
            }
            catch(IOException) { lock(_gate) _bypasses++; return null; }
            catch(UnauthorizedAccessException) { lock(_gate) _bypasses++; return null; }
            finally { lock(_gate) { if(!committed) _reserved-=length; EvictUntil(0); } }
        }
        catch(IOException) { lock(_gate) _bypasses++; return null; }
        catch(UnauthorizedAccessException) { lock(_gate) _bypasses++; return null; }
        finally { _loads.Release(); }
    }
}
