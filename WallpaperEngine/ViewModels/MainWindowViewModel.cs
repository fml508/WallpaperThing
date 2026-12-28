using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using WallpaperEngine.Services;

namespace WallpaperEngine.ViewModels
{
    public partial class MainWindowViewModel : ViewModelBase
    {
        private static readonly string[] Extensions = { ".jpg", ".jpeg", ".png", ".bmp", ".webp" };

        [ObservableProperty]
        private Bitmap? _currentImage;

        private readonly DispatcherTimer _timer = new();
        private string[] _files = Array.Empty<string>();
        private int _index;
        private bool _loading;

        public AppSettings Settings { get; } = AppSettings.Load();
        public int TargetWidth { get; set; } = 1920;

        public bool IsPaused { get; private set; }

        public MainWindowViewModel()
        {
            _timer.Tick += (_, _) => Next();
        }

        public void Start()
        {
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
        }

        public async void Next()
        {
            if (_loading) return;

            if (_index >= _files.Length)
            {
                LoadFiles();
                _index = 0;
            }
            if (_files.Length == 0) return;

            _loading = true;
            string file = _files[_index++];
            try
            {
                int width = TargetWidth;
                var bitmap = await Task.Run(() =>
                {
                    using var stream = File.OpenRead(file);
                    return Bitmap.DecodeToWidth(stream, width);
                });

                var old = CurrentImage;
                CurrentImage = bitmap;
                old?.Dispose();
            }
            catch (Exception e)
            {
                System.Diagnostics.Debug.WriteLine($"Nem sikerült betölteni: {file} ({e.Message})");
            }
            finally
            {
                _loading = false;
            }
        }

        private void LoadFiles()
        {
            try
            {
                _files = Directory.EnumerateFiles(Settings.FolderPath)
                    .Where(f => Extensions.Contains(Path.GetExtension(f).ToLowerInvariant()))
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
