namespace WallpaperEngine.Services.Caching;

// Persist explicit values, independent of the order of the labels in the UI.
public enum CacheRetention
{
    Automatic = 0, Keep = 1, Immediate = 2,
    OneMinute = 3, FiveMinutes = 4, FifteenMinutes = 5, ThirtyMinutes = 6
}

internal readonly record struct StopStatus(bool Stopped, bool Cleared, long? DueAt, bool UnderPressure);

// Called on the existing state tick. No delayed task can clear a resumed session.
internal sealed class StopPolicy
{
    private long? _since;
    private bool _cleared;
    internal bool Stopped => _since.HasValue;
    internal StopStatus Status(bool underPressure) => new(Stopped, _cleared, _dueAt, underPressure);
    private long? _dueAt;

    // Returns true exactly once per uninterrupted stop when a clear becomes due.
    internal bool Update(bool allStopped, bool hard, CacheRetention retention, long now)
    {
        if (!allStopped)
        {
            _since = _dueAt = null;
            _cleared = false;
            return false;
        }
        if (_cleared) return false;
        _since ??= now;
        int? minutes = hard ? 0 : retention switch
        {
            CacheRetention.Keep => null,
            CacheRetention.Immediate => 0,
            CacheRetention.OneMinute => 1,
            CacheRetention.FifteenMinutes => 15,
            CacheRetention.ThirtyMinutes => 30,
            _ => 5
        };
        _dueAt = _since + minutes * 60_000L;
        if (_dueAt is not long deadline || now < deadline) return false;
        _cleared = true;
        _dueAt = null;
        return true;
    }
}
