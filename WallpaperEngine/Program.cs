using Avalonia;
using System;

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

            BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        }

        // Avalonia configuration, don't remove; also used by visual designer.
        public static AppBuilder BuildAvaloniaApp()
            => AppBuilder.Configure<App>()
                .UsePlatformDetect()
                .With(new Win32PlatformOptions
                {
                    CompositionMode = new[] { Win32CompositionMode.RedirectionSurface }
                })
                .WithInterFont()
                .LogToTrace();
    }
}
