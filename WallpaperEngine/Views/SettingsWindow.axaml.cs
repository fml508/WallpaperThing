using WallpaperEngine.Services.Performance;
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
            { PlaybackAction.Run, PlaybackAction.Pause, PlaybackAction.Stop, PlaybackAction.StopAndClear };
        private static readonly (CacheRetention Value, string Label)[] RetentionChoices =
        {
            (CacheRetention.Automatic, "Automatikus • 5 perc (ajánlott)"),
            (CacheRetention.Keep, "Megtartás időkorlát nélkül"),
            (CacheRetention.Immediate, "Azonnali ürítés"),
            (CacheRetention.OneMinute, "Ürítés 1 perc után"),
            (CacheRetention.FiveMinutes, "Ürítés 5 perc után"),
            (CacheRetention.FifteenMinutes, "Ürítés 15 perc után"),
            (CacheRetention.ThirtyMinutes, "Ürítés 30 perc után")
        };

        private CacheRetention SelectedRetention =>
            RetentionBox.SelectedIndex >= 0 ? RetentionChoices[RetentionBox.SelectedIndex].Value : CacheRetention.Automatic;

        private void UpdateRetentionHint()
        {
            RetentionBox.IsEnabled = CacheEnabledBox.IsChecked == true;
            RetentionHint.Text = !RetentionBox.IsEnabled ? "A gyorsítótár ki van kapcsolva. A teljesítménybeállításoknál engedélyezheted." :
                SelectedRetention switch
                {
                    CacheRetention.Automatic => "Ha 5 percen belül visszaváltasz, a háttér a már betöltött fájlokat használhatja. Az azonnali ürítés felülírja a várakozást.",
                    CacheRetention.Keep => "Ritkábban kell újraolvasni a fájlokat, de a tár leállítás után is RAM-ot foglal. Az azonnali ürítés ezt felülírja.",
                    CacheRetention.Immediate => "Minden leállításkor ürítünk. Folytatáskor a fájlokat újra be kell olvasni.",
                    _ => "Ha időben visszatérsz, a visszaszámlálás megszakad. Az azonnali ürítés felülírja a várakozást."
                };
        }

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
            LoadForm(mainVm.Settings, mainVm.SystemInfo);
        }

        private Machine _machine;
        private CacheAdvice? _folderAdvice;
        private bool _changing;
        private static readonly PerformanceProfile[] Profiles = {
            PerformanceProfile.Automatic, PerformanceProfile.Eco, PerformanceProfile.Balanced,
            PerformanceProfile.Fast, PerformanceProfile.Quality, PerformanceProfile.Custom
        };
        private PerformanceProfile Choice => ProfileBox.SelectedIndex >= 0
            ? Profiles[ProfileBox.SelectedIndex] : PerformanceProfile.Custom;

        internal void LoadForm(AppSettings settings, Machine machine)
        {
            _machine = machine;
            if (settings.FirstRun) Welcome.Text = "Üdv a WallpaperThingben!";
            PathTextBox.Text = settings.FolderPath;
            IntervalNumeric.Value = settings.IntervalSeconds;
            ShuffleCheckBox.IsChecked = settings.Shuffle;
            PerMonitorCheckBox.IsChecked = settings.DifferentPerMonitor;
            DecoderBox.ItemsSource = new[] { "Automatikus (ajánlott)", "Hardveres (GPU előnyben)", "Szoftveres (CPU)" };
            DecoderBox.SelectionChanged += (_, _) => DecoderHelp.Text = DecoderBox.SelectedIndex switch
            {
                1 => "Először a videokártyát próbálja használni (D3D11VA, DXVA2). Ha a gyorsítás nem elérhető, a VLC szoftveresen is dekódolhat.",
                2 => "Próbáld ki fekete kép vagy villódzás esetén. A processzor terhelése nőhet. A megjelenítés továbbra is használhatja a GPU-t.",
                _ => "A VLC választ a géped és a videó alapján. Az átmeneti állóképek külön készülnek. Mentéskor az aktuális videó újraindulhat."
            };
            DecoderBox.SelectedIndex = Enum.IsDefined(settings.VideoDecoderMode) ? (int)settings.VideoDecoderMode : 0;
            MutedCheckBox.IsChecked = settings.Muted;
            RetentionBox.ItemsSource = RetentionChoices.Select(c => c.Label).ToArray();
            RetentionBox.SelectedIndex = Math.Max(0, Array.FindIndex(RetentionChoices, c => c.Value == settings.Retention));
            RetentionBox.SelectionChanged += (_, _) => UpdateRetentionHint();
            ForegroundBox.SelectedIndex = (int)settings.OnForeground;
            MaximizedBox.SelectedIndex = (int)settings.OnMaximized;
            FullscreenBox.SelectedIndex = (int)settings.OnFullscreen;
            AudioBox.SelectedIndex = (int)settings.OnAudio;
            DisplayBox.SelectedIndex = System.Array.IndexOf(DisplayActions, settings.OnDisplayOff);
            FullscreenAllCheckBox.IsChecked = settings.FullscreenAllMonitors;
            var transition = settings.GetTransitionOptions();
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
            CacheEnabledBox.IsChecked = settings.MediaCacheEnabled;
            CacheAutoBox.IsChecked = settings.MediaCacheAuto;
            CacheLimitNumeric.Value = CacheSizeAdvisor.ClampLimit(settings.MediaCacheLimitMiB);
            SnapshotModeBox.ItemsSource = new[] {"Memóriában (kísérleti)", "Kompatibilitási mód (ideiglenes PNG)", "Azonnali váltás"};
            SnapshotModeBox.SelectedIndex = (int)settings.VideoSnapshotMode;
            SnapshotResolutionBox.ItemsSource = SnapshotHeights.Select(h => h+"p").ToArray();
            SnapshotResolutionBox.SelectedIndex = Math.Max(0,Array.IndexOf(SnapshotHeights,settings.SnapshotMaxHeight));
            ProfileBox.ItemsSource = Profiles.Select(Machine.Label).ToArray();
            ProfileBox.SelectedIndex = Array.IndexOf(Profiles, settings.Profile);
            ProfileBox.SelectionChanged += (_,_) => SelectProfile();
            CacheEnabledBox.PropertyChanged += (_,e) => { if(e.Property == CheckBox.IsCheckedProperty) Manual(); };
            CacheAutoBox.PropertyChanged += (_,e) => { if(e.Property == CheckBox.IsCheckedProperty) Manual(); };
            CacheLimitNumeric.ValueChanged += (_,_) => { if (CacheLimitNumeric.IsEnabled) Manual(); };
            SnapshotModeBox.SelectionChanged += (_,_) => Manual();
            SnapshotResolutionBox.SelectionChanged += (_,_) => Manual();
            PathTextBox.PropertyChanged += (_,e) =>
            {
                if (e.Property != TextBox.TextProperty) return;
                _advice?.Cancel();
                _folderAdvice = null;
                FolderStatus.Text = "A mappát mentéskor ellenőrizzük.";
                CacheAdviceText.Text = "Az új mappához kérj új felmérést.";
                UpdateCacheControls();
            };
            UpdateCacheControls();
            Opened += async (_,_) => await ShowAdviceAsync();
            Closed += (_,_) => { _closed=true; _advice?.Cancel(); };
        }

        private void Manual()
        {
            if (_changing) return;
            _changing = true;
            try { ProfileBox.SelectedIndex = Array.IndexOf(Profiles, PerformanceProfile.Custom); }
            finally { _changing = false; }
            UpdateCacheControls();
        }

        private void SelectProfile()
        {
            if (_changing) return;
            if (Choice == PerformanceProfile.Custom) Advanced.IsExpanded = true;
            else
            {
                var preset = new AppSettings();
                _machine.Apply(preset, Choice);
                _changing = true;
                try
                {
                    CacheEnabledBox.IsChecked = preset.MediaCacheEnabled;
                    CacheAutoBox.IsChecked = true;
                    SnapshotModeBox.SelectedIndex = (int)preset.VideoSnapshotMode;
                    SnapshotResolutionBox.SelectedIndex = Array.IndexOf(SnapshotHeights, preset.SnapshotMaxHeight);
                }
                finally { _changing = false; }
            }
            UpdateCacheControls();
        }

        private void UseAuto_Click(object? sender, RoutedEventArgs e) => ProfileBox.SelectedIndex = 0;
        private void Cancel_Click(object? sender, RoutedEventArgs e) => Close();
        private async void Rescan_Click(object? sender, RoutedEventArgs e)
        {
            if (_mainVm != null) _machine = _mainVm.ScanMachine();
            if (Choice == PerformanceProfile.Automatic) SelectProfile();
            else UpdateCacheControls();
            await ShowAdviceAsync();
        }

        private void UpdateCacheControls()
        {
            var (suggested, why) = _machine.Suggest();
            Recommended.Text = $"Javaslat a gépedhez • {Machine.Label(suggested)}";
            Reason.Text = why;
            MachineInfo.Text = $"{_machine.Threads} processzorszál • {_machine.Displays} kijelző • legfeljebb {_machine.Height}p\n" +
                (_machine.TotalMiB > 0 ? $"{_machine.FreeMiB:N0} MiB szabad • összesen {_machine.TotalMiB:N0} MiB" : "A fizikai memória adatai nem érhetők el.") +
                (_machine.Battery ? "\nAkkumulátoros vagy takarékos üzem." : "");
            bool auto = Choice == PerformanceProfile.Automatic;
            UseAuto.IsVisible = !auto;
            string description = _machine.Resolve(Choice) switch
            {
                PerformanceProfile.Eco => "Kevesebb memóriahasználat. A videók azonnal váltanak, a képek közötti effekt megmarad.",
                PerformanceProfile.Fast => "Gyakori váltásokhoz. Automatikus gyorsítótár és kisebb, 720p-s videóáttűnések.",
                PerformanceProfile.Balanced => "Mindennapi használatra. Automatikus gyorsítótár és 1080p-s videóáttűnések.",
                PerformanceProfile.Quality => $"Élesebb videóáttűnések legfeljebb {SnapshotResolutionBox.SelectedItem} felbontásban. Automatikus gyorsítótár, nagyobb memóriaigény.",
                _ => "A saját beállításaid maradnak érvényben. Lent külön módosíthatod a memóriát és a videóáttűnéseket."
            };
            ProfileInfo.Text = description;
            bool enabled = CacheEnabledBox.IsChecked == true;
            UpdateRetentionHint();
            CacheAutoBox.IsEnabled = enabled;
            ManualLimit.IsVisible = CacheLimitNumeric.IsEnabled = enabled && CacheAutoBox.IsChecked != true;
            SnapshotHelp.Text = SnapshotModeBox.SelectedIndex switch
            {
                1 => "Ha a videóáttűnés gyakran kimarad, próbáld ezt. A program egy ideiglenes képet ír a lemezre, majd törli.",
                2 => "Ha videó is van a váltásban, az effekt kimarad. Két kép között továbbra is használhatsz effektet.",
                _ => "Az átmenethez a program a memóriában készít képet. Ha a váltás gyakran kimarad, próbáld a kompatibilitási módot."
            };
            ResolutionPanel.IsVisible = SnapshotModeBox.SelectedIndex != 2;
            if (!enabled) Coverage.Text = "A program közvetlenül nyitja meg a fájlokat.";
            else if (_folderAdvice is { } a && a.MediaCount > 0)
            {
                var limit = CacheAutoBox.IsChecked == true ? a.RecommendedMiB : (int)(CacheLimitNumeric.Value ?? 0);
                Coverage.Text = limit == 0 ? "Most kevés a szabad memória, a gyorsítótár nem indul el." :
                    limit * CacheSizeAdvisor.MiB > a.AvailableBytes / 4 ? "Ez a keret a szabad memória több mint negyede. Ha lassul a gép, válaszd az automatikus keretet." :
                    limit * CacheSizeAdvisor.MiB >= a.MediaBytes ? "A keret fedezi a mappa méretét. Az 512 MiB feletti fájlok közvetlenül indulnak." :
                    "A kisebb fájlok kapnak elsőbbséget. A többit közvetlenül nyitjuk meg.";
            }
            else Coverage.Text = "";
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
                _folderAdvice = a;
                FolderStatus.Text = a.MediaCount == 0 ? "Ebben a mappában még nincs támogatott kép vagy videó. Válassz másikat, vagy később tölts le hátteret." :
                    $"{a.MediaCount} háttér • {a.MediaBytes/1048576d:N1} MiB";
                CacheAdviceText.Text = $"A mappához javasolt keret: {a.RecommendedMiB} MiB. Jelenleg érvényes: {(_mainVm?.MediaCache.Stats.LimitBytes ?? 0)/1048576} MiB.";
                UpdateCacheControls();
            }
            catch(Exception e) when(e is IOException or UnauthorizedAccessException or ArgumentException)
            { if (!ct.IsCancellationRequested) { _folderAdvice = null; FolderStatus.Text = CacheAdviceText.Text="A mappa nem olvasható. Válassz másik mappát."; UpdateCacheControls(); } }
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
            ErrorText.IsVisible = false;
            SettingsScroll.IsEnabled = SaveSettings.IsEnabled = false;
            _saving = true;
            try
            {
                _advice?.Cancel();
                string path = PathTextBox.Text?.Trim() ?? "";
                bool exists = await Task.Run(() => Directory.Exists(path));
                if (_closed || path != PathTextBox.Text?.Trim()) { return; }
                if (!exists)
                {
                    ErrorText.Text = "Válassz elérhető mappát a Tallózás gombbal.";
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
                        catch (OperationCanceledException) when (token.IsCancellationRequested) { return; }
                        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or ArgumentException)
                        { ErrorText.IsVisible = true; ErrorText.Text = "A mappa nem olvasható. Válassz másikat."; return; }
                        finally { _advice = null; }
                        if (CacheAutoBox.IsChecked != true || CacheEnabledBox.IsChecked != true)
                            cacheLimit = CacheSizeAdvisor.ClampLimit((int)(CacheLimitNumeric.Value ?? 1024));
                    }
                    if (_closed || path != PathTextBox.Text?.Trim()) { return; }
                    var draft = _mainVm.Settings.CopyForEditing();
                    draft.Profile = Choice;
                    draft.MediaCacheEnabled = CacheEnabledBox.IsChecked == true;
                    draft.MediaCacheAuto = CacheAutoBox.IsChecked == true;
                    draft.MediaCacheLimitMiB = cacheLimit;
                    draft.VideoSnapshotMode = Enum.IsDefined((SnapshotMode)SnapshotModeBox.SelectedIndex)
                        ? (SnapshotMode)SnapshotModeBox.SelectedIndex : SnapshotMode.Memory;
                    draft.SnapshotMaxHeight = SnapshotHeights[Math.Clamp(SnapshotResolutionBox.SelectedIndex,0,SnapshotHeights.Length-1)];
                    draft.FolderPath = path;
                    draft.IntervalSeconds = (int)(IntervalNumeric.Value ?? 60);
                    draft.Shuffle = ShuffleCheckBox.IsChecked == true;
                    draft.DifferentPerMonitor = PerMonitorCheckBox.IsChecked == true;
                    draft.Transition = TransitionCatalog.Find(TransitionComboBox.SelectedItem as string).Name;
                    draft.TransitionDurationMs = TransitionCatalog.ClampDuration((int)(TransitionDurationNumeric.Value ?? 800));
                    draft.TransitionDirection = TransitionCatalog.NormalizeDirection((MotionDirection)TransitionDirectionBox.SelectedIndex);
                    draft.RandomTransitionEffects = TransitionCatalog.NormalizeRandomEffects(
                        RandomEffectsPanel.Children.OfType<CheckBox>().Where(box => box.IsChecked == true)
                            .Select(box => box.Content as string ?? ""));
                    draft.VideoDecoderMode = (DecodeMode)Math.Clamp(DecoderBox.SelectedIndex, 0, 2);
                    draft.Muted = MutedCheckBox.IsChecked == true;
                    draft.Retention = SelectedRetention;
                    draft.OnForeground = (PlaybackAction)ForegroundBox.SelectedIndex;
                    draft.OnMaximized = (PlaybackAction)MaximizedBox.SelectedIndex;
                    draft.OnFullscreen = (PlaybackAction)FullscreenBox.SelectedIndex;
                    draft.OnAudio = (PlaybackAction)AudioBox.SelectedIndex;
                    draft.OnDisplayOff = DisplayActions[System.Math.Max(0, DisplayBox.SelectedIndex)];
                    draft.FullscreenAllMonitors = FullscreenAllCheckBox.IsChecked == true;
                    if (!draft.Save())
                    {
                        ErrorText.Text = "Nem sikerült menteni. A korábbi beállítások maradtak érvényben.";
                        ErrorText.IsVisible = true;
                        return;
                    }
                    _mainVm.ApplySavedSettings(_machine, draft);
                }
                if (System.OperatingSystem.IsWindows())
                    AutoStart.Set(AutoStartCheckBox.IsChecked == true);
                Close();
            }
            finally
            {
                _saving = false;
                if (!_closed) SettingsScroll.IsEnabled = SaveSettings.IsEnabled = true;
            }
        }
    }
}
