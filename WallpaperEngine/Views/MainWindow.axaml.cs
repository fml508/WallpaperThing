using System;
using System.Diagnostics;
using System.IO;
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
using WallpaperEngine.Services.Transitions;
using WallpaperEngine.Services.Caching;
using WallpaperEngine.Services.Rendering;
using WallpaperEngine.Services.Performance;
using WallpaperEngine.ViewModels;
using MediaPlayer = LibVLCSharp.Shared.MediaPlayer;

namespace WallpaperEngine.Views
{
    public partial class MainWindow : Window
    {
        private static readonly TimeSpan SnapshotTimeout = TimeSpan.FromMilliseconds(850);
        private static readonly TimeSpan VideoReadyTimeout = TimeSpan.FromSeconds(2);

        private readonly Screen? _screen;
        private readonly LibVLC? _libVlc;
        private readonly MediaPlayer? _player;
        private readonly TransitionSnapshotStore _snapshots = new();
        private readonly MediaRamCache _cache;
        private volatile SnapshotMode _snapshotMode = SnapshotMode.Memory;
        private volatile int _snapshotHeight = 1080;
        private Stream? _mediaStream;
        private CacheVideoInput? _mediaInput;
        private Task _videoQueue = Task.CompletedTask;
        private CancellationTokenSource? _load;
        private IntPtr _hwnd;
        private IntPtr _videoHwnd;
        private bool _attached;
        private string? _file;
        // Accessed only from the serial video queue.
        private bool _canRetrySoftware;
        private DecodeMode _decoder;
        private bool _audio;
        private bool _released;
        private bool _closing;
        private PlaybackAction _action;
        private volatile bool _statePending;
        private long _lastStatePoll;
        private Task? _shutdown;
        private static int _liveImages, _activeDecodes;
        private static long _decoded, _decodeErrors;
        internal static int ActiveDecodes => Volatile.Read(ref _activeDecodes);
        internal static long Decoded => Interlocked.Read(ref _decoded);
        internal static long DecodeErrors => Interlocked.Read(ref _decodeErrors);
        internal static int LiveImages => Volatile.Read(ref _liveImages);

        // Csak a sorosított videóműveletek használják.
        private string? _playing;
        private long _savedTime;
        private long _seekTo;

        public bool IsAlive => _attached && DesktopHost.IsWindow(_hwnd);
        public bool SlideshowBlocked { get; private set; }
        public bool IsTransitioning => _load != null;
        public PixelRect ScreenBounds => _screen?.Bounds ?? default;

        public MainWindow() : this(new MediaRamCache()) { }

        internal MainWindow(MediaRamCache cache)
        {
            _cache = cache;
            InitializeComponent();
        }

