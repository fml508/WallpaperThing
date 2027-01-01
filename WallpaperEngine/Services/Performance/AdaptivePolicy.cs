using System;

namespace WallpaperEngine.Services.Performance;

// Pure elapsed-time state machine. Hosts supply a monotonic clock and observations.
internal sealed class AdaptivePolicy
{
    private long? _low, _busy, _healthy;
    private long _nextStep;
    public int Percent { get; private set; } = 100;
    public bool Conserve { get; private set; }
    public string Reason { get; private set; } = "Normál működés";

    internal void Update(long now, long freeMiB, double cpu, double decode, bool battery)
    {
        bool low = freeMiB is >= 0 and < 1536;
        bool busy = cpu >= 85 || decode >= 90;
        bool healthy = (freeMiB < 0 || freeMiB >= 2048) && cpu < 70 && decode < 75 && !battery;
        if (low) _low ??= now; else _low = null;
        if (busy) _busy ??= now; else _busy = null;
        if (healthy) _healthy ??= now; else _healthy = null;

        if (low || battery || (_busy is long b && now-b >= 10000))
        {
            Conserve = true;
            Reason = low ? "Kevés szabad RAM" : battery ? "Akkumulátor vagy energiatakarékos mód" : "Tartós CPU- vagy videóterhelés";
            if (_low is long start && now-start >= 10000 && now >= _nextStep)
            {
                Percent = Math.Max(25, Percent-25);
                _nextStep = now+10000;
            }
        }
        else if (_healthy is long since && now-since >= 20000 && now >= _nextStep)
        {
            if (Percent < 100) { Percent += 25; _nextStep = now+10000; }
            Conserve = Percent < 100;
            Reason = Conserve ? "Gyorsítótár visszaállítása" : "Normál működés";
        }
        else if (Conserve) Reason = "Várakozás a terhelés csökkenésére";
    }

    internal static PlaybackAction Resolve(AppSettings settings, ApplicationRule? rule,
        bool foreground, bool maximized, bool fullscreen, bool audio, bool off, bool paused)
    {
        var result = paused ? PlaybackAction.Pause : PlaybackAction.Run;
        void Require(PlaybackAction action) { if (action > result) result = action; }
        if (rule != null && foreground) Require(rule.Action);
        else if (foreground) Require(settings.OnForeground);
        // The caller excludes only the matched foreground HWND from the coverage scan.
        if (maximized) Require(settings.OnMaximized);
        if (fullscreen) Require(settings.OnFullscreen);
        if (audio) Require(settings.OnAudio);
        if (off) Require(settings.OnDisplayOff);
        return result;
    }
}
