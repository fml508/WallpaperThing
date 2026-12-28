using System;
using Avalonia.Controls;
using WallpaperEngine.Services;
using WallpaperEngine.ViewModels;

namespace WallpaperEngine.Views
{
    public partial class MainWindow : Window
    {
        public MainWindow()
        {
            InitializeComponent();
        }

        protected override void OnOpened(EventArgs e)
        {
            base.OnOpened(e);

            var screen = Screens.Primary;
            var hwnd = TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;

            if (screen != null)
            {
                Position = screen.Bounds.Position;
                Width = screen.Bounds.Width / screen.Scaling;
                Height = screen.Bounds.Height / screen.Scaling;

                if (OperatingSystem.IsWindows() && hwnd != IntPtr.Zero)
                {
                    var b = screen.Bounds;
                    if (!DesktopHost.Attach(hwnd, b.X, b.Y, b.Width, b.Height))
                        Hide();
                }
            }

            if (DataContext is MainWindowViewModel vm)
            {
                vm.TargetWidth = screen?.Bounds.Width ?? 1920;
                vm.Start();
            }
        }

        protected override void OnClosed(EventArgs e)
        {
            base.OnClosed(e);
            if (OperatingSystem.IsWindows())
                DesktopHost.RestoreWallpaper();
        }
    }
}
