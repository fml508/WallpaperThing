using System;
using System.Collections.Concurrent;

using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace WallpaperEngine.Services.WallpaperSources;

// One shared gate per provider (including CDN/subdomains and redirects).
// A blocked source stays blocked when the online browser is closed/reopened.
public sealed class SourceRequestPolicy
{
    public static SourceRequestPolicy Shared { get; } = new();
    private readonly ConcurrentDictionary<string, State> _states = new(StringComparer.OrdinalIgnoreCase);
    private readonly TimeSpan _interval;
    private readonly TimeSpan _thumbnailInterval;
    private readonly TimeProvider _clock;

    private sealed class State
    {
        public readonly SemaphoreSlim Gate = new(1, 1);
        public readonly object Sync = new();
        public long? LastStart;
        public TimeSpan LastInterval;
        public TimeSpan Penalty;
        public bool Forbidden;
        public DateTimeOffset RetryUntil;
    }

    internal sealed record Entry(string Provider, long? Last, TimeSpan Spacing, TimeSpan Penalty,
        bool Forbidden, DateTimeOffset RetryUntil);
    internal Action? Restricted { get; set; }
    internal Entry[] Export()
    {
        var result=new System.Collections.Generic.List<Entry>();
        foreach(var pair in _states)
        {
            var s=pair.Value;
            lock(s.Sync) result.Add(new(pair.Key,s.LastStart,s.LastInterval,s.Penalty,s.Forbidden,s.RetryUntil));
        }
        return result.ToArray();
    }
    internal void Restore(Entry[]? entries)
    {
        if(entries==null) return;
        foreach(var item in entries)
            _states.TryAdd(item.Provider,new State { LastStart=item.Last, LastInterval=item.Spacing,
                Penalty=item.Penalty, Forbidden=item.Forbidden, RetryUntil=item.RetryUntil });
    }

    public SourceRequestPolicy(TimeSpan? interval = null, TimeProvider? clock = null, TimeSpan? thumbnailInterval = null)
    {
        _interval = interval ?? TimeSpan.FromSeconds(1);
        _thumbnailInterval = thumbnailInterval ?? interval ?? TimeSpan.FromMilliseconds(300);
        if (_interval < TimeSpan.Zero || _thumbnailInterval < TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(interval));
        _clock = clock ?? TimeProvider.System;
    }

    public string? GetBlockMessage(string provider)
    {
        if (!_states.TryGetValue(provider, out var state)) return null;
        lock (state.Sync)
        {
            if (state.Forbidden)
                return "HTTP 403 – a forrás megtagadta a hozzáférést. Az alkalmazás ebben a munkamenetben nem küld több kérést.";
            var remaining = state.RetryUntil - _clock.GetUtcNow();
            if (remaining > TimeSpan.Zero)
                return $"HTTP 429 – a forrás {Math.Ceiling(remaining.TotalSeconds):F0} másodpercig nem kérdezhető le.";
            return null;
        }
    }

    public async Task<HttpResponseMessage> SendAsync(string provider,
        Func<CancellationToken, Task<HttpResponseMessage>> send, CancellationToken ct, bool thumbnail = false)
    {
        var state = _states.GetOrAdd(provider, _ => new State());
        await state.Gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            var blocked = GetBlockMessage(provider);
            if (blocked != null) throw new HttpRequestException(blocked);
            var requested = thumbnail ? _thumbnailInterval : _interval;
            var interval = requested > state.Penalty ? requested : state.Penalty;
            if (state.LastStart is long last)
            {
                var spacing = interval > state.LastInterval ? interval : state.LastInterval;
                var delay = spacing - _clock.GetElapsedTime(last);
                if (delay > TimeSpan.Zero)
                    await Task.Delay(delay, _clock, ct).ConfigureAwait(false);
            }
            ct.ThrowIfCancellationRequested();
            lock(state.Sync)
            {
                state.LastStart = _clock.GetTimestamp();
                state.LastInterval = interval;
            }
            var response = await send(ct).ConfigureAwait(false);
            if (response.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.TooManyRequests)
            {
                lock (state.Sync)
                {
                    if (response.StatusCode == HttpStatusCode.Forbidden)
                        state.Forbidden = true;
                    else
                    {
                        // After a server-side limit, keep the same cooldown and
                        // slow subsequent requests for this provider in this session.
                        // A zero interval is reserved for offline test clients.
                        if (_interval > TimeSpan.Zero)
                        {
                            var seconds = Math.Max(1, Math.Min(5, state.Penalty.TotalSeconds * 2));
                            state.Penalty = TimeSpan.FromSeconds(seconds);
                        }
                        var now = _clock.GetUtcNow();
                        var retry = response.Headers.RetryAfter;
                        var delay = retry?.Delta ?? (retry?.Date is DateTimeOffset date
                            ? date - now : TimeSpan.FromSeconds(60));
                        // Missing, expired or zero values still get a conservative cooldown.
                        if (delay <= TimeSpan.Zero) delay = TimeSpan.FromSeconds(60);
                        state.RetryUntil = delay > DateTimeOffset.MaxValue - now
                            ? DateTimeOffset.MaxValue : now + delay;
                    }
                }
                var code = response.StatusCode;
                response.Dispose();
                Restricted?.Invoke();
                throw new HttpRequestException(GetBlockMessage(provider) ?? $"HTTP {(int)code}", null, code);
            }
            return response;
        }
        finally { state.Gate.Release(); }
    }
}
