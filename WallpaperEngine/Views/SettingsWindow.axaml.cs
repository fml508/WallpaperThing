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
using WallpaperEngine.Services.Panels;

namespace WallpaperEngine.Views
{
    public partial class SettingsWindow : UserControl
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
            RetentionHint.Text = _english ? "Keeping files makes resume faster. Clear immediately to reclaim memory. Critical memory pressure overrides retention." : !RetentionBox.IsEnabled ? "A gyorsítótár ki van kapcsolva. A teljesítménybeállításoknál engedélyezheted." :
                SelectedRetention switch
                {
                    CacheRetention.Automatic => "Ha 5 percen belül visszaváltasz, a háttér a már betöltött fájlokat használhatja. Az azonnali ürítés felülírja a várakozást.",
                    CacheRetention.Keep => "Ritkábban kell újraolvasni a fájlokat, de a tár leállítás után is RAM-ot foglal. Az azonnali ürítés ezt felülírja.",
                    CacheRetention.Immediate => "Minden leállításkor ürítünk. Folytatáskor a fájlokat újra be kell olvasni.",
                    _ => "Ha időben visszatérsz, a visszaszámlálás megszakad. Az azonnali ürítés felülírja a várakozást."
                };
        }

        private readonly PanelClient? _mainVm;
        private static readonly int[] SnapshotHeights = {480,720,1080,1440,2160};
        private CancellationTokenSource? _advice;
        internal event Action? Finished;
        internal void Shutdown() { _closed=true; _advice?.Cancel(); StopPreview(); }
        private bool _english;
        private bool _saving, _closed;

        public SettingsWindow()
        {
            InitializeComponent();

            AutoStartCheckBox.IsVisible = System.OperatingSystem.IsWindows();
            if (System.OperatingSystem.IsWindows())
                AutoStartCheckBox.IsChecked = AutoStart.IsEnabled();
        }

        internal SettingsWindow(PanelClient mainVm) : this()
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
            _english=settings.EnglishUI;
            _machine = machine;
            if (settings.FirstRun || _mainVm?.FirstRun==true) Welcome.Text = _english ? "Welcome to WallpaperThing" : "Üdv a WallpaperThingben!";
            PathTextBox.Text = settings.FolderPath;
            IntervalNumeric.Value = settings.IntervalSeconds;
            ShuffleCheckBox.IsChecked = settings.Shuffle;
            PerMonitorCheckBox.IsChecked = settings.DifferentPerMonitor;
            DecoderBox.ItemsSource = _english ? new[] { "Automatic (recommended)", "Hardware preferred", "Software" } : new[] { "Automatikus (ajánlott)", "Hardveres (GPU előnyben)", "Szoftveres (CPU)" };
            DecoderBox.SelectionChanged += (_, _) => DecoderHelp.Text = _english ? "Automatic lets VLC choose. Try software for a black or flickering video. Software may use more CPU." : DecoderBox.SelectedIndex switch
            {
                1 => "Először a videokártyát próbálja használni (D3D11VA, DXVA2). Ha a gyorsítás nem elérhető, a VLC szoftveresen is dekódolhat.",
                2 => "Próbáld ki fekete kép vagy villódzás esetén. A processzor terhelése nőhet. A megjelenítés továbbra is használhatja a GPU-t.",
                _ => "A VLC választ a géped és a videó alapján. Az átmeneti állóképek külön készülnek. Mentéskor az aktuális videó újraindulhat."
            };
            DecoderBox.SelectedIndex = Enum.IsDefined(settings.VideoDecoderMode) ? (int)settings.VideoDecoderMode : 0;
            MutedCheckBox.IsChecked = settings.Muted;
            RetentionBox.ItemsSource = _english ? new[] { "Automatic • 5 minutes", "Keep", "Clear immediately", "1 minute", "5 minutes", "15 minutes", "30 minutes" } : RetentionChoices.Select(c => c.Label).ToArray();
            RetentionBox.SelectedIndex = Math.Max(0, Array.FindIndex(RetentionChoices, c => c.Value == settings.Retention));
            RetentionBox.SelectionChanged += (_, _) => UpdateRetentionHint();
            AdaptiveBox.SelectedIndex = settings.AdaptiveEnabled switch { true => 1, false => 2, _ => 0 };
            RuleAction.ItemsSource = _english ? new[] { "Keep playing", "Mute", "Pause", "Stop", "Stop and clear" } : ActionsHu;
            RuleAction.SelectedIndex = 0;
            _rules.Clear();
            _rules.AddRange(settings.Rules);
            RefreshRules();
            ForegroundBox.SelectedIndex = (int)settings.OnForeground;
            MaximizedBox.SelectedIndex = (int)settings.OnMaximized;
            FullscreenBox.SelectedIndex = (int)settings.OnFullscreen;
            AudioBox.SelectedIndex = (int)settings.OnAudio;
            DisplayBox.SelectedIndex = System.Array.IndexOf(DisplayActions, settings.OnDisplayOff);
            FullscreenAllCheckBox.IsChecked = settings.FullscreenAllMonitors;
            var transition = settings.GetTransitionOptions();
            TransitionComboBox.ItemsSource = TransitionCatalog.All.Select(d => _english ? d.Kind.ToString() : d.Name).ToArray();
            TransitionComboBox.SelectedIndex = Array.FindIndex(TransitionCatalog.All.ToArray(), d=>d.Name==transition.Name);
            TransitionDurationNumeric.Value = transition.DurationMs;
            TransitionDirectionBox.ItemsSource = _english ? new[] { "Default", "Left", "Right", "Up", "Down", "Random" } : new[] { "Alapértelmezett", "Balra", "Jobbra", "Felfelé", "Lefelé", "Véletlenszerű" };
            TransitionDirectionBox.SelectedIndex = (int)transition.Direction;
            var selected = TransitionCatalog.NormalizeRandomEffects(transition.RandomEffects);
            foreach (var effect in TransitionCatalog.Effects)
                RandomEffectsPanel.Children.Add(new CheckBox
                {
                    Tag = effect.Name, Content = _english ? effect.Kind.ToString() : effect.Name,
                    IsChecked = selected.Contains(effect.Name)
                });
            TransitionComboBox.SelectionChanged += (_, _) => UpdateTransitionControls();
            UpdateTransitionControls();
            CacheEnabledBox.IsChecked = settings.MediaCacheEnabled;
            CacheAutoBox.IsChecked = settings.MediaCacheAuto;
            CacheLimitNumeric.Value = CacheSizeAdvisor.ClampLimit(settings.MediaCacheLimitMiB);
            SnapshotModeBox.ItemsSource = _english ? new[] { "In memory", "Compatibility (temporary PNG)", "Instant" } : new[] {"Memóriában (kísérleti)", "Kompatibilitási mód (ideiglenes PNG)", "Azonnali váltás"};
            SnapshotModeBox.SelectedIndex = (int)settings.VideoSnapshotMode;
            SnapshotResolutionBox.ItemsSource = SnapshotHeights.Select(h => h+"p").ToArray();
            SnapshotResolutionBox.SelectedIndex = Math.Max(0,Array.IndexOf(SnapshotHeights,settings.SnapshotMaxHeight));
            ProfileBox.ItemsSource = Profiles.Select(p=>_english?p.ToString():Machine.Label(p)).ToArray();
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
            LanguageChoice.SelectedIndex = settings.EnglishUI ? 1 : 0;
            ThemeChoice.SelectedIndex = Math.Clamp(settings.UiTheme,0,2);
            Loaded += async (_,_) => await ShowAdviceAsync();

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
        private void Cancel_Click(object? sender, RoutedEventArgs e) => Finished?.Invoke();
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
            if (_english)
            {
                Recommended.Text = $"Recommended • {suggested}";
                Reason.Text = _machine.Battery ? "Battery or power saver active." : $"Free memory • {_machine.FreeMiB:N0} MiB";
                MachineInfo.Text = $"{_machine.Threads} threads • {_machine.Displays} displays • {_machine.Height}p • {_machine.TotalMiB:N0} MiB RAM";
                ProfileInfo.Text = _machine.Resolve(Choice) switch
                {
                    PerformanceProfile.Eco => "Minimal memory use. Video backgrounds switch instantly.",
                    PerformanceProfile.Fast => "720p transition frames for frequent changes.",
                    PerformanceProfile.Balanced => "1080p transitions for everyday use.",
                    PerformanceProfile.Quality => "Sharper transitions use more memory.",
                    _ => "Tune memory and transition quality manually."
                };
            }
            bool enabled = CacheEnabledBox.IsChecked == true;
            UpdateRetentionHint();
            CacheAutoBox.IsEnabled = enabled;
            ManualLimit.IsVisible = CacheLimitNumeric.IsEnabled = enabled && CacheAutoBox.IsChecked != true;
            SnapshotHelp.Text = _english ? "Memory avoids temporary files. Use compatibility mode if transitions fail. Instant skips video effects." : SnapshotModeBox.SelectedIndex switch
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
            if (_english)
            {
                Coverage.Text = enabled ? "Limits apply to compressed files. Large files can play directly." : "Files open directly.";
                if (_folderAdvice is { } advice)
                {
                    FolderStatus.Text = $"{advice.MediaCount} files • {advice.MediaBytes/1048576d:N1} MiB";
                    CacheAdviceText.Text = $"Recommended • {advice.RecommendedMiB} MiB";
                }
            }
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
                CacheAdviceText.Text = $"A mappához javasolt keret: {a.RecommendedMiB} MiB. Jelenleg érvényes: {(_mainVm?.Limit ?? 0)/1048576} MiB.";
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
            var definition = SelectedEffect;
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
            var folders = await TopLevel.GetTopLevel(this)!.StorageProvider.OpenFolderPickerAsync(
                new FolderPickerOpenOptions { Title = "Mappa kiválasztása" });

            if (folders.Count > 0 && folders[0].TryGetLocalPath() is { } path)
            { PathTextBox.Text = path; await ShowAdviceAsync(); }
        }

        private readonly System.Collections.Generic.List<ApplicationRule> _rules = new();
        private static readonly string[] ActionsHu = { "Fut tovább", "Némítás", "Szünet", "Leállítás", "Leállítás és ürítés" };
        private void RefreshRules()
        {
            RuleList.ItemsSource = _rules.Select(r => $"{(r.Enabled ? "" : "(Ki) ")}{r.Exe} • {ActionsHu[(int)r.Action]}" +
                (r.HalfCache ? " • fél keret" : "")).ToArray();
        }
        private void AddRule_Click(object? sender, RoutedEventArgs e)
        {
            var rule = new ApplicationRule(RuleExe.Text?.Trim() ?? "", (PlaybackAction)RuleAction.SelectedIndex,
                HalfCache.IsChecked == true, RuleEnabled.IsChecked == true);
            if (!AppSettings.ValidRule(rule)) { RuleNotice.Text = "Adj meg egy programnevet .exe végződéssel."; return; }
            int i = _rules.FindIndex(r => string.Equals(r.Exe, rule.Exe, StringComparison.OrdinalIgnoreCase));
            if (i >= 0) _rules[i] = rule;
            else if (_rules.Count < 64) _rules.Add(rule);
            else { RuleNotice.Text = "Legfeljebb 64 szabály adható meg."; return; }
            RefreshRules();
            RuleNotice.Text = "A lista módosult. A mentéshez kattints a Mentés és alkalmazás gombra.";
        }
        private void RemoveRule_Click(object? sender, RoutedEventArgs e)
        {
            int i = RuleList.SelectedIndex;
            if (i < 0 || i >= _rules.Count) return;
            _rules.RemoveAt(i);
            RefreshRules();
            RuleNotice.Text = "A törlés mentéskor lép életbe.";
        }
        private void RuleSelected(object? sender, SelectionChangedEventArgs e)
        {
            int i = RuleList.SelectedIndex;
            if (i < 0 || i >= _rules.Count) return;
            var r = _rules[i];
            RuleExe.Text = r.Exe;
            RuleAction.SelectedIndex = (int)r.Action;
            HalfCache.IsChecked = r.HalfCache;
            RuleEnabled.IsChecked = r.Enabled;
        }
        private void RunningChanged(object? sender, SelectionChangedEventArgs e)
        {
            if (RunningApps.SelectedItem is string name) RuleExe.Text = name;
        }
        private bool _readingApps;
        private async void RefreshApps_Click(object? sender, RoutedEventArgs e)
        {
            if (_readingApps || _closed) return;
            _readingApps = true;
            try
            {
                var names = await Task.Run(() =>
                {
                    var set = new System.Collections.Generic.SortedSet<string>(StringComparer.OrdinalIgnoreCase);
                    foreach (var proc in System.Diagnostics.Process.GetProcesses())
                    {
                        using (proc)
                        {
                            try
                            {
                                if (proc.MainWindowHandle != IntPtr.Zero && proc.Id != Environment.ProcessId)
                                    set.Add(proc.ProcessName + ".exe");
                            }
                            catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException) { }
                        }
                    }
                    return set.ToArray();
                });
                if (!_closed) RunningApps.ItemsSource = names;
            }
            catch (Exception) { if (!_closed) RuleNotice.Text = "A lista nem elérhető. Írd be a fájlnevet."; }
            finally { _readingApps = false; }
        }
        private async void BrowseApp_Click(object? sender, RoutedEventArgs e)
        {
            try
            {
                var files = await TopLevel.GetTopLevel(this)!.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
                {
                    Title = "Program kiválasztása", AllowMultiple = false,
                    FileTypeFilter = new[] { new FilePickerFileType("Program") { Patterns = new[] { "*.exe" } } }
                });
                if (!_closed && files.Count > 0) RuleExe.Text = files[0].Name;
            }
            catch (Exception) { if (!_closed) RuleNotice.Text = "Írd be a program fájlnevét."; }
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
                    draft.EnglishUI = LanguageChoice.SelectedIndex == 1;
                    draft.UiTheme = ThemeChoice.SelectedIndex;
                    draft.FolderPath = path;
                    draft.IntervalSeconds = (int)(IntervalNumeric.Value ?? 60);
                    draft.Shuffle = ShuffleCheckBox.IsChecked == true;
                    draft.DifferentPerMonitor = PerMonitorCheckBox.IsChecked == true;
                    draft.Transition = SelectedEffect.Name;
                    draft.TransitionDurationMs = TransitionCatalog.ClampDuration((int)(TransitionDurationNumeric.Value ?? 800));
                    draft.TransitionDirection = TransitionCatalog.NormalizeDirection((MotionDirection)TransitionDirectionBox.SelectedIndex);
                    draft.RandomTransitionEffects = TransitionCatalog.NormalizeRandomEffects(
                        RandomEffectsPanel.Children.OfType<CheckBox>().Where(box => box.IsChecked == true)
                            .Select(box => box.Tag as string ?? ""));
                    draft.VideoDecoderMode = (DecodeMode)Math.Clamp(DecoderBox.SelectedIndex, 0, 2);
                    draft.Muted = MutedCheckBox.IsChecked == true;
                    draft.Retention = SelectedRetention;
                    draft.AdaptiveEnabled = AdaptiveBox.SelectedIndex switch { 1 => true, 2 => false, _ => (bool?)null };
                    draft.Rules = _rules.ToArray();
                    draft.OnForeground = (PlaybackAction)ForegroundBox.SelectedIndex;
                    draft.OnMaximized = (PlaybackAction)MaximizedBox.SelectedIndex;
                    draft.OnFullscreen = (PlaybackAction)FullscreenBox.SelectedIndex;
                    draft.OnAudio = (PlaybackAction)AudioBox.SelectedIndex;
                    draft.OnDisplayOff = DisplayActions[System.Math.Max(0, DisplayBox.SelectedIndex)];
                    draft.FullscreenAllMonitors = FullscreenAllCheckBox.IsChecked == true;
                    if (!await _mainVm.Save(draft, AutoStartCheckBox.IsChecked == true))
                    {
                        ErrorText.Text = "Nem sikerült menteni. A korábbi beállítások maradtak érvényben.";
                        ErrorText.IsVisible = true;
                        return;
                    }
                    if (_closed) return;
                }
                Finished?.Invoke();
            }
            finally
            {
                _saving = false;
                if (!_closed) SettingsScroll.IsEnabled = SaveSettings.IsEnabled = true;
            }
        }
    }
}
