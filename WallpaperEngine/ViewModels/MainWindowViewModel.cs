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

        public AppSettings Settings { get; } = AppSettings.Load();

        public bool IsPaused { get; private set; }

        public MainWindowViewModel()
        {
            _libVlc = new LibVLC("--no-video-title-show", "--no-osd");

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

        public void Start()
        {
            if (_windows.Count == 0)
                CreateWindows();

            _timer.Stop();
            _timer.Interval = TimeSpan.FromSeconds(Settings.IntervalSeconds);
            LoadFiles();
            _index = 0;
            Next();
            if (!IsPaused) _timer.Start();
            _stateTimer.Start();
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
            var covered = _windows.Select(w => ForegroundMonitor.IsFullscreenOn(w.ScreenBounds)).ToArray();
            bool any = covered.Contains(true);

            for (int i = 0; i < _windows.Count; i++)
            {
                bool fullscreen = Settings.FullscreenAllMonitors ? any : covered[i];

                _windows[i].SlideshowBlocked = (fullscreen && !Settings.FullscreenSlideshow)
                    || (foreground && !Settings.ForegroundSlideshow);
                _windows[i].ApplyVideoState(
                    pause: IsPaused || (fullscreen && Settings.FullscreenStopVideo),
                    mute: foreground && Settings.ForegroundMute);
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

            if (_index >= _files.Length)
            {
                LoadFiles();
                _index = 0;
            }
            if (_files.Length == 0) return;

            string file = _files[_index];
            for (int i = 0; i < _windows.Count; i++)
            {
                if (Settings.DifferentPerMonitor)
                    file = _files[(_index + i) % _files.Length];

                // Csak az elso ablak kap hangot, kulonben tobb monitoron visszhangozna
                if (force || !_windows[i].SlideshowBlocked)
                    _windows[i].ShowMedia(file, Settings.Transition, i == 0 && !Settings.Muted);
            }

            _index += Settings.DifferentPerMonitor ? Math.Max(1, _windows.Count) : 1;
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

        private void LoadFiles()
        {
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
