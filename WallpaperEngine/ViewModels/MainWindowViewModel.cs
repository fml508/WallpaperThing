using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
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
        private readonly LibVLC _libVlc;

        private string[] _files = Array.Empty<string>();
        private int _index;
        private bool _rebuilding;
        private int _shown;
        private string? _folder;
        private bool _shuffled;

        public AppSettings Settings { get; } = AppSettings.Load();

        public bool IsPaused { get; private set; }

        public MainWindowViewModel()
        {
            _libVlc = new LibVLC(
                "--no-video-title-show",
                "--no-osd",
                "--no-snapshot-preview"
            );

            if (OperatingSystem.IsWindows())
                DisplayState.Watch();
            _timer.Tick += (_, _) => Next(force: false);
            _stateTimer.Tick += (_, _) => ApplyState();
            _screenTimer.Tick += async (_, _) => await RebuildWindowsAsync();
            _probe.Screens.Changed += (_, _) =>
            {
                _screenTimer.Stop();
                _screenTimer.Start();
            };
        }

        public static bool IsVideo(string file) =>
            VideoExtensions.Contains(Path.GetExtension(file).ToLowerInvariant());

        // Inditaskor, mentes utan es ablak-ujraepiteskor is ez fut: a sor csak uj mappanal indul elolrol
        public void Start()
        {
            if (_windows.Count == 0)
                CreateWindows();

            var interval = TimeSpan.FromSeconds(Settings.IntervalSeconds);
            if (_timer.Interval != interval)
                _timer.Interval = interval;

            if (_files.Length == 0 || _folder != Settings.FolderPath)
            {
                LoadFiles();
                _index = 0;
                Next();
            }
            else
            {
                if (_shuffled != Settings.Shuffle)
                {
                    string current = _files[_shown];
                    LoadFiles();
                    _shown = Math.Max(0, Array.IndexOf(_files, current));
                    _index = _shown + Step;
                }
                // Ami mar latszik, azt az ablak nem tolti be ujra
                Show(_shown, force: true);
            }

            if (!IsPaused && !_timer.IsEnabled) _timer.Start();
            _stateTimer.Start();
            ApplyState();
        }

        private int Step => Settings.DifferentPerMonitor ? Math.Max(1, _windows.Count) : 1;

        private void Show(int start, bool force)
        {
            if (_files.Length == 0) return;

            for (int i = 0; i < _windows.Count; i++)
            {
                int offset = Settings.DifferentPerMonitor ? i : 0;
                string file = _files[(start + offset) % _files.Length];

                // Csak az elso ablak kap hangot, kulonben tobb monitoron visszhangozna
                if (force || !_windows[i].SlideshowBlocked)
                    _windows[i].ShowMedia(file, Settings.GetTransitionOptions(), i == 0 && !Settings.Muted);
            }
        }

        // A teljes kepernyos es eloterben levo programok szabalyai, monitoronkent
        private void ApplyState()
        {
            if (_rebuilding || !OperatingSystem.IsWindows()) return;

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

            bool foreground = ForegroundMonitor.IsProgramInForeground();
            var scans = _windows.Select(w => ForegroundMonitor.Scan(w.ScreenBounds)).ToArray();
            bool anyMaximized = scans.Any(s => s.Maximized);
            bool anyFullscreen = scans.Any(s => s.Fullscreen);
            bool sound = Settings.OnAudio != PlaybackAction.Run && AudioMonitor.IsOtherPlaying();

            for (int i = 0; i < _windows.Count; i++)
            {
                var action = IsPaused ? PlaybackAction.Pause : PlaybackAction.Run;
                void Require(bool condition, PlaybackAction wanted)
                {
                    if (condition && wanted > action) action = wanted;
                }

                Require(foreground, Settings.OnForeground);
                Require(Settings.FullscreenAllMonitors ? anyMaximized : scans[i].Maximized, Settings.OnMaximized);
                Require(Settings.FullscreenAllMonitors ? anyFullscreen : scans[i].Fullscreen, Settings.OnFullscreen);
                Require(sound, Settings.OnAudio);
                Require(DisplayState.IsOff, Settings.OnDisplayOff);

                _windows[i].Apply(action);
            }
        }

        public void TogglePause()
        {
            IsPaused = !IsPaused;
            if (IsPaused) _timer.Stop();
            else _timer.Start();

            ApplyState();
        }

        public void Next(bool force = true)
        {
            if (_rebuilding) return;
            if (!force && _windows.Count > 0 && _windows.All(w => w.SlideshowBlocked)) return;
            // Avoid restarting a slow video preparation on every automatic tick.
            if (!force && _windows.Any(w => !w.SlideshowBlocked && w.IsTransitioning)) return;

            if (_index >= _files.Length)
            {
                LoadFiles();
                _index = 0;
            }
            if (_files.Length == 0) return;

            _shown = _index;
            Show(_shown, force);
            _index += Step;
        }

        public async Task ShutdownAsync()
        {
            _timer.Stop();
            _screenTimer.Stop();
            _stateTimer.Stop();
            await CloseWindowsAsync();
            _libVlc.Dispose();
            if (OperatingSystem.IsWindows())
                DesktopHost.RestoreWallpaper();
        }

        private void CreateWindows()
        {
            foreach (var screen in _probe.Screens.All)
            {
                var window = new MainWindow(screen, _libVlc);
                _windows.Add(window);
                window.Show();
            }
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
            await CloseWindowsAsync();
            CreateWindows();
            _rebuilding = false;
            Start();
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

        public void RefreshMediaLibrary()
        {
            if (_rebuilding) return;
            string? current = _shown >= 0 && _shown < _files.Length ? _files[_shown] : null;
            LoadFiles();
            if (_files.Length == 0) { _shown = _index = 0; return; }
            _shown = current == null ? 0 : Math.Max(0, Array.IndexOf(_files, current));
            _index = _shown + Step;
            if (current == null) Show(_shown, force: true);
        }

        public bool ShowDownloadedWallpaper(string path)
        {
            if (_rebuilding || _windows.Count == 0 || !IsInMediaFolder(path) || !IsVideo(path)) return false;
            RefreshMediaLibrary();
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

        private void LoadFiles()
        {
            _folder = Settings.FolderPath;
            _shuffled = Settings.Shuffle;
            try
            {
                _files = Directory.EnumerateFiles(Settings.FolderPath)
                    .Where(f => IsVideo(f) || ImageExtensions.Contains(Path.GetExtension(f).ToLowerInvariant()))
                    .OrderBy(f => f)
                    .ToArray();
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException)
            {
                Log.Write($"A mappa nem olvashato: {Settings.FolderPath} ({e.Message})");
                _files = Array.Empty<string>();
            }

            if (Settings.Shuffle)
                Random.Shared.Shuffle(_files);
        }
    }
}
