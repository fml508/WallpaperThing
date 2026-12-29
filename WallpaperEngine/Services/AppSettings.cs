using System;
using System.IO;
using System.Text.Json;

namespace WallpaperEngine.Services
{
    public class AppSettings
    {
        public string FolderPath { get; set; } =
            Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
        public int IntervalSeconds { get; set; } = 60;
        public bool Shuffle { get; set; }
        public bool DifferentPerMonitor { get; set; }
        public string Transition { get; set; } = "Áttűnés";

        public bool Muted { get; set; } = true;
        public bool ForegroundMute { get; set; } = true;
        public bool ForegroundSlideshow { get; set; } = true;
        public bool FullscreenSlideshow { get; set; }
        public bool FullscreenStopVideo { get; set; } = true;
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
