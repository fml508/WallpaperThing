using WallpaperEngine.Services.Performance;
using System;
using System.IO;
using System.Text.Json;
using WallpaperEngine.Services.Caching;
using WallpaperEngine.Services.Transitions;

namespace WallpaperEngine.Services
{
    // Novekvo szigorusag: tobb feltetel eseten a legnagyobb ervenyes
    public enum DecodeMode { Automatic, Hardware, Software }
    public enum PlaybackAction { Run, Mute, Pause, Stop, StopAndClear }

    public sealed record ApplicationRule(string Exe, PlaybackAction Action, bool HalfCache, bool Enabled = true);

    public class AppSettings
    {
        public string FolderPath { get; set; } =
            Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
        public int IntervalSeconds { get; set; } = 60;
        public bool Shuffle { get; set; }
        public bool DifferentPerMonitor { get; set; }
        public string Transition { get; set; } = "Áttűnés";
        public int TransitionDurationMs { get; set; } = 800;
        public MotionDirection TransitionDirection { get; set; } = MotionDirection.Default;
        // null = use all effects (legacy settings); an empty array = no effects.
        public string[]? RandomTransitionEffects { get; set; }

        public TransitionOptions GetTransitionOptions() => new(
            TransitionCatalog.Find(Transition).Name,
            TransitionCatalog.ClampDuration(TransitionDurationMs),
            TransitionCatalog.NormalizeDirection(TransitionDirection),
            TransitionCatalog.NormalizeRandomEffects(RandomTransitionEffects));

        public PerformanceProfile Profile { get; set; } = PerformanceProfile.Custom;
        [System.Text.Json.Serialization.JsonIgnore]
        public bool FirstRun { get; private set; }

        public bool MediaCacheEnabled { get; set; }
        public bool MediaCacheAuto { get; set; } = true;
        public int MediaCacheLimitMiB { get; set; } = 1024;
        public SnapshotMode VideoSnapshotMode { get; set; } = SnapshotMode.Memory;
        public int SnapshotMaxHeight { get; set; } = 1080;
        public DecodeMode VideoDecoderMode { get; set; }
        public bool Muted { get; set; } = true;
        public CacheRetention Retention { get; set; } = CacheRetention.Automatic;
        public PlaybackAction OnForeground { get; set; } = PlaybackAction.Stop;
        public PlaybackAction OnMaximized { get; set; } = PlaybackAction.Stop;
        public PlaybackAction OnFullscreen { get; set; } = PlaybackAction.StopAndClear;
        public PlaybackAction OnAudio { get; set; } = PlaybackAction.Mute;
        public PlaybackAction OnDisplayOff { get; set; } = PlaybackAction.StopAndClear;
        public bool FullscreenAllMonitors { get; set; }

        public bool EnglishUI { get; set; }
        public int UiTheme { get; set; }
        public bool? AdaptiveEnabled { get; set; }
        public ApplicationRule[] Rules { get; set; } = Array.Empty<ApplicationRule>();
        internal bool Adaptive => AdaptiveEnabled ?? Profile == PerformanceProfile.Automatic;

        internal static bool ValidRule(ApplicationRule? rule) =>
            rule != null && rule.Exe is { Length: > 4 and <= 200 } name &&
            name == name.Trim() && name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) &&
            name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 && Enum.IsDefined(rule.Action);

