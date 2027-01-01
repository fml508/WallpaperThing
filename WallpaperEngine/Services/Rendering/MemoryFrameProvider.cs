using System;
using System.Globalization;
using SkiaSharp;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using LibVLCSharp.Shared;
using WallpaperEngine.Services.Caching;
using MediaPlayer = LibVLCSharp.Shared.MediaPlayer;

namespace WallpaperEngine.Services.Rendering;

public enum FrameFailure { None, Busy, Timeout, Ended, Decoder, Play, Size, Output, Png, Unexpected }
public readonly record struct FrameResult(Bitmap? Frame, FrameFailure Failure, bool Retried = false);

// All monitors share one bounded RV32 scratch surface. A native player exists
// only while extracting a frame. The main hardware player is independent.
public static class MemoryFrameProvider
{
    private static readonly SemaphoreSlim Gate = new(1, 1);
    private static IntPtr _allocation;
    private static int _capacity, _active, _trimRequested;
    private static long _lastRelease;
    // Enough for aligned 720p. Never pin a monitor-sized 4K scratch buffer
    // between transitions. Returned bitmaps have their own storage.
    internal const int IdleLimit = 4 * 1024 * 1024;
    internal static (uint Width, uint Height) Fit(uint width, uint height, uint maxWidth, uint maxHeight)
    {
        if (width == 0 || height == 0 || maxWidth == 0 || maxHeight == 0) return (0, 0);
        if (width <= maxWidth && height <= maxHeight) return (width, height);
        if ((ulong)width * maxHeight >= (ulong)height * maxWidth)
            return (maxWidth, Math.Max(1u, (uint)((ulong)height * maxWidth / width)));
        return (Math.Max(1u, (uint)((ulong)width * maxHeight / height)), maxHeight);
    }
    public static int ActiveDecoders => Volatile.Read(ref _active);
    public static int BufferBytes => Volatile.Read(ref _capacity);

    private static void FreeBuffer()
    {
        if (_allocation != IntPtr.Zero) Marshal.FreeHGlobal(_allocation);
        _allocation = IntPtr.Zero;
        Volatile.Write(ref _capacity, 0);
    }

    public static void Trim(bool force = false)
    {
        if (force) Volatile.Write(ref _trimRequested, 1);
        if (!Gate.Wait(0)) return;
        try
        {
            if (Interlocked.Exchange(ref _trimRequested, 0) != 0 ||
                Environment.TickCount64 - _lastRelease >= 30000) FreeBuffer();
        }
        finally { Gate.Release(); }
    }

    public static async Task<Bitmap?> CaptureAsync(LibVLC lib, MediaRamCache cache, string file,
        long positionMs, uint width, uint height, CancellationToken ct)
        => (await CaptureDetailedAsync(lib, cache, file, positionMs, width, height, ct).ConfigureAwait(false)).Frame;

    public static async Task<FrameResult> CaptureDetailedAsync(LibVLC lib, MediaRamCache cache, string file,
        long positionMs, uint width, uint height, CancellationToken ct, bool fitSource = false)
    {
        ct.ThrowIfCancellationRequested();
        if (width is 0 or > 3840 || height is 0 or > 2160) return new(null, FrameFailure.Size);
        // Keep a single decoder. Let concurrent screens queue for up to 1.2 s.
        var clock = Stopwatch.StartNew();
        if (!await Gate.WaitAsync(1200, ct).ConfigureAwait(false)) return new(null, FrameFailure.Busy);
        try
        {
            ct.ThrowIfCancellationRequested();
            using var stream = cache.TryOpen(file, ct);
            var result = await AttemptAsync(lib, file, stream, positionMs, width, height, 1200, ct, fitSource)
                .ConfigureAwait(false);
            if (result.Failure is not (FrameFailure.Timeout or FrameFailure.Ended or FrameFailure.Decoder))
                return result;

            // At most one retry, using the same lease and a fresh player. Bound
            // callback waits, never abandon a VLC worker that owns the surface.
            ct.ThrowIfCancellationRequested();
            long remaining = 2000 - clock.ElapsedMilliseconds;
            if (remaining < 250) return result;
            if (stream != null) stream.Position = 0;
            uint divisor = width > 1920 || height > 1080 ? 2u : 1u;
            var retry = await AttemptAsync(lib, file, stream, Math.Max(0, positionMs - 200),
                Math.Max(1u,width/divisor), Math.Max(1u,height/divisor), (int)Math.Min(remaining, 850), ct, fitSource)
                .ConfigureAwait(false);
            return retry with { Retried = true };
        }
        finally
        {
            Volatile.Write(ref _active, 0);
            _lastRelease = Environment.TickCount64;
            if (Interlocked.Exchange(ref _trimRequested, 0) != 0 || ct.IsCancellationRequested || _capacity > IdleLimit)
                FreeBuffer();
            Gate.Release();
        }
    }

