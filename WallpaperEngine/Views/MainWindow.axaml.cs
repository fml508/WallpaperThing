using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using LibVLCSharp.Shared;
using WallpaperEngine.Services;
using WallpaperEngine.ViewModels;
using MediaPlayer = LibVLCSharp.Shared.MediaPlayer;

namespace WallpaperEngine.Views
{
    public partial class MainWindow : Window
    {
        private static readonly TimeSpan Duration = TimeSpan.FromMilliseconds(800);

        private readonly Screen? _screen;
        private readonly LibVLC? _libVlc;
        private readonly MediaPlayer? _player;
        private Task _videoQueue = Task.CompletedTask;
        private CancellationTokenSource? _transition;
        private int _request;

        private IntPtr _hwnd;
        private bool _attached;

        // Hamis, ha a csatolas nem sikerult, vagy az Explorer magaval vitte az ablakot
        public bool IsAlive => _attached && DesktopHost.IsWindow(_hwnd);

        public bool SlideshowBlocked { get; set; }

        public PixelRect ScreenBounds => _screen?.Bounds ?? default;

        public MainWindow()
        {
            InitializeComponent();
        }

        public MainWindow(Screen screen, LibVLC libVlc) : this()
        {
            _screen = screen;
            _libVlc = libVlc;
            _player = new MediaPlayer(libVlc)
            {
                EnableHardwareDecoding = true,
                EnableKeyInput = false,
                EnableMouseInput = false,
                CropGeometry = $"{screen.Bounds.Width}:{screen.Bounds.Height}"
            };
            VideoLayer.HandleCreated += handle => _player.Hwnd = handle;
        }

        protected override void OnOpened(EventArgs e)
        {
            base.OnOpened(e);

            var hwnd = TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
            if (_screen == null || hwnd == IntPtr.Zero || !OperatingSystem.IsWindows()) return;

            var b = _screen.Bounds;

            Position = b.Position;
            Width = b.Width / _screen.Scaling;
            Height = b.Height / _screen.Scaling;
            _hwnd = hwnd;
            _attached = DesktopHost.Attach(hwnd, b.X, b.Y, b.Width, b.Height);
            if (!_attached)
            {
                Log.Write($"Az asztalra csatolas sikertelen: {b}");
                Hide();
            }
        }

        public async void ShowMedia(string file, string transition, bool audio)
        {
            int request = ++_request;

            if (MainWindowViewModel.IsVideo(file))
            {
                SetImage(null, null);
                VideoLayer.IsVisible = true;
                Enqueue(() => Play(file, audio));
                return;
            }

            try
            {
                int width = _screen?.Bounds.Width ?? 1920;
                var bitmap = await Task.Run(() =>
                {
                    using var stream = File.OpenRead(file);
                    return Bitmap.DecodeToWidth(stream, width);
                });

                if (request != _request)
                {
                    bitmap.Dispose();
                    return;
                }

                if (VideoLayer.IsVisible)
                {
                    VideoLayer.IsVisible = false;
                    Enqueue(() => _player?.Stop());
                }
                SetImage(bitmap, CreateTransition(transition));
            }
            catch (Exception e)
            {
                Log.Write($"Nem sikerult betolteni: {file} ({e})");
            }
        }

        public void ApplyVideoState(bool pause, bool mute)
        {
            // Ha meg fut egy lejatszasi muvelet, a kovetkezo ellenorzes potolja
            if (!_videoQueue.IsCompleted) return;

            Enqueue(() =>
            {
                if (_player == null) return;

                if (pause && _player.State == VLCState.Playing) _player.SetPause(true);
                else if (!pause && _player.State == VLCState.Paused) _player.SetPause(false);

                if (_player.State == VLCState.Playing && _player.Mute != mute) _player.Mute = mute;
            });
        }

        public async Task ShutdownAsync()
        {
            _request++;
            Enqueue(() => _player?.Stop());
            await Task.WhenAny(_videoQueue, Task.Delay(3000));
            if (_videoQueue.IsCompleted)
                _player?.Dispose();
            SetImage(null, null);
            Close();
        }

        private async void SetImage(Bitmap? bitmap, IPageTransition? transition)
        {
            _transition?.Cancel();
            var current = new CancellationTokenSource();
            _transition = current;

            while (ImageLayer.Children.Count > 1)
                RemoveImage((Image)ImageLayer.Children[0]);

            var old = ImageLayer.Children.OfType<Image>().FirstOrDefault();

            if (bitmap == null)
            {
                if (old != null) RemoveImage(old);
                return;
            }

            var next = new Image { Source = bitmap, Stretch = Stretch.UniformToFill };
            ImageLayer.Children.Add(next);

            if (old == null) return;

            if (transition != null)
                await transition.Start(old, next, true, current.Token);

            if (!current.IsCancellationRequested)
                RemoveImage(old);
        }

        private void RemoveImage(Image image)
        {
            ImageLayer.Children.Remove(image);
            (image.Source as Bitmap)?.Dispose();
        }

        private void Play(string file, bool audio)
        {
            if (_player == null || _libVlc == null) return;

            using var media = new Media(_libVlc, file, FromType.FromPath);
            media.AddOption(":input-repeat=65535");
            if (!audio)
                media.AddOption(":no-audio");
            if (file.EndsWith(".gif", StringComparison.OrdinalIgnoreCase))
                media.AddOption(":demux=avformat");
            if (!_player.Play(media))
                Log.Write($"A lejatszas nem indult el: {file}");
        }

        private void Enqueue(Action action)
        {
            _videoQueue = _videoQueue.ContinueWith(_ =>
            {
                try
                {
                    action();
                }
                catch (Exception e)
                {
                    Log.Write($"Videomuvelet sikertelen: {e}");
                }
            }, TaskScheduler.Default);
        }

        private static IPageTransition? CreateTransition(string name)
        {
            if (name == "Véletlenszerű")
            {
                string[] all = { "Áttűnés", "Csúsztatás", "Függőleges csúsztatás", "3D forgatás" };
                name = all[Random.Shared.Next(all.Length)];
            }

            return name switch
            {
                "Áttűnés" => new CrossFade(Duration),
                "Csúsztatás" => new PageSlide(Duration),
                "Függőleges csúsztatás" => new PageSlide(Duration, PageSlide.SlideAxis.Vertical),
                "3D forgatás" => new Rotate3DTransition(Duration),
                _ => null
            };
        }
    }
}