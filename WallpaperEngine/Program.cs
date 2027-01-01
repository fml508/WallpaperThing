using Avalonia;
using LibVLCSharp.Shared;
using System;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using WallpaperEngine.Services;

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
            if (args.Length>0 && args[0]=="--wallpaper-ui")
            {
                Configure(AppBuilder.Configure<WallpaperEngine.Services.Panels.PanelApp>())
                    .StartWithClassicDesktopLifetime(args);
                return;
            }
            using var mutex = new System.Threading.Mutex(true, "WallpaperThing.SingleInstance", out bool first);
            if (!first) return;

            try
            {
                // A teljes projektben megmarad a beágyazott VLC; forrás-only ZIP esetén
                // a már hivatkozott VideoLAN.LibVLC.Windows NuGet natív fájljai használhatók.
                if (Assembly.GetExecutingAssembly().GetManifestResourceInfo("WallpaperEngine.libvlc.zip") != null)
                    Core.Initialize(EnsureVlcExtracted());
                else
                    Core.Initialize();
                BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
            }
            catch (Exception e)
            {
                Log.Write($"Vegzetes hiba: {e}");
                throw;
            }
        }

        // Verzionkent kulon mappa; a mappa csak teljes kicsomagolas utan kapja meg a vegleges nevet
        private static string EnsureVlcExtracted()
        {
            var asm = Assembly.GetExecutingAssembly();
            string root = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "WallpaperThing");
            string targetDir = Path.Combine(root, $"libvlc-{asm.GetName().Version}");

            if (!Directory.Exists(targetDir))
            {
                string tempDir = Path.Combine(root, "libvlc-temp");
                if (Directory.Exists(tempDir))
                    Directory.Delete(tempDir, true);

                using var stream = asm.GetManifestResourceStream("WallpaperEngine.libvlc.zip")
                    ?? throw new FileNotFoundException("Nem található a beágyazott WallpaperEngine.libvlc.zip!");
                using var archive = new ZipArchive(stream, ZipArchiveMode.Read);
                archive.ExtractToDirectory(tempDir);
                Directory.Move(tempDir, targetDir);
            }

            DeleteOldVlc(root, targetDir);
            return targetDir;
        }

        private static void DeleteOldVlc(string root, string current)
        {
            foreach (string dir in Directory.GetDirectories(root, "libvlc*"))
            {
                if (string.Equals(dir, current, StringComparison.OrdinalIgnoreCase)) continue;
                try
                {
                    Directory.Delete(dir, true);
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    Log.Write($"Regi LibVLC mappa nem torolheto: {dir} ({e.Message})");
                }
            }
        }

        // Avalonia configuration, don't remove; also used by visual designer.
        public static AppBuilder BuildAvaloniaApp()
            => Configure(AppBuilder.Configure<App>());

        private static AppBuilder Configure(AppBuilder builder) => builder
                .UsePlatformDetect()
                .With(new Win32PlatformOptions
                {
                    // Szoftveres rajzolas: az EGL osszeomlik, ha az Explorer elviszi az ablakot
                    RenderingMode = new[] { Win32RenderingMode.Software },
                    CompositionMode = new[] { Win32CompositionMode.RedirectionSurface }
                })
                .WithInterFont();
    }
}