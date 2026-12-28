using Avalonia;
using LibVLCSharp.Shared;
using System;
using System.IO;
using System.IO.Compression;
using System.Reflection;

namespace WallpaperEngine
{
    internal sealed class Program
    {
        // Initialization code. Don't use any Avalonia, third-party APIs or any
        // SynchronizationContext-reliant code before AppMain is called: things aren't initialized
        // yet and stuff might break.
        [STAThread]
        public static void Main(string[] args)
        {
            using var mutex = new System.Threading.Mutex(true, "WallpaperThing.SingleInstance", out bool first);
            if (!first) return;

            string vlcPath = EnsureVlcExtracted();
            Core.Initialize(vlcPath);

            BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        }

        private static string EnsureVlcExtracted()
        {
            string targetDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "WallpaperThing", "libvlc");

            string marker = Path.Combine(targetDir, "libvlc.dll");
            if (File.Exists(marker))
                return targetDir;

            Directory.CreateDirectory(targetDir);
            var asm = Assembly.GetExecutingAssembly();
            using var stream = asm.GetManifestResourceStream("WallpaperEngine.libvlc.zip")
                ?? throw new FileNotFoundException("Nem található a beágyazott WallpaperEngine.libvlc.zip!");

            using var archive = new ZipArchive(stream, ZipArchiveMode.Read);
            archive.ExtractToDirectory(targetDir, overwriteFiles: true);
            return targetDir;
        }

        // Avalonia configuration, don't remove; also used by visual designer.
        public static AppBuilder BuildAvaloniaApp()
            => AppBuilder.Configure<App>()
                .UsePlatformDetect()
                .With(new Win32PlatformOptions
                {
                    CompositionMode = new[] { Win32CompositionMode.RedirectionSurface }
                })
                .WithInterFont();
    }
}