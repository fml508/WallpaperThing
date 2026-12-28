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
            Core.Initialize();
            _libVlc = new LibVLC("--no-audio", "--no-video-title-show", "--no-osd");

            _timer.Tick += (_, _) => Next();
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
        }

        public void TogglePause()
        {
            IsPaused = !IsPaused;
            if (IsPaused) _timer.Stop();
            else _timer.Start();

            foreach (var window in _windows)
                window.SetPaused(IsPaused);
        }

        public void Next()
        {
            if (_rebuilding) return;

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

                _windows[i].ShowMedia(file, Settings.Transition);
            }

            _index += Settings.DifferentPerMonitor ? Math.Max(1, _windows.Count) : 1;
        }

        public async Task ShutdownAsync()
        {
            _timer.Stop();
            _screenTimer.Stop();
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
                _files = Array.Empty<string>();
            }

            if (Settings.Shuffle)
                Random.Shared.Shuffle(_files);
        }
    }
}
