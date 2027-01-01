using WallpaperEngine.Services.Performance;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Threading;
using WallpaperEngine.Services.Caching;
using WallpaperEngine.Services.Rendering;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using LibVLCSharp.Shared;
using WallpaperEngine.Services;
using WallpaperEngine.Views;

namespace WallpaperEngine.ViewModels
{
    public class MainWindowViewModel : ViewModelBase
    {
        private static readonly string[] ImageExtensions = { ".jpg", ".jpeg", ".png", ".bmp", ".webp" };
        private static readonly string[] VideoExtensions = { ".mp4", ".mkv", ".webm", ".mov", ".avi", ".wmv", ".m4v", ".gif" };

        private readonly DispatcherTimer _timer = new();
        private readonly DispatcherTimer _screenTimer = new() { Interval = TimeSpan.FromSeconds(1) };
        private readonly DispatcherTimer _stateTimer = new() { Interval = TimeSpan.FromMilliseconds(500) };
        private readonly List<MainWindow> _windows = new();
        private readonly Window _probe = new();
        private PixelRect[] _screens = Array.Empty<PixelRect>();
        private (bool Maximized, bool Fullscreen)[] _scans = Array.Empty<(bool, bool)>();
        private bool _shuttingDown;
        private bool _scanning;
        private int _scanId;
        private CancellationTokenSource? _scanCancellation;
        private Task _rebuild = Task.CompletedTask;
        private readonly LibVLC _libVlc;

        private string[] _files = Array.Empty<string>();
        private int _index;
        private bool _rebuilding;
        private int _shown;
        private string? _folder;
        private bool _shuffled;
        public MediaRamCache MediaCache { get; } = new();
        private FileSystemWatcher? _mediaWatcher;
        private int _libraryDirty = 1;
        private long _lastScan, _lastTrim;
        private bool _allStopped;
        private PlaybackAction[] _actions = Array.Empty<PlaybackAction>();
        private long _idleCheck, _nextCollection;
        public static bool IsSupportedMedia(string file) =>
            HasExtension(file, ImageExtensions) || IsVideo(file);