        public MainWindow(Screen screen, LibVLC libVlc, MediaRamCache cache) : this(cache)
        {
            _screen = screen;
            _libVlc = libVlc;
            _player = new MediaPlayer(libVlc)
            {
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

        public void ConfigureStorage(SnapshotMode mode, int maxHeight)
        {
            _snapshotMode = mode;
            _snapshotHeight = maxHeight is 480 or 720 or 1080 or 1440 or 2160 ? maxHeight : 1080;
        }

        public void ShowMedia(string file, TransitionOptions transition, bool audio, DecodeMode decoder = DecodeMode.Automatic)
        {
            if (_closing || (file == _file && audio == _audio && _decoder == decoder)) return;
            _decoder = decoder;
            if (file == _file && !MainWindowViewModel.IsVideo(file))
            {
                _audio = audio;
                return;
            }
            bool sameFile = file == _file;
            _file = file;
            _audio = audio;
            if (!_released) Load(sameFile ? TransitionOptions.None : transition);
        }

        private bool Current(CancellationToken ct) =>
            !_released && !_closing && !ct.IsCancellationRequested;

        private void CancelLoad()
        {
            _load?.Cancel();
            _load = null;
        }

        private async void Load(TransitionOptions transition)
        {
            if (_file is not { } file || _released || _closing) return;
            CancelLoad();
            var operation = new CancellationTokenSource();
            _load = operation;
            var ct = operation.Token;
            var audio = _audio;
            var decoder = _decoder;
            var effect = _snapshotMode == SnapshotMode.Disabled &&
                (MainWindowViewModel.IsVideo(file) || VideoLayer.IsVisible)
                ? null : TransitionRegistry.Create(transition);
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
                        bool played = await QueueVideo(() => StartVideo(file, audio, decoder, ct));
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
                            if (!await QueueVideo(() => StartVideo(file, audio, decoder, ct)) && Current(ct))
                            {
                                VideoLayer.IsVisible = false;
                                Enqueue(StopForImage);
                            }
                        }
                        else
                        {
                            VideoLayer.IsVisible = false;
                            var prepared = await QueueVideoAsync(() => PrepareIncomingAsync(file, audio, decoder, ct));
                            unowned = prepared.Item2;
                            if (!Current(ct)) return;
                            if (!prepared.Item1)
                            {
                                // Some hardware outputs cannot open a hidden HWND.
                                // Retry once with the normal visible host; never leave
                                // an invisible decoder playing after a failed preparation.
                                Log.Write("Videóátmenet: rejtett előkészítés sikertelen; közvetlen váltás.");
                                if (!await ShowNativeSurfaceAsync(ct)) return;
                                bool played = await QueueVideo(() => StartVideo(file, audio, decoder, ct));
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
                    // Preserve the outgoing video before allocating the next still.
                    // On failure keep the visible player running until the image is ready.
                    if (effect != null && VideoLayer.IsVisible && await FreezeOutgoingAsync(ct))
                    {
                        if (!Current(ct)) return;
                        await QueueVideo(() => { StopForImage(); return true; });
                    }
                    if (!Current(ct)) return;
                    var viewport = _screen?.Bounds.Size ?? new PixelSize(1920, 1080);
                    unowned = await Task.Run(() =>
                    {
                        ct.ThrowIfCancellationRequested();
                        Interlocked.Increment(ref _activeDecodes);
                        try
                        {
                            using var cached = _cache.TryOpen(file, ct);
                            ct.ThrowIfCancellationRequested();
                            using var direct = cached == null ? File.OpenRead(file) : null;
                            var result = StillImageDecoder.Decode(cached ?? direct!, viewport, ct);
                            Interlocked.Increment(ref _decoded);
                            return result;
                        }
                        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
                        catch { Interlocked.Increment(ref _decodeErrors); throw; }
                        finally { Interlocked.Decrement(ref _activeDecodes); }
                    }, ct);
                    if (!Current(ct)) return;

                    // Stop the previous native player only after preserving its frame.
                    // Queueing, rather than awaiting Stop on the UI thread, also
                    // serializes it before any subsequent video request.
                    VideoLayer.IsVisible = false;
                    // A completed queue publishes the last player state. Still pictures
                    // alone never need to schedule work on the native video queue.
                    if (!_videoQueue.IsCompleted || _playing != null) Enqueue(StopForImage);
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

        private (uint Width, uint Height) FrameBounds()
        {
            int height = _snapshotHeight;
            return ((uint)Math.Clamp(_screen?.Bounds.Width ?? 1920, 1, height * 16 / 9),
                (uint)Math.Clamp(_screen?.Bounds.Height ?? 1080, 1, height));
        }

        // Serialized on this monitor's video queue. The outgoing bitmap is already
        // visible. Finish the temporary decoder before allocating the next player output.
        private async Task<(bool, Bitmap?)> PrepareIncomingAsync(string file, bool audio,
            DecodeMode decoder, CancellationToken ct)
        {
            Bitmap? frame = null;
            try
            {
                ct.ThrowIfCancellationRequested();
                bool memory = _snapshotMode == SnapshotMode.Memory && _libVlc != null;
                if (memory)
                {
                    StopForImage();
                    var bounds = FrameBounds();
                    try
                    {
                        var result = await MemoryFrameProvider.CaptureDetailedAsync(_libVlc!, _cache, file,
                            0, bounds.Width, bounds.Height, ct, fitSource: true).ConfigureAwait(false);
                        frame = result.Frame;
                        StorageDiagnostics.IncomingPrepared(frame != null);
                        if (result.Retried) StorageDiagnostics.Retry(frame != null);
                        if (frame != null) StorageDiagnostics.MemoryFrame();
                        else StorageDiagnostics.FailedFrame(result.Failure, $"be · {Path.GetFileName(file)}");
                    }
                    catch (OperationCanceledException) when (ct.IsCancellationRequested)
                    {
                        StorageDiagnostics.CancelFrame();
                        throw;
                    }
                    catch (Exception ex) when (ex is not OutOfMemoryException)
                    {
                        StorageDiagnostics.IncomingPrepared(false);
                        StorageDiagnostics.FailedFrame(FrameFailure.Unexpected, ex.GetType().Name);
                    }
                }
                ct.ThrowIfCancellationRequested();
                if (!StartVideo(file, audio, decoder, ct)) return (false, null);
                if (memory)
                {
                    var ready = Stopwatch.StartNew();
                    while (_player!.VoutCount == 0 || _player.State is not (VLCState.Playing or VLCState.Paused))
                    {
                        if (_player.State is VLCState.Error or VLCState.Ended || ready.Elapsed >= VideoReadyTimeout)
                            return (false, null);
                        await Task.Delay(25, ct).ConfigureAwait(false);
                    }
                }
                else
                    frame = await CaptureVideoAsync(waitForOutput: true, ct).ConfigureAwait(false);
                ct.ThrowIfCancellationRequested();
                if (_player == null || _player.State is VLCState.Error or VLCState.Ended ||
                    (frame == null && _player.VoutCount == 0)) return (false, null);
                if (frame != null && _player.State == VLCState.Playing) _player.SetPause(true);
                var owned = frame;
                frame = null;
                return (true, owned);
            }
            finally { frame?.Dispose(); }
        }

        // All calls to the native player and disk decoding occur on its background queue.
        private async Task<Bitmap?> CaptureVideoAsync(bool waitForOutput, CancellationToken ct)
        {
            var mode = _snapshotMode;
            if (mode == SnapshotMode.Disabled) return null;
            var ready = Stopwatch.StartNew();
            Bitmap? Miss(FrameFailure reason)
            {
                ct.ThrowIfCancellationRequested();
                string direction = waitForOutput ? "be" : "ki";
                StorageDiagnostics.FailedFrame(reason,
                    $"{direction} · {Path.GetFileName(_playing)} · {ready.ElapsedMilliseconds} ms");
                return null;
            }
            try
            {
                if (_player == null) return Miss(FrameFailure.Output);
                uint vw = 0, vh = 0;
                // VoutCount can become nonzero before Size is available.
                var budget = waitForOutput ? VideoReadyTimeout : TimeSpan.FromMilliseconds(200);
                while (true)
                {
                    ct.ThrowIfCancellationRequested();
                    if (_player.State is VLCState.Error or VLCState.Ended)
                        return Miss(FrameFailure.Output);
                    bool output = _player.VoutCount > 0;
                    if (output && _player.Size(0, ref vw, ref vh) && vw > 0 && vh > 0) break;
                    if (ready.Elapsed >= budget)
                        return Miss(output ? FrameFailure.Size : FrameFailure.Output);
                    await Task.Delay(30, ct).ConfigureAwait(false);
                }
                if (waitForOutput) _player.Mute = true;
                var bounds = FrameBounds();
                var (width, height) = MemoryFrameProvider.Fit(vw, vh, bounds.Width, bounds.Height);
                if (mode == SnapshotMode.Memory)
                {
                    if (_playing == null || _libVlc == null) return Miss(FrameFailure.Output);
                    if (_player.State == VLCState.Playing) _player.SetPause(true);
                    long position = Math.Max(0, _player.Time);
                    long duration = _player.Length;
                    if (duration > 0) position = Math.Min(position, Math.Max(0, duration - 100));
                    var result = await MemoryFrameProvider.CaptureDetailedAsync(_libVlc, _cache, _playing,
                        position, width, height, ct).ConfigureAwait(false);
                    if (result.Retried) StorageDiagnostics.Retry(result.Frame != null);
                    if (result.Frame == null) return Miss(result.Failure);
                    StorageDiagnostics.MemoryFrame();
                    return result.Frame;
                }
                var png = await _snapshots.CaptureAsync(
                    path => _player.TakeSnapshot(0, path, width, height),
                    path =>
                    {
                        using var stream = File.OpenRead(path);
                        var decoded = new Bitmap(stream);
                        StorageDiagnostics.Png(stream.Length);
                        return decoded;
                    }, SnapshotTimeout, ct).ConfigureAwait(false);
                return png ?? Miss(FrameFailure.Png);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                StorageDiagnostics.CancelFrame();
                throw;
            }
            catch (Exception e)
            {
                if (ct.IsCancellationRequested)
                {
                    StorageDiagnostics.CancelFrame();
                    throw new OperationCanceledException(ct);
                }
                StorageDiagnostics.FailedFrame(FrameFailure.Unexpected, e.GetType().Name);
                Log.Write($"Videóátmenet képkockája nem olvasható: {e.Message}");
                return null;
            }
        }

        public void Apply(PlaybackAction action)
        {
            if (_action != action) _statePending = true;
            _action = action;
            SlideshowBlocked = action >= PlaybackAction.Pause;
            if (_closing) return;
            if (action >= PlaybackAction.Stop)
            {
                if (!_released) Release();
                return;
            }
            if (_released)
            {
                _released = false;
                if (_hwnd != IntPtr.Zero) DesktopHost.SetVisible(_hwnd, true);
                Load(TransitionOptions.None);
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
                if (_statePending && action >= PlaybackAction.Mute)
                    QueuePlaybackState(forceMute: true);
                return;
            }
            // Recheck looping media occasionally, but avoid scheduling work on
            // every state timer tick for a settled player.
            if (_statePending || Environment.TickCount64 - _lastStatePoll >= 3000)
                QueuePlaybackState();
        }

        private void QueuePlaybackState(bool forceMute = false)
        {
            _lastStatePoll = Environment.TickCount64;
            _statePending = false;
            bool pause = _action == PlaybackAction.Pause;
            var token = _load?.Token ?? CancellationToken.None;
            var sound = _audio;
            bool mute = forceMute || !_audio || _action == PlaybackAction.Mute;
            Enqueue(() =>
            {
                if (_player == null) return;
                var state = _player.State;
                if (!forceMute && state == VLCState.Error && _canRetrySoftware && _playing is { } path &&
                    !token.IsCancellationRequested)
                {
                    _canRetrySoftware = false;
                    VideoDecoder.Retrying();
                    StartVideo(path, sound, DecodeMode.Software, token);
                    _statePending = true;
                    return;
                }
                if (state is not (VLCState.Playing or VLCState.Paused))
                {
                    _statePending = true;
                    return;
                }
                if (state == VLCState.Playing && _seekTo > 0)
                {
                    _player.Time = _seekTo;
                    _seekTo = 0;
                }
                // Set mute before resuming to avoid a short sound burst.
                if (_player.Mute != mute) _player.Mute = mute;
                if (pause && state == VLCState.Playing) _player.SetPause(true);
                else if (!pause && state == VLCState.Paused) _player.SetPause(false);
                if (_seekTo > 0) _statePending = true;
            });
        }

        private void Release()
        {
            _released = true;
            CancelLoad();
            if (!_videoQueue.IsCompleted || _playing != null) Enqueue(() =>
            {
                if (_player == null) return;
                if (_player.State is VLCState.Playing or VLCState.Paused)
                    _savedTime = _seekTo > 0 ? _seekTo : Math.Max(0, _player.Time);
                StopNative();
            });
            ClearImages();
            VideoLayer.IsVisible = false;
            if (_hwnd != IntPtr.Zero) DesktopHost.SetVisible(_hwnd, false);
        }

        public Task ShutdownAsync() => _shutdown ??= ClosePlayerAsync();

        private async Task ClosePlayerAsync()
        {
            _closing = true;
            CancelLoad();
            ClearImages();
            VideoLayer.IsVisible = false;
            Enqueue(() =>
            {
                // Stop must finish before detaching callbacks or disposing the player.
                try { StopNative(); }
                finally
                {
                    if (_player != null)
                    {
                        try { _player.SnapshotTaken -= OnSnapshotTaken; }
                        finally { _player.Dispose(); }
                    }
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
            if (ImageLayer.Children.Count != 0 && ImageLayer.Children[0] is Image current)
            {
                current.Opacity = 1;
                current.RenderTransform = null;
            }
        }

        private async Task SetImageAsync(Bitmap bitmap, IPageTransition? effect, CancellationToken ct)
        {
            NormalizeImages();
            var old = ImageLayer.Children.Count != 0 ? (Image)ImageLayer.Children[0] : null;
            var next = new Image { Source = bitmap, Stretch = Stretch.UniformToFill };
            try { ImageLayer.Children.Add(next); }
            catch { next.Source = null; bitmap.Dispose(); throw; }
            Interlocked.Increment(ref _liveImages);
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
            while (ImageLayer.Children.Count != 0)
                RemoveImage((Image)ImageLayer.Children[^1]);
        }

        private void RemoveImage(Image image)
        {
            if (!ImageLayer.Children.Remove(image)) return;
            Interlocked.Decrement(ref _liveImages);
            var bitmap = image.Source as Bitmap;
            image.Source = null;
            bitmap?.Dispose();
        }

        private bool StartVideo(string file, bool audio, DecodeMode decoder, CancellationToken ct)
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
            _canRetrySoftware = decoder != DecodeMode.Software;
            _playing = file;
            _savedTime = Math.Max(0, startAt);
            _seekTo = _savedTime;
            bool PlayMedia(Media media)
            {
                media.AddOption(VideoDecoder.Option(decoder));
                // Limit frame-level parallelism for explicit CPU playback and CPU fallback.
                // Keep hardware and automatic negotiation untouched.
                if (decoder == DecodeMode.Software) media.AddOption(":avcodec-threads=2");
                media.AddOption(":input-repeat=65535");
                if (!audio) media.AddOption(":no-audio");
                if (file.EndsWith(".gif", StringComparison.OrdinalIgnoreCase))
                    media.AddOption(":demux=avformat");
                _player.Mute = true;
                bool ok = _player.Play(media);
                if (ok) VideoDecoder.Started(_mediaInput != null);
                _player.Mute = true;
                return ok;
            }
            try
            {
                _mediaStream = _cache.TryOpen(file, ct);
                ct.ThrowIfCancellationRequested();
                if (_mediaStream != null)
                {
                    _mediaInput = new CacheVideoInput(_mediaStream);
                    using var media = new Media(_libVlc, _mediaInput);
                    if (PlayMedia(media)) return true;
                    StopNative();
                }
                ct.ThrowIfCancellationRequested();
                using var direct = new Media(_libVlc, file, FromType.FromPath);
                if (PlayMedia(direct)) return true;
                StopNative();
                if (_canRetrySoftware && !ct.IsCancellationRequested)
                {
                    _canRetrySoftware = false;
                    VideoDecoder.Retrying();
                    return StartVideo(file, audio, DecodeMode.Software, ct);
                }
                Log.Write($"A lejatszas nem indult el: {file}");
                return false;
            }
            catch
            {
                StopNative();
                throw;
            }
        }

        private void StopNative()
        {
            // Keep the managed input alive until native playback has stopped
            // and the retained media reference has been detached.
            if (_player != null)
            {
                _player.Stop();
                _player.Media = null;
            }
            var input = _mediaInput;
            var stream = _mediaStream;
            _mediaInput = null;
            _mediaStream = null;
            try { input?.Dispose(); }
            finally { stream?.Dispose(); }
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

    }
}
