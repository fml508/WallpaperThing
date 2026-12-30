// Run in a separate process. The two forced heap measurements are test-only.
using System.Diagnostics;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Headless;
using Avalonia.Media.Imaging;
using LibVLCSharp.Shared;
using WallpaperEngine.Services.Rendering;
using WallpaperEngine.Services.Caching;

if (args.Length < 1 || !File.Exists(args[0]))
{
    Console.Error.WriteLine("Usage: WallpaperFrameStress.Tests <local test clip, >= 2 s> [captures: 30-5000]");
    return 2;
}
int count = args.Length > 1 ? int.Parse(args[1]) : 150;
if (count is < 30 or > 5000) return 2;
var file = Path.GetFullPath(args[0]);
AppBuilder.Configure<Application>().UseSkia()
    .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
    .SetupWithoutStarting();
Core.Initialize();
using var lib = new LibVLC("--quiet", "--no-audio", "--no-video-title-show", "--no-osd", "--no-snapshot-preview");
var cache = new MediaRamCache();
cache.Configure(true, 512);
using var process = Process.GetCurrentProcess();
const long MiB = 1048576;
Bitmap? Get(uint width, uint height, int n, CancellationToken token = default) =>
    Task.Run(() => MemoryFrameProvider.CaptureAsync(lib, cache, file, n % 10 * 100, width, height, token))
        .GetAwaiter().GetResult();

static byte[] Copy(Bitmap image)
{
    int pitch = image.PixelSize.Width * 4;
    int size = pitch * image.PixelSize.Height;
    var buffer = Marshal.AllocHGlobal(size);
    try
    {
        image.CopyPixels(new PixelRect(image.PixelSize), buffer, size, pitch);
        var pixels = new byte[size];
        Marshal.Copy(buffer, pixels, 0, size);
        return pixels;
    }
    finally { Marshal.FreeHGlobal(buffer); }
}

using (var first = Get(320,180,0) ?? throw new Exception("Initial frame unavailable"))
{
    var pixels = Copy(first);
    using var second = Get(320,180,8) ?? throw new Exception("Second frame unavailable");
    if (!pixels.AsSpan().SequenceEqual(Copy(first))) throw new Exception("Returned bitmap aliases the scratch surface");
    if (pixels.All(x => x == 0)) throw new Exception("Expected a visible test pattern");
}
using (var cancel = new CancellationTokenSource())
{
    cancel.Cancel();
    try { using var image = Get(1280,720,0,cancel.Token); throw new Exception("Pre-cancel ignored"); }
    catch (OperationCanceledException) { }
}
if (Get(0,0,0) != null || Get(3841,2160,0) != null) throw new Exception("Invalid dimensions accepted");
Console.WriteLine("PASS: frame ownership, size guard and cancellation");
long baseline = 0;
for (int i = 1; i <= count; i++)
{
    if (i == count / 2) cache.Configure(false, 512);
    if (i == count * 3 / 4) cache.Configure(true, 512);
    var (w, h) = (i % 5) switch
    {
        0 => (1920u,1080u), 1 => (1280u,720u), 2 => (642u,360u),
        3 => (360u,640u), _ => (1280u,720u)
    };
    using (var frame = Get(w,h,i) ?? throw new Exception("Capture failed at " + i))
        if (frame.PixelSize.Width != w || frame.PixelSize.Height != h) throw new Exception("Wrong size");
    if (MemoryFrameProvider.ActiveDecoders != 0 || cache.Stats.ActiveLeases != 0)
        throw new Exception("Outstanding decoder or cache lease");
    if (i == 10) baseline = GC.GetTotalMemory(true);
    if (i % 25 == 0 || i == 10 || i == count)
    {
        process.Refresh();
        Console.WriteLine($"{i} frames, managed={GC.GetTotalMemory(false)/(double)MiB:F1} MiB, RSS={process.WorkingSet64/(double)MiB:F1} MiB, scratch={MemoryFrameProvider.BufferBytes/(double)MiB:F1} MiB");
    }
}
long growth = GC.GetTotalMemory(true) - baseline;
if (growth > 24 * MiB) throw new Exception($"Excess live managed memory: {growth} bytes");
cache.Clear();
MemoryFrameProvider.Trim(force: true);
if (cache.Stats.ResidentBytes != 0 || MemoryFrameProvider.BufferBytes != 0)
    throw new Exception("Cache or scratch memory still allocated");
Console.WriteLine($"PASS: {count} captures, managed growth after warmup={growth/(double)MiB:F2} MiB, no remaining scratch or leased media");
return 0;