    private static async Task<FrameResult> AttemptAsync(LibVLC lib, string file, Stream? stream,
        long positionMs, uint width, uint height, int timeout, CancellationToken ct, bool fitSource)
    {
        int pitch = checked(((int)width * 4 + 31) & ~31);
        int bytes = checked(pitch * (((int)height + 31) & ~31) + 31);
        if (bytes > _capacity)
        {
            FreeBuffer();
            _allocation = Marshal.AllocHGlobal(bytes);
            Volatile.Write(ref _capacity, bytes);
        }
        IntPtr aligned = new((_allocation.ToInt64() + 31) & ~31L);
        uint actualWidth = width, actualHeight = height, visibleWidth = 0, visibleHeight = 0;
        {
            using var input = stream == null ? null : new CacheVideoInput(stream);
            using var media = input == null ? new Media(lib, file, FromType.FromPath) : new Media(lib, input);
            media.AddOption(":no-audio");
            media.AddOption(":no-spu");
            media.AddOption(":avcodec-hw=none");
            media.AddOption(":avcodec-threads=1");
            if (file.EndsWith(".gif", StringComparison.OrdinalIgnoreCase)) media.AddOption(":demux=avformat");
            if (positionMs > 0) media.AddOption(":start-time=" + (positionMs / 1000d).ToString("F3", CultureInfo.InvariantCulture));

            var ready = new TaskCompletionSource<FrameFailure>(TaskCreationOptions.RunContinuationsAsynchronously);
            using var player = new MediaPlayer(lib);
            Volatile.Write(ref _active, 1);
            player.EnableHardwareDecoding = player.EnableKeyInput = player.EnableMouseInput = false;
            // libvlc 3 vmem serializes the lock/unlock pair for this one output.
            // Never call Stop, wait for the UI, or allocate a frame inside VLC.
            player.SetVideoCallbacks((_, planes) =>
            {
                Marshal.WriteIntPtr(planes, aligned);
                return aligned;
            }, (_, _, _) => ready.TrySetResult(FrameFailure.None), null);
            if (!fitSource) player.SetVideoFormat("RV32", width, height, (uint)pitch);
            else
            {
                // Reserve the maximum before Play. VLC supplies the original dimensions.
                // Keep the stride and allocation fixed even if the decoder renegotiates.
                // Do not change opaque: LibVLCSharp uses it for the lock callbacks.
                player.SetVideoFormatCallbacks((ref IntPtr opaque, IntPtr chroma, ref uint w,
                    ref uint h, ref uint stride, ref uint lines) =>
                {
                    if (w == 0 || h == 0 || chroma == IntPtr.Zero) return 0u;
                    var fit = Fit(w, h, width, height);
                    w = actualWidth = fit.Width;
                    h = actualHeight = fit.Height;
                    stride = (uint)pitch;
                    lines = (h + 31u) & ~31u;
                    Marshal.WriteInt32(chroma, 0x32335652); // RV32 on Windows x64
                    return 1u;
                }, null);
            }
            void OnError(object? sender, EventArgs e) => ready.TrySetResult(FrameFailure.Decoder);
            void OnEnd(object? sender, EventArgs e) => ready.TrySetResult(FrameFailure.Ended);

            // The LibVLCSharp 3.x event manager holds a GCHandle until the last
            // handler detaches. Disposing MediaPlayer alone does not detach it.
            player.EncounteredError += OnError;
            try
            {
                player.EndReached += OnEnd;
                try
                {
                    ct.ThrowIfCancellationRequested();
                    if (!player.Play(media)) return new(null, FrameFailure.Play);
                    var outcome = await ready.Task.WaitAsync(TimeSpan.FromMilliseconds(timeout), ct).ConfigureAwait(false);
                    if (outcome != FrameFailure.None) return new(null, outcome);
                    // vmem may report coded dimensions with alignment padding (e.g. 2178
                    // lines for a 2160-line clip). Query visible dimensions outside callbacks.
                    if (fitSource && !player.Size(0, ref visibleWidth, ref visibleHeight))
                        visibleWidth = visibleHeight = 0;
                }
                catch (TimeoutException) { return new(null, FrameFailure.Timeout); }
                finally
                {
                    try { player.Stop(); }
                    finally { player.EndReached -= OnEnd; }
                }
            }
            finally { player.EncounteredError -= OnError; }
        }
        // Stop joins VLC output. Take the last complete frame, including any
        // output produced before Stop completed. Avalonia copies its pixels.
        ct.ThrowIfCancellationRequested();
        if (visibleWidth > 0 && visibleHeight > 0)
        {
            var target = Fit(visibleWidth, visibleHeight, width, height);
            if (target.Width != actualWidth || target.Height != actualHeight)
            {
                // Both pixmaps borrow storage. Scale directly into the final bitmap.
                var output = new WriteableBitmap(new PixelSize((int)target.Width, (int)target.Height),
                    new Vector(96,96), PixelFormat.Bgra8888, AlphaFormat.Opaque);
                try
                {
                    using var pixels = output.Lock();
                    if (pixels.Format != PixelFormat.Bgra8888 || pixels.RowBytes < (int)target.Width * 4)
                        throw new InvalidOperationException("Unsupported output buffer");
                    using var src = new SKPixmap(new SKImageInfo((int)actualWidth, (int)actualHeight,
                        SKColorType.Bgra8888, SKAlphaType.Opaque), aligned, pitch);
                    using var dst = new SKPixmap(new SKImageInfo((int)target.Width, (int)target.Height,
                        SKColorType.Bgra8888, SKAlphaType.Opaque), pixels.Address, pixels.RowBytes);
                    if (!src.ScalePixels(dst, SKFilterQuality.Low))
                        throw new InvalidOperationException("Frame resize failed");
                    ct.ThrowIfCancellationRequested();
                    return new(output, FrameFailure.None);
                }
                catch { output.Dispose(); throw; }
            }
        }
        return new(new WriteableBitmap(PixelFormat.Bgra8888, AlphaFormat.Opaque, aligned,
            new PixelSize((int)actualWidth, (int)actualHeight), new Vector(96, 96), pitch), FrameFailure.None);
    }
}
