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
                desktop.MainWindow = new MainWindow
                {
                    DataContext = new MainWindowViewModel(),
                };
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

        private SettingsWindow? _settingsWindow;

        private void Next_Clicked(object? sender, System.EventArgs e)
        {
            var desktop = ApplicationLifetime as IClassicDesktopStyleApplicationLifetime;
            (desktop?.MainWindow?.DataContext as MainWindowViewModel)?.Next();
        }

        private void Pause_Clicked(object? sender, System.EventArgs e)
        {
            var desktop = ApplicationLifetime as IClassicDesktopStyleApplicationLifetime;
            if (desktop?.MainWindow?.DataContext is MainWindowViewModel vm && sender is NativeMenuItem item)
            {
                vm.TogglePause();
                item.IsChecked = vm.IsPaused;
            }
        }

        private void Settings_Clicked(object? sender, System.EventArgs e)
        {
            var desktop = ApplicationLifetime as IClassicDesktopStyleApplicationLifetime;
            var vm = desktop?.MainWindow?.DataContext as MainWindowViewModel;

            if (vm == null) return;

            if (_settingsWindow != null)
            {
                _settingsWindow.Activate();
                return;
            }

            _settingsWindow = new SettingsWindow(vm);
            _settingsWindow.Closed += (_, _) => _settingsWindow = null;
            _settingsWindow.Show();
        }

        private void Exit_Clicked(object? sender, System.EventArgs e)
        {
            if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            {
                desktop.Shutdown();
            }
        }


    }
}