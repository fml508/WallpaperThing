using System;
using System.IO;
using System.Text.Json;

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
                File.WriteAllText(FilePath, JsonSerializer.Serialize(this));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                Log.Write($"Beallitasok mentese sikertelen: {e.Message}");
            }
        }
    }
}
