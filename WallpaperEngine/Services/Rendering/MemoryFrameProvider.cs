using System;
using System.Globalization;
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

// All monitors share one bounded RV32 scratch surface. A native player exists
// only while extracting a frame. The main hardware player is independent.
public static class MemoryFrameProvider
{
    private static readonly SemaphoreSlim Gate = new(1, 1);
    private static IntPtr _allocation;
    private static int _capacity, _active, _trimRequested;
    private static long _lastRelease;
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
    {
        if (width is 0 or > 3840 || height is 0 or > 2160) return null;
        if (!await Gate.WaitAsync(TimeSpan.FromMilliseconds(250), ct).ConfigureAwait(false)) return null;
        try
        {
            ct.ThrowIfCancellationRequested();
            int pitch = checked(((int)width * 4 + 31) & ~31);
            int bytes = checked(pitch * (((int)height + 31) & ~31) + 31);
            if (bytes > _capacity)
            {
                FreeBuffer();
                _allocation = Marshal.AllocHGlobal(bytes);
                Volatile.Write(ref _capacity, bytes);
            }
            IntPtr aligned = new((_allocation.ToInt64() + 31) & ~31L);
            using var stream = cache.TryOpen(file, ct);
            using var input = stream == null ? null : new StreamMediaInput(stream);
            using var media = input == null ? new Media(lib, file, FromType.FromPath) : new Media(lib, input);
            media.AddOption(":no-audio");
            media.AddOption(":no-spu");
            media.AddOption(":avcodec-hw=none");
            media.AddOption(":avcodec-threads=2");
            if (file.EndsWith(".gif", StringComparison.OrdinalIgnoreCase)) media.AddOption(":demux=avformat");
            if (positionMs > 0) media.AddOption(":start-time=" + (positionMs / 1000d).ToString("F3", CultureInfo.InvariantCulture));

            var ready = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            using var player = new MediaPlayer(lib);
            Volatile.Write(ref _active, 1);
            player.EnableHardwareDecoding = player.EnableKeyInput = player.EnableMouseInput = false;
            // libvlc 3 vmem serializes the lock/unlock pair for this one output.
            // Never call Stop, wait for the UI, or allocate a frame inside VLC.
            player.SetVideoCallbacks((_, planes) =>
            {
                Marshal.WriteIntPtr(planes, aligned);
                return aligned;
            }, (_, _, _) => ready.TrySetResult(true), null);
            player.SetVideoFormat("RV32", width, height, (uint)pitch);
            void OnError(object? sender, EventArgs e) => ready.TrySetResult(false);

            // The LibVLCSharp 3.x event manager holds a GCHandle until the last
            // handler detaches. Disposing MediaPlayer alone does not detach it.
            player.EncounteredError += OnError;
            try
            {
                ct.ThrowIfCancellationRequested();
                if (!player.Play(media)) return null;
                if (!await ready.Task.WaitAsync(TimeSpan.FromMilliseconds(1200), ct).ConfigureAwait(false))
                    return null;
            }
            catch (TimeoutException) { return null; }
            finally
            {
                try { player.Stop(); }
                finally { player.EncounteredError -= OnError; }
            }
            // Stop joins VLC output. Take the last complete frame, including any
            // output produced before Stop completed. Avalonia copies its pixels.
            ct.ThrowIfCancellationRequested();
            return new Bitmap(PixelFormat.Bgra8888, AlphaFormat.Opaque, aligned,
                new PixelSize((int)width, (int)height), new Vector(96, 96), pitch);
        }
        finally
        {
            Volatile.Write(ref _active, 0);
            _lastRelease = Environment.TickCount64;
            if (ct.IsCancellationRequested || Interlocked.Exchange(ref _trimRequested, 0) != 0)
                FreeBuffer();
            Gate.Release();
        }
    }
}
