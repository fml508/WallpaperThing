using System.IO;
using System.Linq;
using WallpaperEngine.Services.Transitions;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using WallpaperEngine.Services;
using WallpaperEngine.ViewModels;

namespace WallpaperEngine.Views
{
    public partial class SettingsWindow : Window
    {
        private static readonly PlaybackAction[] DisplayActions =
            { PlaybackAction.Run, PlaybackAction.Pause, PlaybackAction.Stop };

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
            ForegroundBox.SelectedIndex = (int)mainVm.Settings.OnForeground;
            MaximizedBox.SelectedIndex = (int)mainVm.Settings.OnMaximized;
            FullscreenBox.SelectedIndex = (int)mainVm.Settings.OnFullscreen;
            AudioBox.SelectedIndex = (int)mainVm.Settings.OnAudio;
            DisplayBox.SelectedIndex = System.Array.IndexOf(DisplayActions, mainVm.Settings.OnDisplayOff);
            FullscreenAllCheckBox.IsChecked = mainVm.Settings.FullscreenAllMonitors;
            var transition = mainVm.Settings.GetTransitionOptions();
            TransitionComboBox.ItemsSource = TransitionCatalog.All.Select(d => d.Name).ToArray();
            TransitionComboBox.SelectedItem = transition.Name;
            TransitionDurationNumeric.Value = transition.DurationMs;
            TransitionDirectionBox.ItemsSource = new[] { "Alapértelmezett", "Balra", "Jobbra", "Felfelé", "Lefelé", "Véletlenszerű" };
            TransitionDirectionBox.SelectedIndex = (int)transition.Direction;
            var selected = TransitionCatalog.NormalizeRandomEffects(transition.RandomEffects);
            foreach (var effect in TransitionCatalog.Effects)
                RandomEffectsPanel.Children.Add(new CheckBox
                {
                    Content = effect.Name,
                    IsChecked = selected.Contains(effect.Name)
                });
            TransitionComboBox.SelectionChanged += (_, _) => UpdateTransitionControls();
            UpdateTransitionControls();
        }

        private void UpdateTransitionControls()
        {
            var definition = TransitionCatalog.Find(TransitionComboBox.SelectedItem as string);
            TransitionDurationNumeric.IsEnabled = definition.Kind != TransitionKind.None;
            TransitionDirectionBox.IsEnabled = definition.Directional;
            RandomEffectsExpander.IsEnabled = definition.Kind == TransitionKind.Random;
        }

        private void SelectAllTransitions_Click(object? sender, RoutedEventArgs e)
        {
            foreach (var box in RandomEffectsPanel.Children.OfType<CheckBox>()) box.IsChecked = true;
        }

        private void ClearTransitions_Click(object? sender, RoutedEventArgs e)
        {
            foreach (var box in RandomEffectsPanel.Children.OfType<CheckBox>()) box.IsChecked = false;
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
                _mainVm.Settings.Transition = TransitionCatalog.Find(TransitionComboBox.SelectedItem as string).Name;
                _mainVm.Settings.TransitionDurationMs = TransitionCatalog.ClampDuration((int)(TransitionDurationNumeric.Value ?? 800));
                _mainVm.Settings.TransitionDirection = TransitionCatalog.NormalizeDirection((MotionDirection)TransitionDirectionBox.SelectedIndex);
                _mainVm.Settings.RandomTransitionEffects = TransitionCatalog.NormalizeRandomEffects(
                    RandomEffectsPanel.Children.OfType<CheckBox>().Where(box => box.IsChecked == true)
                        .Select(box => box.Content as string ?? ""));
                _mainVm.Settings.Muted = MutedCheckBox.IsChecked == true;
                _mainVm.Settings.OnForeground = (PlaybackAction)ForegroundBox.SelectedIndex;
                _mainVm.Settings.OnMaximized = (PlaybackAction)MaximizedBox.SelectedIndex;
                _mainVm.Settings.OnFullscreen = (PlaybackAction)FullscreenBox.SelectedIndex;
                _mainVm.Settings.OnAudio = (PlaybackAction)AudioBox.SelectedIndex;
                _mainVm.Settings.OnDisplayOff = DisplayActions[System.Math.Max(0, DisplayBox.SelectedIndex)];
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