        private static bool HasExtension(string file, string[] extensions)
        {
            var ext = Path.GetExtension(file.AsSpan());
            foreach (var supported in extensions)
                if (ext.Equals(supported, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        public AppSettings Settings { get; private set; } = AppSettings.Load();

        public bool IsPaused { get; private set; }

        public Machine SystemInfo { get; private set; }
        private bool _initialBudget;

        public Machine ScanMachine()
        {
            var displays = _probe.Screens.All;
            return Machine.Read(displays.Select(x => x.Bounds.Height).DefaultIfEmpty(0).Max(), displays.Count);
        }

        public MainWindowViewModel()
        {
            SystemInfo = ScanMachine();
            if (Settings.Profile == PerformanceProfile.Automatic)
            {
                SystemInfo.Apply(Settings, Settings.Profile);
                _initialBudget = Settings.MediaCacheEnabled;
                Settings.MediaCacheLimitMiB = 0;
            }
            _libVlc = new LibVLC(
                "--no-video-title-show",
                "--no-osd",
                "--no-snapshot-preview"
            );

            _libVlc.Log += VideoDecoder.Observe;
            if (OperatingSystem.IsWindows())
                DisplayState.Watch();
            _timer.Tick += (_, _) => Next(force: false);
            _stateTimer.Tick += (_, _) => ApplyState();
            _screenTimer.Tick += (_, _) =>
            {
                _screenTimer.Stop();
                if (!_shuttingDown && !_rebuilding) _rebuild = RebuildWindowsAsync();
            };
            _probe.Screens.Changed += ScreensChanged;
        }

        private void ScreensChanged(object? sender, EventArgs args)
        {
            if (_shuttingDown) return;
            _screenTimer.Stop();
            _screenTimer.Start();
        }

        public static bool IsVideo(string file) =>
            HasExtension(file, VideoExtensions);

        // Inditaskor, mentes utan es ablak-ujraepiteskor is ez fut: a sor csak uj mappanal indul elolrol
        public void ApplySavedSettings(Machine machine, AppSettings saved)
        {
            Settings = saved;
            SystemInfo = machine;
            _initialBudget = saved.Profile == PerformanceProfile.Automatic && saved.MediaCacheEnabled && saved.MediaCacheLimitMiB == 0;
            Start();
        }

        public void Start()
        {
            if (_shuttingDown || _rebuilding) return;
            VideoDecoder.Requested = Settings.VideoDecoderMode;
            long priorLimit = MediaCache.ConfiguredBytes;
            MediaCache.Configure(Settings.MediaCacheEnabled, Settings.MediaCacheLimitMiB);
            if (Settings.VideoSnapshotMode != SnapshotMode.Memory) MemoryFrameProvider.Trim(true);
            bool changed = _folder != Settings.FolderPath;
            if (changed)
            {
                MediaCache.Clear();
                _folder = Settings.FolderPath;
                _files = Array.Empty<string>();
                _index = _shown = 0;
                WatchFolder(_folder);
            }
            if (_windows.Count == 0) CreateWindows();
            var interval = TimeSpan.FromSeconds(Settings.IntervalSeconds);
            if (_timer.Interval != interval) _timer.Interval = interval;
            if (!IsPaused && !_timer.IsEnabled) _timer.Start();
            _stateTimer.Start();
            ApplyState();

            if (priorLimit != MediaCache.ConfiguredBytes || _files.Length == 0 || _shuffled != Settings.Shuffle || _scanning)
                _ = ReloadAsync(restart: _files.Length == 0);
            else Show(_shown, force: true);
        }

        private int Step => Settings.DifferentPerMonitor ? Math.Max(1, _windows.Count) : 1;

        private void Show(int start, bool force)
        {
            if (_files.Length == 0) return;

            var options = Settings.GetTransitionOptions();
            for (int i = 0; i < _windows.Count; i++)
            {
                int offset = Settings.DifferentPerMonitor ? i : 0;
                string file = _files[(start + offset) % _files.Length];

                // Csak az elso ablak kap hangot, kulonben tobb monitoron visszhangozna
                _windows[i].ConfigureStorage(Settings.VideoSnapshotMode, _economy ? Math.Min(720, Settings.SnapshotMaxHeight) : Settings.SnapshotMaxHeight);
                if (force || !_windows[i].SlideshowBlocked)
                    _windows[i].ShowMedia(file, options, i == 0 && !Settings.Muted, Settings.VideoDecoderMode);
            }
            if (!_allStopped && !IsPaused && _windows.Any(w => !w.SlideshowBlocked))
                MediaCache.Preload(_files, start + Step >= _files.Length ? 0 : start + Step, Step);
        }

        // A teljes kepernyos es eloterben levo programok szabalyai, monitoronkent
        private LoadMonitor? _load;
        private ApplicationRule? _currentRule;
        private int _currentPercent = 100;
        private bool _gameHint;
        internal string RuleStatus
        {
            get
            {
                if(Settings.EnglishUI)
                {
                    var current = _currentRule is { } match ? $"{match.Exe} • {match.Action}" :
                        _gameHint ? "Fullscreen Direct3D hint" : "General rules";
                    return $"{current} • Budget: {_currentPercent}% • " +
                        (_load==null ? "Monitoring off" : _economy ? "Preload paused, transition frames up to 720p" : "Normal load");
                }
                string source = _currentRule is { } rule ? $"{rule.Exe} • {ActionLabel(rule.Action)} a fókuszváltásig" :
                    _gameHint ? "Windows teljes képernyős Direct3D-jelzés" : "Általános szabályok";
                return $"{source} • Keret: {_currentPercent}%\n" + (_load?.Status ?? "Automatikus terhelésfigyelés kikapcsolva") +
                    (_economy ? "\nElőtöltés szünetel, videós átmenetek legfeljebb 720p." : "");
            }
        }
        private bool _economy;
        private void ApplyState()
        {
            if (_shuttingDown || _rebuilding || !OperatingSystem.IsWindows()) return;

            // Explorer-ujrainditas utan uj ablakok kellenek, amint ujra van asztal
            if (_windows.Any(w => !w.IsAlive) && DesktopHost.IsShellRunning())
            {
                if (!_screenTimer.IsEnabled)
                {
                    Log.Write("A hatterablak elveszett, ujraepites");
                    _screenTimer.Start();
                }
                return;
            }

            bool displayOff = DisplayState.IsOff;
            bool screenStopped = displayOff && Settings.OnDisplayOff == PlaybackAction.StopAndClear;
            string? exe = null;
            var active = screenStopped || (Settings.Rules.Length == 0 && Settings.OnForeground == PlaybackAction.Run && Settings.OnFullscreen == PlaybackAction.Run) ? IntPtr.Zero : ForegroundMonitor.Active(out exe, Settings.Rules.Length > 0);
            bool foreground = active != IntPtr.Zero;
            ApplicationRule? rule = null;
            if (exe != null)
                foreach (var candidate in Settings.Rules)
                    if (candidate.Enabled && string.Equals(candidate.Exe,exe,StringComparison.OrdinalIgnoreCase))
                    { rule = candidate; break; }
            var game = rule == null && !screenStopped && Settings.OnFullscreen != PlaybackAction.Run &&
                ForegroundMonitor.Direct3DHint(active) ? active : IntPtr.Zero;
            if (!screenStopped && (Settings.OnMaximized != PlaybackAction.Run ||
                                   Settings.OnFullscreen != PlaybackAction.Run))
                ForegroundMonitor.ScanAll(_screens, _scans, rule == null ? IntPtr.Zero : active, game);
            else Array.Clear(_scans);
            bool anyMaximized = false, anyFullscreen = false;
            if (Settings.FullscreenAllMonitors)
                foreach (var state in _scans)
                {
                    anyMaximized |= state.Maximized;
                    anyFullscreen |= state.Fullscreen;
                }
            // A muted, silent player cannot be muted further.
            bool sound = !screenStopped && Settings.OnAudio != PlaybackAction.Run &&
                !(Settings.OnAudio == PlaybackAction.Mute && Settings.Muted) && AudioMonitor.IsOtherPlaying();

            bool allStopped = _windows.Count > 0;
            bool hard = false;
            for (int i = 0; i < _windows.Count; i++)
            {
                var action = AdaptivePolicy.Resolve(Settings, rule, foreground,
                    Settings.FullscreenAllMonitors ? anyMaximized : _scans[i].Maximized,
                    Settings.FullscreenAllMonitors ? anyFullscreen : _scans[i].Fullscreen,
                    sound, displayOff, IsPaused);

                _actions[i] = action;
                allStopped &= action >= PlaybackAction.Stop;
                hard |= action == PlaybackAction.StopAndClear;
            }

            // Resolve the shared cache before any window starts its next load.
            long now = Environment.TickCount64;
            if (Settings.Adaptive) (_load ??= new LoadMonitor()).Sample(now, allStopped);
            else { _load?.Dispose(); _load = null; }
            _economy = _load?.Policy.Conserve == true;
            int percent = Math.Min(rule?.HalfCache == true ? 50 : 100, _load?.Policy.Percent ?? 100);
            MediaCache.Adjust(percent, _economy);
            _currentRule = rule;
            _currentPercent = percent;
            _gameHint = game != IntPtr.Zero;
            MediaCache.UpdatePlayback(allStopped, hard, Settings.Retention, now);
            for (int i = 0; i < _windows.Count; i++)
                _windows[i].Apply(_actions[i]);
            if (allStopped && !_allStopped)
            {
                MemoryFrameProvider.Trim(true);
                _idleCheck = Environment.TickCount64 + 10000;
            }
            if (allStopped && _idleCheck != 0 && Environment.TickCount64 >= _idleCheck &&
                (MediaCache.PlaybackStatus is { Cleared: true } or { UnderPressure: true } || MediaCache.Stats.LimitBytes == 0) &&
                MemoryFrameProvider.ActiveDecoders == 0 && MainWindow.ActiveDecodes == 0 && !MediaCache.Warming &&
                MediaCache.Stats is { ActiveLeases: 0, ReservedBytes: 0 })
            {
                _idleCheck = 0;
                // After a prolonged stop there may be no further allocations to
                // trigger a full collection. Request one only for a large heap.
                if (Environment.TickCount64 >= _nextCollection &&
                    GC.GetGCMemoryInfo().TotalCommittedBytes >= 128 * CacheSizeAdvisor.MiB)
                {
                    _nextCollection = Environment.TickCount64 + 300000;
                    GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: false, compacting: false);
                }
            }
            _allStopped = allStopped;
            if (Environment.TickCount64 - _lastTrim >= 10000)
            {
                _lastTrim = Environment.TickCount64;
                MemoryFrameProvider.Trim(MediaCache.TrimForPressure());
            }
        }

        private static string ActionLabel(PlaybackAction action) => action switch
        {
            PlaybackAction.Mute => "Némítás", PlaybackAction.Pause => "Szünet",
            PlaybackAction.Stop => "Leállítás", PlaybackAction.StopAndClear => "Leállítás és ürítés",
            _ => "Fut tovább"
        };

        public void TogglePause()
        {
            if (_shuttingDown) return;
            IsPaused = !IsPaused;
            if (IsPaused) _timer.Stop();
            else _timer.Start();

            ApplyState();
        }

        public void Next(bool force = true)
        {
            if (_shuttingDown || _rebuilding || _scanning) return;
            if (!force && _windows.Count > 0 && _windows.All(w => w.SlideshowBlocked)) return;
            // Avoid restarting a slow video preparation on every automatic tick.
            if (!force && _windows.Any(w => !w.SlideshowBlocked && w.IsTransitioning)) return;

            if (_index >= _files.Length)
            {
                long elapsed = Environment.TickCount64 - _lastScan;
                if (Volatile.Read(ref _libraryDirty) != 0 || elapsed >= 300000 ||
                    (_files.Length == 0 && (force || elapsed >= 15000)))
                {
                    _ = ReloadAsync(restart: true, force: force);
                    return;
                }
                else if (Settings.Shuffle)
                    Random.Shared.Shuffle(_files);
                _index = 0;
            }
            if (_files.Length == 0) return;

            _shown = _index;
            Show(_shown, force);
            _index += Step;
        }

        public async Task ShutdownAsync()
        {
            if (_shuttingDown) return;
            _shuttingDown = true;
            _load?.Dispose();
            _timer.Stop();
            _screenTimer.Stop();
            _stateTimer.Stop();
            _probe.Screens.Changed -= ScreensChanged;
            _scanCancellation?.Cancel();
            _mediaWatcher?.Dispose();
            if (OperatingSystem.IsWindows()) DisplayState.Stop();
            await _rebuild;
            await CloseWindowsAsync();
            _probe.Close();
            MemoryFrameProvider.Trim(true);
            _libVlc.Log -= VideoDecoder.Observe;
            _libVlc.Dispose();
            MediaCache.Clear();
            if (OperatingSystem.IsWindows())
                DesktopHost.RestoreWallpaper();
        }

        private void CreateWindows()
        {
            foreach (var screen in _probe.Screens.All)
            {
                var window = new MainWindow(screen, _libVlc, MediaCache);
                _windows.Add(window);
                window.Show();
            }
            _screens = _windows.Select(w => w.ScreenBounds).ToArray();
            _scans = new (bool, bool)[_screens.Length];
            _actions = new PlaybackAction[_screens.Length];
        }

        private async Task CloseWindowsAsync()
        {
            foreach (var window in _windows.ToArray())
                await window.ShutdownAsync();
            _windows.Clear();
        }

        private async Task RebuildWindowsAsync()
        {
            _screenTimer.Stop();
            if (_rebuilding) return;

            _rebuilding = true;
            _scanCancellation?.Cancel();
            try
            {
                await CloseWindowsAsync();
                if (!_shuttingDown) CreateWindows();
            }
            finally { _rebuilding = false; }
            if (!_shuttingDown) Start();
        }

        // A letöltések ugyanabba a médiamappába kerülnek, mint a meglévő fájlok.
        public bool IsInMediaFolder(string path)
        {
            try
            {
                var folder = Path.TrimEndingDirectorySeparator(Path.GetFullPath(Settings.FolderPath));
                var parent = Path.GetDirectoryName(Path.GetFullPath(path));
                return string.Equals(folder, parent, StringComparison.OrdinalIgnoreCase) && File.Exists(path);
            }
            catch (Exception e) when (e is IOException or ArgumentException or UnauthorizedAccessException)
            {
                return false;
            }
        }

        public Task RefreshMediaLibraryAsync() => ReloadAsync(restart: false);

        public async Task<bool> ShowDownloadedWallpaperAsync(string path)
        {
            if (_shuttingDown || _rebuilding || _windows.Count == 0 || !IsInMediaFolder(path) || !IsSupportedMedia(path)) return false;
            if (_scanning || !Array.Exists(_files, f => string.Equals(f, path, StringComparison.OrdinalIgnoreCase)))
                await RefreshMediaLibraryAsync();
            if (_shuttingDown || _rebuilding || _windows.Count == 0 || !IsInMediaFolder(path)) return false;
            int found = Array.FindIndex(_files, file => string.Equals(Path.GetFullPath(file),
                Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase));
            if (found < 0) return false;
            _shown = found;
            _index = found + Step;
            Show(_shown, force: true);
            ApplyState();
            // The interval restarts only after an explicit selection.
            if (!IsPaused) { _timer.Stop(); _timer.Start(); }
            return true;
        }

        private void WatchFolder(string folder)
        {
            _mediaWatcher?.Dispose(); _mediaWatcher = null;
            Interlocked.Exchange(ref _libraryDirty,1);
            try
            {
                var watcher = new FileSystemWatcher(folder);
                watcher.NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.Size;
                void Changed(object? sender, FileSystemEventArgs e)
                { if (IsSupportedMedia(e.FullPath)) Interlocked.Exchange(ref _libraryDirty,1); }
                watcher.Created += Changed; watcher.Deleted += Changed; watcher.Changed += Changed;
                watcher.Renamed += (_,e) =>
                { if (IsSupportedMedia(e.FullPath) || IsSupportedMedia(e.OldFullPath)) Interlocked.Exchange(ref _libraryDirty,1); };
                watcher.Error += (_,_) => Interlocked.Exchange(ref _libraryDirty,1);
                _mediaWatcher = watcher;
                watcher.EnableRaisingEvents = true;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException)
            { _mediaWatcher?.Dispose(); _mediaWatcher = null; Log.Write($"Mappafigyelés nem érhető el: {e.Message}"); }
        }

        // Only the most recent request can replace the playlist. Network drive
        // enumeration, sorting and shuffling all run outside the UI thread.
        private async Task ReloadAsync(bool restart, bool force = true)
        {
            if (_shuttingDown || _rebuilding) return;
            _scanCancellation?.Cancel();
            using var cancel = new CancellationTokenSource();
            _scanCancellation = cancel;
            int request = ++_scanId;
            _scanning = true;
            var ct = cancel.Token;
            var folder = Settings.FolderPath;
            var shuffle = Settings.Shuffle;
            string? current = !restart && _shown < _files.Length ? _files[_shown] : null;
            Interlocked.Exchange(ref _libraryDirty, 0);
            try
            {
                string[] files;
                long budget = MediaCache.ConfiguredBytes;
                bool sizeOnStart = _initialBudget && Settings.Profile == PerformanceProfile.Automatic
                    && Settings.MediaCacheEnabled && Settings.MediaCacheAuto;
                HashSet<string>? plan = null;
                try
                {
                    files = await Task.Run(() =>
                    {
                        var list = new List<string>();
                        var media = sizeOnStart || budget > 0 ? new List<FileInfo>() : null;
                        foreach (var file in new DirectoryInfo(folder).EnumerateFiles())
                        {
                            ct.ThrowIfCancellationRequested();
                            if (!IsSupportedMedia(file.FullName)) continue;
                            list.Add(file.FullName);
                            media?.Add(file);
                        }
                        if (sizeOnStart && media != null)
                        {
                            long bytes = 0;
                            foreach (var item in media)
                            {
                                ct.ThrowIfCancellationRequested();
                                try { bytes += item.Length; }
                                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
                            }
                            budget = CacheSizeAdvisor.Recommend(bytes, CacheSizeAdvisor.AvailableBytes()) * CacheSizeAdvisor.MiB;
                        }
                        if (media != null) plan = MediaRamCache.Plan(media, budget, ct);
                        ct.ThrowIfCancellationRequested();
                        if (!shuffle) list.Sort(StringComparer.CurrentCulture);
                        var result = list.ToArray();
                        if (shuffle) Random.Shared.Shuffle(result);
                        return result;
                    }, ct);
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException)
                {
                    if (ct.IsCancellationRequested) return;
                    Log.Write($"A mappa nem olvashato: {folder} ({e.Message})");
                    files = Array.Empty<string>();
                }
                if (ct.IsCancellationRequested || _shuttingDown || _rebuilding ||
                    request != _scanId || Settings.FolderPath != folder) return;
                if (sizeOnStart && _initialBudget)
                {
                    Settings.MediaCacheLimitMiB = (int)(budget / CacheSizeAdvisor.MiB);
                    MediaCache.Configure(true, Settings.MediaCacheLimitMiB);
                    _initialBudget = files.Length == 0;
                }
                MediaCache.SetPlan(plan);
                _files = files;
                _lastScan = Environment.TickCount64;
                _shuffled = shuffle;
                _index = _shown = 0;
                if (files.Length == 0) return;
                if (current != null) _shown = Math.Max(0, Array.IndexOf(files, current));
                // A pause/stop may have arrived while enumeration was in flight.
                if (!force && _windows.All(w => w.SlideshowBlocked)) return;
                _index = _shown + Step;
                Show(_shown, force);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
            finally
            {
                if (request == _scanId)
                {
                    _scanning = false;
                    _scanCancellation = null;
                }
            }
        }
    }
}
