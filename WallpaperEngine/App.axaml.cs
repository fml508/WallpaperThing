using WallpaperEngine.Services.Panels;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Data.Core;
using Avalonia.Data.Core.Plugins;
using Avalonia.Markup.Xaml;
using System.Linq;
using WallpaperEngine.ViewModels;
using Panel=WallpaperEngine.Services.Panels.Panel;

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
                _panels = new PanelHost(_wallpapers);
                Avalonia.Threading.Dispatcher.UIThread.Post(_wallpapers.Start);
                if (_wallpapers.Settings.FirstRun)
                    Avalonia.Threading.Dispatcher.UIThread.Post(() => Settings_Clicked(null, System.EventArgs.Empty));
            }

            base.OnFrameworkInitializationCompleted();
        }

        internal static void DisableAvaloniaDataAnnotationValidation()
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
        private PanelHost? _panels;
        private void Performance_Clicked(object? sender, System.EventArgs e) => _panels?.Open(Panel.Performance);
        private void WallpaperBrowser_Clicked(object? sender, System.EventArgs e) => _panels?.Open(Panel.Browser);
        private void Home_Clicked(object? sender, System.EventArgs e) => _panels?.Open(Panel.Home);
        private void Settings_Clicked(object? sender, System.EventArgs e) => _panels?.Open(Panel.Settings);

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

        private async void Exit_Clicked(object? sender, System.EventArgs e)
        {
            if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            {
                if (_exiting) return;
                _exiting = true;
                if (_panels != null) await _panels.Stop();
                if (_wallpapers != null)
                    await _wallpapers.ShutdownAsync();
                desktop.Shutdown();
            }
        }
    }
}