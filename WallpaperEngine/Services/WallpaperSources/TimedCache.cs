using System;
using System.Collections.Generic;
using System.Linq;

namespace WallpaperEngine.Services.WallpaperSources;

// Bounded memory only. Entries expire from insertion, not from repeated reads.
public sealed class TimedCache<TKey, TValue> where TKey : notnull
{
    private sealed record Entry(TValue Value, DateTimeOffset Expires, long Weight);
    private readonly Dictionary<TKey, Entry> _entries = new();
    private readonly object _sync = new();
    private readonly TimeSpan _ttl;
    private readonly int _maxEntries;
    private readonly long _maxWeight;
    private readonly TimeProvider _clock;

    public TimedCache(TimeSpan ttl, int maxEntries, long maxWeight = long.MaxValue, TimeProvider? clock = null)
    {
        if (ttl <= TimeSpan.Zero || maxEntries <= 0 || maxWeight <= 0) throw new ArgumentOutOfRangeException();
        _ttl = ttl; _maxEntries = maxEntries; _maxWeight = maxWeight;
        _clock = clock ?? TimeProvider.System;
    }
    public bool TryGet(TKey key, out TValue value)
    {
        lock (_sync)
        {
            if (_entries.TryGetValue(key, out var entry))
            {
                if (entry.Expires > _clock.GetUtcNow()) { value = entry.Value; return true; }
                _entries.Remove(key);
            }
            value = default!; return false;
        }
    }
    public void Remove(TKey key) { lock (_sync) _entries.Remove(key); }
    public void Set(TKey key, TValue value, long weight = 1)
    {
        if (weight <= 0 || weight > _maxWeight) return;
        lock (_sync)
        {
            var now = _clock.GetUtcNow();
            foreach (var old in _entries.Where(x => x.Value.Expires <= now).Select(x => x.Key).ToArray())
                _entries.Remove(old);
            _entries.Remove(key);
            while (_entries.Count >= _maxEntries || _entries.Values.Sum(x => x.Weight) > _maxWeight - weight)
                _entries.Remove(_entries.OrderBy(x => x.Value.Expires).First().Key);
            _entries[key] = new Entry(value, now + _ttl, weight);
        }
    }
}
