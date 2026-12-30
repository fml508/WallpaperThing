using System;
using System.IO;
using System.Text.Json;
using WallpaperEngine.Services.Caching;
using WallpaperEngine.Services.Transitions;

namespace WallpaperEngine.Services
{
    // Novekvo szigorusag: tobb feltetel eseten a legnagyobb ervenyes
    public enum PlaybackAction { Run, Mute, Pause, Stop }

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

        public bool MediaCacheEnabled { get; set; }
        public bool MediaCacheAuto { get; set; } = true;
        public int MediaCacheLimitMiB { get; set; } = 1024;
        public SnapshotMode VideoSnapshotMode { get; set; } = SnapshotMode.Memory;
        public int SnapshotMaxHeight { get; set; } = 1080;
        public bool Muted { get; set; } = true;
        public PlaybackAction OnForeground { get; set; } = PlaybackAction.Mute;
        public PlaybackAction OnMaximized { get; set; } = PlaybackAction.Stop;
        public PlaybackAction OnFullscreen { get; set; } = PlaybackAction.Stop;
        public PlaybackAction OnAudio { get; set; } = PlaybackAction.Mute;
        public PlaybackAction OnDisplayOff { get; set; } = PlaybackAction.Stop;
        public bool FullscreenAllMonitors { get; set; }

        private static string FilePath => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "WallpaperThing", "settings.json");

        public static AppSettings Load()
        {
            try
            {
                var settings = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath));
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
                    if (!Enum.IsDefined(settings.VideoSnapshotMode)) settings.VideoSnapshotMode = SnapshotMode.Memory;
                    if (settings.SnapshotMaxHeight is not (480 or 720 or 1080 or 1440 or 2160)) settings.SnapshotMaxHeight = 1080;
                    return settings;
                }
            }
            catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException)
            {
                // Elso inditaskor meg nincs beallitasfajl, ez nem hiba
                if (e is not (FileNotFoundException or DirectoryNotFoundException))
                    Log.Write($"Beallitasok betoltese sikertelen: {e.Message}");
            }
            return new AppSettings();
        }

        public void Save()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
                var json = JsonSerializer.Serialize(this);
                if (!File.Exists(FilePath) || File.ReadAllText(FilePath) != json)
                    File.WriteAllText(FilePath, json);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                Log.Write($"Beallitasok mentese sikertelen: {e.Message}");
            }
        }
    }
}
