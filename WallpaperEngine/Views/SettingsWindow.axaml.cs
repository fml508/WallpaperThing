using System.IO;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using WallpaperEngine.Services;
using WallpaperEngine.ViewModels;

namespace WallpaperEngine.Views
{
    public partial class SettingsWindow : Window
    {
        private readonly MainWindowViewModel? _mainVm;

        public SettingsWindow()
        {
            InitializeComponent();

            AutoStartCheckBox.IsVisible = System.OperatingSystem.IsWindows();
            if (System.OperatingSystem.IsWindows())
                AutoStartCheckBox.IsChecked = AutoStart.IsEnabled();
        }

        public SettingsWindow(MainWindowViewModel mainVm) : this()
        {
            _mainVm = mainVm;
            PathTextBox.Text = mainVm.Settings.FolderPath;
            IntervalNumeric.Value = mainVm.Settings.IntervalSeconds;
            ShuffleCheckBox.IsChecked = mainVm.Settings.Shuffle;
            PerMonitorCheckBox.IsChecked = mainVm.Settings.DifferentPerMonitor;
            MutedCheckBox.IsChecked = mainVm.Settings.Muted;
            ForegroundMuteCheckBox.IsChecked = mainVm.Settings.ForegroundMute;
            ForegroundSlideshowCheckBox.IsChecked = mainVm.Settings.ForegroundSlideshow;
            FullscreenSlideshowCheckBox.IsChecked = mainVm.Settings.FullscreenSlideshow;
            FullscreenStopVideoCheckBox.IsChecked = mainVm.Settings.FullscreenStopVideo;
            FullscreenAllCheckBox.IsChecked = mainVm.Settings.FullscreenAllMonitors;
            TransitionComboBox.ItemsSource = new[]
            {
                "Nincs", "Áttűnés", "Csúsztatás", "Függőleges csúsztatás", "3D forgatás", "Véletlenszerű"
            };
            TransitionComboBox.SelectedItem = mainVm.Settings.Transition;
        }

        private async void BrowseButton_Click(object? sender, RoutedEventArgs e)
        {
            var folders = await StorageProvider.OpenFolderPickerAsync(
                new FolderPickerOpenOptions { Title = "Mappa kiválasztása" });

            if (folders.Count > 0 && folders[0].TryGetLocalPath() is { } path)
                PathTextBox.Text = path;
        }

        private void SaveButton_Click(object? sender, RoutedEventArgs e)
        {
            string path = PathTextBox.Text?.Trim() ?? "";
            if (!Directory.Exists(path))
            {
                ErrorText.IsVisible = true;
                return;
            }

            if (_mainVm != null)
            {
                _mainVm.Settings.FolderPath = path;
                _mainVm.Settings.IntervalSeconds = (int)(IntervalNumeric.Value ?? 60);
                _mainVm.Settings.Shuffle = ShuffleCheckBox.IsChecked == true;
                _mainVm.Settings.DifferentPerMonitor = PerMonitorCheckBox.IsChecked == true;
                _mainVm.Settings.Transition = TransitionComboBox.SelectedItem as string ?? "Áttűnés";
                _mainVm.Settings.Muted = MutedCheckBox.IsChecked == true;
                _mainVm.Settings.ForegroundMute = ForegroundMuteCheckBox.IsChecked == true;
                _mainVm.Settings.ForegroundSlideshow = ForegroundSlideshowCheckBox.IsChecked == true;
                _mainVm.Settings.FullscreenSlideshow = FullscreenSlideshowCheckBox.IsChecked == true;
                _mainVm.Settings.FullscreenStopVideo = FullscreenStopVideoCheckBox.IsChecked == true;
                _mainVm.Settings.FullscreenAllMonitors = FullscreenAllCheckBox.IsChecked == true;
                _mainVm.Settings.Save();
                _mainVm.Start();
            }
            if (System.OperatingSystem.IsWindows())
                AutoStart.Set(AutoStartCheckBox.IsChecked == true);
            Close();
        }
    }
}
