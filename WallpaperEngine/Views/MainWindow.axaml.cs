using System;
using Avalonia.Controls;
using Avalonia.Platform;
using WallpaperEngine.Services;
using WallpaperEngine.ViewModels;

namespace WallpaperEngine.Views
{
    public partial class MainWindow : Window
    {
        // Null az elsődleges ablaknál, a többi monitor ablakánál a saját kijelzője
        private readonly Screen? _screen;

        public MainWindow()
        {
            InitializeComponent();
        }

        private MainWindow(Screen screen) : this()
        {
            _screen = screen;
        }

        protected override void OnOpened(EventArgs e)
        {
            base.OnOpened(e);

            var screen = _screen ?? Screens.Primary;
            if (screen != null)
                Cover(screen);

            if (_screen != null || DataContext is not MainWindowViewModel vm)
                return;

            int width = screen?.Bounds.Width ?? 1920;
            foreach (var other in Screens.All)
            {
                if (screen != null && other.Bounds == screen.Bounds) continue;

                width = Math.Max(width, other.Bounds.Width);
                new MainWindow(other) { DataContext = vm }.Show();
            }

            vm.TargetWidth = width;
            vm.Start();
        }

        private void Cover(Screen screen)
        {
            var b = screen.Bounds;
            Position = b.Position;
            Width = b.Width / screen.Scaling;
            Height = b.Height / screen.Scaling;

            var hwnd = TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
            if (OperatingSystem.IsWindows() && hwnd != IntPtr.Zero
                && !DesktopHost.Attach(hwnd, b.X, b.Y, b.Width, b.Height))
                Hide();
        }

        protected override void OnClosed(EventArgs e)
        {
            base.OnClosed(e);
            if (OperatingSystem.IsWindows())
                DesktopHost.RestoreWallpaper();
        }
    }
}
