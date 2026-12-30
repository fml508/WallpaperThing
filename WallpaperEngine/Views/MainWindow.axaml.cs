using System;
using System.Diagnostics;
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
        private static readonly TimeSpan SnapshotTimeout = TimeSpan.FromMilliseconds(850);
        private static readonly TimeSpan VideoReadyTimeout = TimeSpan.FromSeconds(2);

        private readonly Screen? _screen;
        private readonly LibVLC? _libVlc;
        private readonly MediaPlayer? _player;
        private readonly TransitionSnapshotStore _snapshots = new();
        private Task _videoQueue = Task.CompletedTask;
        private CancellationTokenSource? _load;
        private IntPtr _hwnd;
        private IntPtr _videoHwnd;
        private bool _attached;
        private string? _file;
        private bool _audio;
        private bool _released;
        private bool _closing;
        private PlaybackAction _action;

        // Csak a sorosított videóműveletek használják.
        private string? _playing;
        private long _savedTime;
        private long _seekTo;

        public bool IsAlive => _attached && DesktopHost.IsWindow(_hwnd);
        public bool SlideshowBlocked { get; private set; }
        public bool IsTransitioning => _load != null;
        public PixelRect ScreenBounds => _screen?.Bounds ?? default;

        public MainWindow() => InitializeComponent();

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
            VideoLayer.HandleCreated += handle =>
            {
                _videoHwnd = handle;
                _player.Hwnd = handle;
            };
            _player.SnapshotTaken += OnSnapshotTaken;
        }

        // Runs on a VLC thread; no calls into VLC or Avalonia from this callback.
        private void OnSnapshotTaken(object? sender, MediaPlayerSnapshotTakenEventArgs e) =>
            _snapshots.NotifySnapshot(e.Filename);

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

        public void ShowMedia(string file, string transition, bool audio)
        {
            if (_closing || (file == _file && audio == _audio)) return;
            bool sameFile = file == _file;
            _file = file;
            _audio = audio;
            if (!_released) Load(sameFile ? "Nincs" : transition);
        }

        private bool Current(CancellationToken ct) =>
            !_released && !_closing && !ct.IsCancellationRequested;

        private void CancelLoad()
        {
            _load?.Cancel();
            _load = null;
        }

        private async void Load(string transition)
        {
            if (_file is not { } file || _released || _closing) return;
            CancelLoad();
            var operation = new CancellationTokenSource();
            _load = operation;
            var ct = operation.Token;
            var audio = _audio;
            var effect = CreateTransition(transition);
            Bitmap? unowned = null;
            try
            {
                // A cancelled animation leaves at most its most recent frame.
                NormalizeImages();
                if (MainWindowViewModel.IsVideo(file))
                {
                    if (effect == null || !HasVideoHandle() || (!VideoLayer.IsVisible && ImageLayer.Children.Count == 0))
                    {
                        // First load, audio setting change, resume, or explicitly no effect.
                        if (!await ShowNativeSurfaceAsync(ct)) return;
                        bool played = await QueueVideo(() => StartVideo(file, audio, ct));
                        if (played && Current(ct)) ClearImages();
                        else if (Current(ct))
                        {
                            VideoLayer.IsVisible = false;
                            Enqueue(StopForImage);
                        }
                    }
                    else
                    {
                        // HWND video cannot participate in Avalonia's page animations.
                        // Preserve the outgoing frame before switching the native renderer.
                        bool haveOutgoing = await FreezeOutgoingAsync(ct);
                        if (!Current(ct)) return;

                        if (!haveOutgoing && ImageLayer.Children.Count == 0)
                        {
                            // Capturing unsupported: fall back to the original native switch.
                            if (!await ShowNativeSurfaceAsync(ct)) return;
                            if (!await QueueVideo(() => StartVideo(file, audio, ct)) && Current(ct))
                            {
                                VideoLayer.IsVisible = false;
                                Enqueue(StopForImage);
                            }
                        }
                        else
                        {
                            VideoLayer.IsVisible = false;
                            // Prime the next video muted while the outgoing still is visible.
                            // The same native player is reused; there is never a second decoder
                            // created solely for the effect.
                            var prepared = await QueueVideoAsync(async () =>
                            {
                                if (!StartVideo(file, audio, ct)) return (false, (Bitmap?)null);
                                Bitmap? frame = await CaptureVideoAsync(waitForOutput: true, ct)
                                    .ConfigureAwait(false);
                                if (frame != null && !ct.IsCancellationRequested)
                                {
                                    try
                                    {
                                        if (_player?.State == VLCState.Playing)
                                            _player.SetPause(true);
                                    }
                                    catch
                                    {
                                        frame.Dispose();
                                        throw;
                                    }
                                }
                                // Play() is asynchronous; a hidden output may fail after Play returned true.
                                bool usable = frame != null || (_player != null && _player.VoutCount > 0 &&
                                    _player.State is not (VLCState.Error or VLCState.Ended));
                                return (usable, frame);
                            });
                            unowned = prepared.Item2;
                            if (!Current(ct)) return;
                            if (!prepared.Item1)
                            {
                                // Some hardware outputs cannot open a hidden HWND.
                                // Retry once with the normal visible host; never leave
                                // an invisible decoder playing after a failed preparation.
                                Log.Write("Videóátmenet: rejtett előkészítés sikertelen; közvetlen váltás.");
                                if (!await ShowNativeSurfaceAsync(ct)) return;
                                bool played = await QueueVideo(() => StartVideo(file, audio, ct));
                                if (!Current(ct)) return;
                                if (played) ClearImages();
                                else
                                {
                                    VideoLayer.IsVisible = false;
                                    Enqueue(StopForImage);
                                }
                                return;
                            }
                            if (unowned != null)
                            {
                                var frame = unowned;
                                unowned = null; // ImageLayer takes ownership immediately.
                                await SetImageAsync(frame, effect, ct);
                            }
                            else
                                Log.Write("Videóátmenet: a következő képkocka nem érhető el; közvetlen váltás.");
                            if (!Current(ct)) return;
                            if (!await ShowNativeSurfaceAsync(ct))
                            {
                                if (Current(ct)) Enqueue(StopForImage);
                                return;
                            }
                            // Keep the still behind the native surface until a layout/render turn.
                            await Task.Delay(32, ct);
                            if (Current(ct)) ClearImages();
                        }
                    }
                }
                else
                {
                    int width = _screen?.Bounds.Width ?? 1920;
                    unowned = await Task.Run(() =>
                    {
                        ct.ThrowIfCancellationRequested();
                        using var stream = File.OpenRead(file);
                        return Bitmap.DecodeToWidth(stream, width);
                    }, ct);
                    if (!Current(ct)) return;

                    if (effect != null && VideoLayer.IsVisible)
                        await FreezeOutgoingAsync(ct);
                    if (!Current(ct)) return;

                    // Stop the previous native player only after preserving its frame.
                    // Queueing, rather than awaiting Stop on the UI thread, also
                    // serializes it before any subsequent video request.
                    VideoLayer.IsVisible = false;
                    Enqueue(StopForImage);
                    var bitmap = unowned!;
                    unowned = null;
                    await SetImageAsync(bitmap, effect, ct);
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
            catch (Exception e)
            {
                Log.Write($"Nem sikerult betolteni: {file} ({e})");
                if (Current(ct) && !VideoLayer.IsVisible)
                {
                    // A snapshot/animation failure must not leave the prepared player
                    // running invisibly or paused forever with its audio muted.
                    Enqueue(StopForImage);
                }
            }
            finally
            {
                unowned?.Dispose();
                if (ReferenceEquals(_load, operation))
                {
                    _load = null;
                    if (Current(ct) && VideoLayer.IsVisible)
                        QueuePlaybackState();
                }
                operation.Dispose();
            }
        }

        private bool HasVideoHandle() => OperatingSystem.IsWindows() &&
            _videoHwnd != IntPtr.Zero && DesktopHost.IsWindow(_videoHwnd);

        private async Task<bool> ShowNativeSurfaceAsync(CancellationToken ct)
        {
            if (!Current(ct)) return false;
            VideoLayer.IsVisible = true;
            var wait = Stopwatch.StartNew();
            while (!HasVideoHandle() && wait.Elapsed < TimeSpan.FromMilliseconds(500))
                await Task.Delay(25, ct);
            if (!Current(ct)) return false;
            if (HasVideoHandle()) return true;
            VideoLayer.IsVisible = false;
            Log.Write("A videóablak natív fogantyúja nem érhető el.");
            return false;
        }

        // Called on the UI thread. The still is installed underneath the child
        // HWND before the HWND is hidden, avoiding a deliberate black intermediate.
        private async Task<bool> FreezeOutgoingAsync(CancellationToken ct)
        {
            if (!VideoLayer.IsVisible)
                return ImageLayer.Children.Count > 0;
            Bitmap? bitmap = await QueueVideoAsync(() => CaptureVideoAsync(waitForOutput: false, ct));
            if (!Current(ct))
            {
                bitmap?.Dispose();
                return false;
            }
            if (bitmap == null)
            {
                Log.Write("Videóátmenet: a korábbi képkocka nem érhető el.");
                return false;
            }
            await SetImageAsync(bitmap, null, ct);
            await Task.Delay(32, ct);
            if (!Current(ct)) return false;
            VideoLayer.IsVisible = false;
            return true;
        }

        // All calls to the native player and disk decoding occur on its background queue.
        private async Task<Bitmap?> CaptureVideoAsync(bool waitForOutput, CancellationToken ct)
        {
            if (_player == null) return null;
            try
            {
                var ready = Stopwatch.StartNew();
                while (_player.VoutCount == 0)
                {
                    ct.ThrowIfCancellationRequested();
                    if (!waitForOutput || ready.Elapsed >= VideoReadyTimeout ||
                        _player.State is VLCState.Error or VLCState.Ended)
                        return null;
                    await Task.Delay(50, ct).ConfigureAwait(false);
                }
                ct.ThrowIfCancellationRequested();
                if (waitForOutput) _player.Mute = true;
                // Bound both dimensions, including portrait videos, while retaining
                // the aspect ratio up to integer rounding.
                uint vw = 0, vh = 0;
                if (!_player.Size(0, ref vw, ref vh) || vw == 0 || vh == 0) return null;
                uint maxW = (uint)Math.Clamp(_screen?.Bounds.Width ?? 1920, 1, 3840);
                uint maxH = (uint)Math.Clamp(_screen?.Bounds.Height ?? 1080, 1, 2160);
                double scale = Math.Min(1, Math.Min((double)maxW / vw, (double)maxH / vh));
                uint width = Math.Max(1u, (uint)(vw * scale));
                uint height = Math.Max(1u, (uint)(vh * scale));
                return await _snapshots.CaptureAsync(
                    path => _player.TakeSnapshot(0, path, width, height),
                    path =>
                    {
                        using var stream = File.OpenRead(path);
                        return new Bitmap(stream);
                    }, SnapshotTimeout, ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (Exception e)
            {
                Log.Write($"Videóátmenet képkockája nem olvasható: {e.Message}");
                return null;
            }
        }

        public void Apply(PlaybackAction action)
        {
            _action = action;
            SlideshowBlocked = action >= PlaybackAction.Pause;
            if (_closing) return;
            if (action == PlaybackAction.Stop)
            {
                if (!_released) Release();
                return;
            }
            if (_released)
            {
                _released = false;
                DesktopHost.SetVisible(_hwnd, true);
                Load("Nincs");
                return;
            }

            // Do not unmute/resume a video that is being primed behind the image layer.
            // Apply the latest requested action when the transition completes.
            if (_file == null || !VideoLayer.IsVisible || !_videoQueue.IsCompleted)
                return;
            if (_load != null)
            {
                // While a long image decode is pending, an outgoing visible video
                // can still be paused/muted. No hidden or priming video is touched.
                if (action >= PlaybackAction.Mute)
                    QueuePlaybackState(forceMute: true);
                return;
            }
            QueuePlaybackState();
        }

        private void QueuePlaybackState(bool forceMute = false)
        {
            bool pause = _action == PlaybackAction.Pause;
            bool mute = forceMute || !_audio || _action == PlaybackAction.Mute;
            Enqueue(() =>
            {
                if (_player == null) return;
                if (_player.State == VLCState.Playing && _seekTo > 0)
                {
                    _player.Time = _seekTo;
                    _seekTo = 0;
                }
                if (_player.State is VLCState.Playing or VLCState.Paused)
                {
                    // Set mute before resuming to avoid a short sound burst.
                    if (_player.Mute != mute) _player.Mute = mute;
                    if (pause && _player.State == VLCState.Playing) _player.SetPause(true);
                    else if (!pause && _player.State == VLCState.Paused) _player.SetPause(false);
                }
            });
        }

        private void Release()
        {
            _released = true;
            CancelLoad();
            Enqueue(() =>
            {
                if (_player == null) return;
                if (_player.State is VLCState.Playing or VLCState.Paused)
                    _savedTime = _seekTo > 0 ? _seekTo : Math.Max(0, _player.Time);
                StopNative();
            });
            ClearImages();
            VideoLayer.IsVisible = false;
            DesktopHost.SetVisible(_hwnd, false);
            GC.Collect();
        }

        public async Task ShutdownAsync()
        {
            if (_closing) return;
            _closing = true;
            CancelLoad();
            ClearImages();
            VideoLayer.IsVisible = false;
            Enqueue(() =>
            {
                // Stop must finish before detaching callbacks or disposing the player.
                StopNative();
                if (_player != null)
                {
                    _player.SnapshotTaken -= OnSnapshotTaken;
                    _player.Dispose();
                }
            });
            // Do not return before the player finishes: the ViewModel owns the
            // shared LibVLC instance and disposes it after windows shut down.
            await _videoQueue;
            Close();
        }

        private void NormalizeImages()
        {
            while (ImageLayer.Children.Count > 1)
                RemoveImage((Image)ImageLayer.Children[0]);
            if (ImageLayer.Children.OfType<Image>().FirstOrDefault() is { } current)
            {
                current.Opacity = 1;
                current.RenderTransform = null;
            }
        }

        private async Task SetImageAsync(Bitmap bitmap, IPageTransition? effect, CancellationToken ct)
        {
            NormalizeImages();
            var old = ImageLayer.Children.OfType<Image>().FirstOrDefault();
            var next = new Image { Source = bitmap, Stretch = Stretch.UniformToFill };
            ImageLayer.Children.Add(next);
            try
            {
                if (old != null && effect != null)
                    await effect.Start(old, next, true, ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
            catch (Exception e)
            {
                Log.Write($"Átmenet nem indítható: {e.Message}");
            }
            finally
            {
                // A newer operation owns the layer after cancellation.
                if (Current(ct))
                {
                    if (old != null) RemoveImage(old);
                    next.Opacity = 1;
                    next.RenderTransform = null;
                }
            }
        }

        private void ClearImages()
        {
            foreach (var image in ImageLayer.Children.OfType<Image>().ToArray())
                RemoveImage(image);
        }

        private void RemoveImage(Image image)
        {
            ImageLayer.Children.Remove(image);
            var bitmap = image.Source as Bitmap;
            image.Source = null;
            bitmap?.Dispose();
        }

        private bool StartVideo(string file, bool audio, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            if (_player == null || _libVlc == null ||
                _player.Hwnd == IntPtr.Zero || !DesktopHost.IsWindow(_player.Hwnd))
                return false;

            long startAt = 0;
            if (file == _playing)
                startAt = _seekTo > 0 ? _seekTo :
                    _player.State is VLCState.Playing or VLCState.Paused ? _player.Time : _savedTime;
            StopNative();
            ct.ThrowIfCancellationRequested();
            if (_player.Hwnd == IntPtr.Zero || !DesktopHost.IsWindow(_player.Hwnd)) return false;
            _playing = file;
            _savedTime = Math.Max(0, startAt);
            _seekTo = _savedTime;
            using var media = new Media(_libVlc, file, FromType.FromPath);
            media.AddOption(":input-repeat=65535");
            if (!audio) media.AddOption(":no-audio");
            if (file.EndsWith(".gif", StringComparison.OrdinalIgnoreCase))
                media.AddOption(":demux=avformat");

            _player.Mute = true;
            bool played = _player.Play(media);
            _player.Mute = true;
            if (!played) Log.Write($"A lejatszas nem indult el: {file}");
            return played;
        }

        private void StopNative()
        {
            _player?.Stop();
            try { _snapshots.CleanupAfterStop(); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            { Log.Write($"Átmeneti képkockák takarítása sikertelen: {e.Message}"); }
        }

        private void StopForImage()
        {
            if (_playing != null) StopNative();
            _playing = null;
            _savedTime = 0;
            _seekTo = 0;
        }

        private Task<T> QueueVideo<T>(Func<T> action) =>
            QueueVideoAsync(() => Task.FromResult(action()));

        private Task<T> QueueVideoAsync<T>(Func<Task<T>> action)
        {
            var next = _videoQueue.ContinueWith(_ => action(),
                CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default).Unwrap();
            _videoQueue = next;
            return next;
        }

        private void Enqueue(Action action)
        {
            _ = QueueVideo(() =>
            {
                try { action(); }
                catch (Exception e) { Log.Write($"Videomuvelet sikertelen: {e}"); }
                return true;
            });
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
