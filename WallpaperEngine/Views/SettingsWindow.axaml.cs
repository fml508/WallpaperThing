using System.IO;
using System.Linq;
using System;
using System.Threading.Tasks;
using System.Threading;
using WallpaperEngine.Services.Caching;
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
        private static readonly int[] SnapshotHeights = {480,720,1080,1440,2160};
        private CancellationTokenSource? _advice;
        private bool _saving, _closed;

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
            CacheEnabledBox.IsChecked = mainVm.Settings.MediaCacheEnabled;
            CacheAutoBox.IsChecked = mainVm.Settings.MediaCacheAuto;
            CacheLimitNumeric.Value = CacheSizeAdvisor.ClampLimit(mainVm.Settings.MediaCacheLimitMiB);
            SnapshotModeBox.ItemsSource = new[] {"Memória (kísérleti, nincs PNG)", "Kompatibilitási (ideiglenes PNG)", "Videós átmenet kikapcsolva"};
            SnapshotModeBox.SelectedIndex = (int)mainVm.Settings.VideoSnapshotMode;
            SnapshotResolutionBox.ItemsSource = SnapshotHeights.Select(h => h+"p").ToArray();
            SnapshotResolutionBox.SelectedIndex = Math.Max(0,Array.IndexOf(SnapshotHeights,mainVm.Settings.SnapshotMaxHeight));
            CacheEnabledBox.PropertyChanged += (_,e) => { if(e.Property == CheckBox.IsCheckedProperty) UpdateCacheControls(); };
            CacheAutoBox.PropertyChanged += (_,e) => { if(e.Property == CheckBox.IsCheckedProperty) UpdateCacheControls(); };
            UpdateCacheControls();
            Opened += async (_,_) => await ShowAdviceAsync();
            Closed += (_,_) => { _closed=true; _advice?.Cancel(); };
        }

        private void UpdateCacheControls()
        {
            CacheAutoBox.IsEnabled = CacheEnabledBox.IsChecked == true;
            CacheLimitNumeric.IsEnabled = CacheEnabledBox.IsChecked == true && CacheAutoBox.IsChecked != true;
        }

        private async Task ShowAdviceAsync()
        {
            if (_closed || _saving) return;
            _advice?.Cancel();
            using var request = new CancellationTokenSource();
            _advice = request;
            var ct = request.Token;
            string folder=PathTextBox.Text?.Trim() ?? "";
            try
            {
                var a=await Task.Run(()=>CacheSizeAdvisor.Scan(folder,MainWindowViewModel.IsSupportedMedia,ct), ct);
                if(ct.IsCancellationRequested || folder!=PathTextBox.Text?.Trim()) return;
                CacheAdviceText.Text=$"{a.MediaCount} média • {a.MediaBytes/1048576d:F0} MiB\nJavasolt keret mentéskor: {(a.RecommendedMiB==0 ? "kikapcsolva" : a.RecommendedMiB+" MiB")} (szabad RAM: {a.AvailableBytes/1048576d:F0} MiB)" +
                    $"\nJelenlegi keret: {(_mainVm?.MediaCache.Stats.LimitBytes ?? 0)/1048576} MiB";
            }
            catch(Exception e) when(e is IOException or UnauthorizedAccessException or ArgumentException)
            { if (!ct.IsCancellationRequested) CacheAdviceText.Text="A mappa nem mérhető fel."; }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
            finally { if (ReferenceEquals(_advice, request)) _advice = null; }
        }
        private async void CacheAdvice_Click(object? sender,RoutedEventArgs e) => await ShowAdviceAsync();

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
            { PathTextBox.Text = path; await ShowAdviceAsync(); }
        }

        private async void SaveButton_Click(object? sender, RoutedEventArgs e)
        {
            if (_saving || _closed) return;
            _saving = true;
            _advice?.Cancel();
            string path = PathTextBox.Text?.Trim() ?? "";
            bool exists = await Task.Run(() => Directory.Exists(path));
            if (_closed || path != PathTextBox.Text?.Trim()) { _saving = false; return; }
            if (!exists)
            {
                _saving = false;
                ErrorText.IsVisible = true;
                return;
            }

            if (_mainVm != null)
            {
                int cacheLimit = CacheSizeAdvisor.ClampLimit((int)(CacheLimitNumeric.Value ?? 1024));
                if (CacheEnabledBox.IsChecked == true && CacheAutoBox.IsChecked == true)
                {
                    using var request = new CancellationTokenSource();
                    _advice = request;
                    var token = request.Token;
                    try { cacheLimit = (await Task.Run(()=>CacheSizeAdvisor.Scan(path, MainWindowViewModel.IsSupportedMedia, token), token)).RecommendedMiB; }
                    catch (OperationCanceledException) when (token.IsCancellationRequested) { _saving = false; return; }
                    catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or ArgumentException)
                    { CacheAdviceText.Text = "A médiamappa nem mérhető fel."; _saving=false; return; }
                    finally { _advice = null; }
                    if (CacheAutoBox.IsChecked != true || CacheEnabledBox.IsChecked != true)
                        cacheLimit = CacheSizeAdvisor.ClampLimit((int)(CacheLimitNumeric.Value ?? 1024));
                }
                if (_closed || path != PathTextBox.Text?.Trim()) { _saving=false; return; }
                _mainVm.Settings.MediaCacheEnabled = CacheEnabledBox.IsChecked == true;
                _mainVm.Settings.MediaCacheAuto = CacheAutoBox.IsChecked == true;
                _mainVm.Settings.MediaCacheLimitMiB = cacheLimit;
                _mainVm.Settings.VideoSnapshotMode = Enum.IsDefined((SnapshotMode)SnapshotModeBox.SelectedIndex)
                    ? (SnapshotMode)SnapshotModeBox.SelectedIndex : SnapshotMode.Memory;
                _mainVm.Settings.SnapshotMaxHeight = SnapshotHeights[Math.Clamp(SnapshotResolutionBox.SelectedIndex,0,SnapshotHeights.Length-1)];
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
