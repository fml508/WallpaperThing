using System;
using System.Collections.Generic;

namespace WallpaperEngine.Services.WallpaperSources;

// Bounded memory only. Entries expire from insertion, not from repeated reads.
public sealed class TimedCache<TKey, TValue> where TKey : notnull
{
    private sealed record Entry(TKey Key, TValue Value, DateTimeOffset Expires, long Weight);
    private readonly Dictionary<TKey, LinkedListNode<Entry>> _entries = new();
    private readonly LinkedList<Entry> _expiry = new();
    private long _weight;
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
    private void RemoveNode(LinkedListNode<Entry> node)
    {
        _expiry.Remove(node);
        _entries.Remove(node.Value.Key);
        _weight -= node.Value.Weight;
    }

    public bool TryGet(TKey key, out TValue value)
    {
        lock (_sync)
        {
            if (_entries.TryGetValue(key, out var node))
            {
                var entry = node.Value;
                if (entry.Expires > _clock.GetUtcNow()) { value = entry.Value; return true; }
                RemoveNode(node);
            }
            value = default!;
            return false;
        }
    }

    public void Remove(TKey key)
    {
        lock (_sync)
            if (_entries.TryGetValue(key, out var node)) RemoveNode(node);
    }

    public void Set(TKey key, TValue value, long weight = 1)
    {
        if (weight <= 0 || weight > _maxWeight) return;
        lock (_sync)
        {
            var now = _clock.GetUtcNow();
            if (_entries.TryGetValue(key, out var existing)) RemoveNode(existing);
            while (_expiry.First is { } oldest &&
                (oldest.Value.Expires <= now || _entries.Count >= _maxEntries || _weight > _maxWeight - weight))
                RemoveNode(oldest);
            _entries[key] = _expiry.AddLast(new Entry(key, value, now + _ttl, weight));
            _weight += weight;
        }
    }
}
