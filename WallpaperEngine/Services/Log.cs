using System;
using System.IO;
using System.Collections.Generic;

namespace WallpaperEngine.Services
{
    public static class Log
    {
        private static readonly string FilePath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "WallpaperThing", "log.txt");

        private static readonly object Gate = new();
        private static readonly Dictionary<string,(long Last,int Skipped)> Recent = new();

        public static void Write(string message)
        {
            try
            {
                lock (Gate)
                {
                    long now=Environment.TickCount64;
                    if (Recent.TryGetValue(message,out var last) && now-last.Last<30000)
                    {
                        Recent[message]=(last.Last,last.Skipped+1);
                        return;
                    }
                    if(Recent.Count>=128 && !Recent.ContainsKey(message)) Recent.Clear();
                    Recent[message]=(now,0);
                    if(last.Skipped>0) message += $" (ismétlődések kihagyva: {last.Skipped})";
                    Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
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
