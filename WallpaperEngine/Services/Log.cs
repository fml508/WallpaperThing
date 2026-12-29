using System;
using System.IO;

namespace WallpaperEngine.Services
{
    public static class Log
    {
        private static readonly string FilePath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "WallpaperThing", "log.txt");

        private static readonly object Gate = new();

        public static void Write(string message)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
                lock (Gate)
                {
                    // 1 MB felett ujrakezdjuk, hogy ne nojon vegtelenul
                    if (new FileInfo(FilePath) is { Exists: true, Length: > 1_000_000 })
                        File.Delete(FilePath);
                    File.AppendAllText(FilePath, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} {message}{Environment.NewLine}");
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
    }
}
