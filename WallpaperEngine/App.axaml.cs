using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Data.Core;
using Avalonia.Data.Core.Plugins;
using Avalonia.Markup.Xaml;
using System.Linq;
using WallpaperEngine.ViewModels;
using WallpaperEngine.Views;

namespace WallpaperEngine
{
    public partial class App : Application
    {
        public override void Initialize()
        {
            AvaloniaXamlLoader.Load(this);
        }

        public override void OnFrameworkInitializationCompleted()
        {
            if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            {
                // Avoid duplicate validations from both Avalonia and the CommunityToolkit. 
                // More info: https://docs.avaloniaui.net/docs/guides/development-guides/data-validation#manage-validationplugins
                DisableAvaloniaDataAnnotationValidation();
                desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;
                _wallpapers = new MainWindowViewModel();
                Avalonia.Threading.Dispatcher.UIThread.Post(_wallpapers.Start);
                if (_wallpapers.Settings.FirstRun)
                    Avalonia.Threading.Dispatcher.UIThread.Post(() => Settings_Clicked(null, System.EventArgs.Empty));
            }

            base.OnFrameworkInitializationCompleted();
        }

        private void DisableAvaloniaDataAnnotationValidation()
        {
            // Get an array of plugins to remove
            var dataValidationPluginsToRemove =
                BindingPlugins.DataValidators.OfType<DataAnnotationsValidationPlugin>().ToArray();

            // remove each entry found
            foreach (var plugin in dataValidationPluginsToRemove)
            {
                BindingPlugins.DataValidators.Remove(plugin);
            }
        }

        private bool _exiting;
        private MainWindowViewModel? _wallpapers;
        private SettingsWindow? _settingsWindow;
        private WallpaperBrowserWindow? _browserWindow;
        private PerformanceWindow? _performanceWindow;
        private void Performance_Clicked(object? sender, System.EventArgs e)
        {
            if (_exiting || _wallpapers == null) return;
            if (_performanceWindow != null) { _performanceWindow.Activate(); return; }
            _performanceWindow = new PerformanceWindow(_wallpapers.MediaCache);
            _performanceWindow.Closed += (_,_) => _performanceWindow = null;
            _performanceWindow.Show();
        }

        private void WallpaperBrowser_Clicked(object? sender, System.EventArgs e)
        {
            if (_exiting || _wallpapers == null) return;
            if (_browserWindow != null) { _browserWindow.Activate(); return; }
            _browserWindow = new WallpaperBrowserWindow(_wallpapers);
            _browserWindow.Closed += (_, _) => _browserWindow = null;
            _browserWindow.Show();
        }

        private void Next_Clicked(object? sender, System.EventArgs e)
        {
            _wallpapers?.Next();
        }

        private void Pause_Clicked(object? sender, System.EventArgs e)
        {
            if (_wallpapers != null && sender is NativeMenuItem item)
            {
                _wallpapers.TogglePause();
                item.IsChecked = _wallpapers.IsPaused;
            }
        }

        private void Settings_Clicked(object? sender, System.EventArgs e)
        {
            if (_exiting || _wallpapers == null) return;

            if (_settingsWindow != null)
            {
                _settingsWindow.Activate();
                return;
            }

            _settingsWindow = new SettingsWindow(_wallpapers);
            _settingsWindow.Closed += (_, _) => _settingsWindow = null;
            _settingsWindow.Show();
        }

        private async void Exit_Clicked(object? sender, System.EventArgs e)
        {
            if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            {
                if (_exiting) return;
                _exiting = true;
                _settingsWindow?.Close();
                _performanceWindow?.Close();
                if (_browserWindow != null)
                    await _browserWindow.CloseAndDrainAsync();
                if (_wallpapers != null)
                    await _wallpapers.ShutdownAsync();
                desktop.Shutdown();
            }
        }
    }
}