        internal bool ValidRules()
        {
            if (Rules == null || Rules.Length > 64) return false;
            var seen = new System.Collections.Generic.HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var rule in Rules)
                if (!ValidRule(rule) || !seen.Add(rule.Exe)) return false;
            return true;
        }

        private static string FilePath => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "WallpaperThing", "settings.json");

        internal static AppSettings? Parse(string json)
        {
            using var document = JsonDocument.Parse(json);
            var settings = document.RootElement.Deserialize<AppSettings>();
            if (settings == null) return null;
            if (!settings.ValidRules()) settings.Rules = Array.Empty<ApplicationRule>();
            // Old Stop was always destructive. Keep this for games/display sleep.
            // Short foreground and maximized-window stops inherit the new grace period.
            if (!document.RootElement.TryGetProperty(nameof(Retention), out _))
            {
                if (settings.OnFullscreen == PlaybackAction.Stop) settings.OnFullscreen = PlaybackAction.StopAndClear;
                if (settings.OnDisplayOff == PlaybackAction.Stop) settings.OnDisplayOff = PlaybackAction.StopAndClear;
            }
            if (!Enum.IsDefined(settings.Retention)) settings.Retention = CacheRetention.Automatic;
            if (!Enum.IsDefined(settings.OnForeground)) settings.OnForeground = PlaybackAction.Stop;
            if (!Enum.IsDefined(settings.OnMaximized)) settings.OnMaximized = PlaybackAction.Stop;
            if (!Enum.IsDefined(settings.OnFullscreen)) settings.OnFullscreen = PlaybackAction.StopAndClear;
            if (!Enum.IsDefined(settings.OnDisplayOff) || settings.OnDisplayOff == PlaybackAction.Mute)
                settings.OnDisplayOff = PlaybackAction.StopAndClear;
            if (settings.OnAudio is not (PlaybackAction.Run or PlaybackAction.Mute)) settings.OnAudio = PlaybackAction.Mute;
            return settings;
        }

        public static AppSettings Load()
        {
            try
            {
                var settings = Parse(File.ReadAllText(FilePath));
                if (settings != null)
                {
                    settings.IntervalSeconds = Math.Clamp(settings.IntervalSeconds, 1, 86400);
                    settings.Transition = TransitionCatalog.Find(settings.Transition).Name;
                    settings.TransitionDurationMs = TransitionCatalog.ClampDuration(settings.TransitionDurationMs);
                    settings.TransitionDirection = TransitionCatalog.NormalizeDirection(settings.TransitionDirection);
                    if (settings.RandomTransitionEffects != null)
                        settings.RandomTransitionEffects = TransitionCatalog.NormalizeRandomEffects(settings.RandomTransitionEffects);
                    settings.MediaCacheLimitMiB = settings.MediaCacheAuto && settings.MediaCacheLimitMiB == 0
                        ? 0 : CacheSizeAdvisor.ClampLimit(settings.MediaCacheLimitMiB);
                    if (!Enum.IsDefined(settings.VideoDecoderMode)) settings.VideoDecoderMode = DecodeMode.Automatic;
                    if (!Enum.IsDefined(settings.VideoSnapshotMode)) settings.VideoSnapshotMode = SnapshotMode.Memory;
                    if (settings.SnapshotMaxHeight is not (480 or 720 or 1080 or 1440 or 2160)) settings.SnapshotMaxHeight = 1080;
                    if (!Enum.IsDefined(settings.Profile)) settings.Profile = PerformanceProfile.Custom;
                    return settings;
                }
            }
            catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException)
            {
                // Elso inditaskor meg nincs beallitasfajl, ez nem hiba
                if (e is FileNotFoundException or DirectoryNotFoundException)
                    return new AppSettings { Profile = PerformanceProfile.Automatic, FirstRun = true };
                else
                    Log.Write($"Beallitasok betoltese sikertelen: {e.Message}");
            }
            return new AppSettings();
        }

        public AppSettings CopyForEditing()
        {
            var copy = (AppSettings)MemberwiseClone();
            copy.Rules = (ApplicationRule[])Rules.Clone();
            return copy;
        }

        public bool Save()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
                var json = JsonSerializer.Serialize(this);
                if (!File.Exists(FilePath) || File.ReadAllText(FilePath) != json)
                {
                    var temp = FilePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
                    try
                    {
                        File.WriteAllText(temp, json);
                        File.Move(temp, FilePath, overwrite: true);
                    }
                    finally { if (File.Exists(temp)) File.Delete(temp); }
                }
                FirstRun = false;
                return true;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                Log.Write($"Beallitasok mentese sikertelen: {e.Message}");
                return false;
            }
        }
    }
}
