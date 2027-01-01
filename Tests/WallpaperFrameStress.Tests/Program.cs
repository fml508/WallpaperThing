// Run in a separate process. The two forced heap measurements are test-only.
using System.Diagnostics;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Headless;
using Avalonia.Media.Imaging;
using LibVLCSharp.Shared;
using WallpaperEngine.Services.Rendering;
using WallpaperEngine.Services.Performance;
using WallpaperEngine.Services.Caching;

if (args.Length < 1 || !File.Exists(args[0]))
{
    Console.Error.WriteLine("Usage: WallpaperFrameStress.Tests <local test clip, >= 2 s> [captures: 30-5000] [--4k]");
    return 2;
}
int count = args.Length > 1 ? int.Parse(args[1]) : 150;
if (count is < 30 or > 5000) return 2;
bool full = args.Skip(2).Contains("--4k");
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

// Only the small generated PNG uses a fixed memory allowance. Do not let
// an intentional low-memory bypass in the real video cache invalidate this test.
var pngCache = new MediaRamCache(() => 1024L * 1024 * 1024);
pngCache.Configure(true, 128);
var temp = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N")+".png");
try
{
    // Only the synthetic test pattern is stored in the temp directory.
    using var pattern = new WriteableBitmap(new PixelSize(642,360), new Vector(96,96),
        Avalonia.Platform.PixelFormat.Bgra8888, Avalonia.Platform.AlphaFormat.Opaque);
    using (var pixels = pattern.Lock())
    {
        byte[] bytes = new byte[pixels.RowBytes * pixels.Size.Height];
        new Random(12).NextBytes(bytes);
        Marshal.Copy(bytes,0,pixels.Address,bytes.Length);
    }
    using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
        pattern.Save(output);
    var size = new FileInfo(temp).Length;
    if (size <= 0 || size > 2 * MiB)
        throw new InvalidDataException($"Unexpected PNG fixture size: {size} bytes");
    using var encoded = OpenTestPng(pngCache, temp);
    if (encoded.Length != size || pngCache.Stats.ActiveLeases != 1)
        throw new InvalidDataException("Expected one cached reader for the complete PNG");
    using var photo = Bitmap.DecodeToWidth(encoded,321);
    using var direct = File.OpenRead(temp);
    using var reference = Bitmap.DecodeToWidth(direct,321);
    Console.WriteLine($"Decoded PNG: cache={photo.PixelSize} file={reference.PixelSize}");
    if (photo.PixelSize!=reference.PixelSize || !Copy(photo).AsSpan().SequenceEqual(Copy(reference))) throw new Exception("Cached PNG differs from file");
}
finally
{
    pngCache.Clear();
    File.Delete(temp);
}
var afterPng = pngCache.Stats;
if (afterPng.ResidentBytes != 0 || afterPng.ReservedBytes != 0 || afterPng.ActiveLeases != 0)
    throw new Exception($"PNG fixture did not release its memory: {afterPng}");
Console.WriteLine("PASS: native and direct PNG decode produce identical pixels");

static Stream OpenTestPng(MediaRamCache fixture, string path)
{
    // Only retry a declined open. Never retry a decode failure or pixel mismatch.
    for (int attempt = 1; attempt <= 4; attempt++)
    {
        if (fixture.TryOpen(path, default) is { } reader)
            return reader;
        var stats = fixture.Stats;
        var file = new FileInfo(path);
        string info = $"PNG cache attempt {attempt}/4 declined. File bytes={(file.Exists ? file.Length : -1)}, " +
            $"available MiB={CacheSizeAdvisor.AvailableBytes()/1048576}, stats={stats}";
        if (attempt == 4 || stats.ReservedBytes != 0 || stats.ActiveLeases != 0 || stats.ResidentBytes != 0)
            throw new IOException(info);
        Console.Error.WriteLine("WARN: " + info);
        Thread.Sleep(40 << (attempt - 1));
    }
    throw new InvalidOperationException("Unexpected end of PNG cache check");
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
if (MemoryFrameProvider.Fit(3840,2160,1360,768)!=(1360u,765u) ||
    MemoryFrameProvider.Fit(1080,1920,1920,1080)!=(607u,1080u) ||
    MemoryFrameProvider.Fit(640,360,1920,1080)!=(640u,360u))
    throw new Exception("Invalid fitted frame dimensions");
foreach(var bounds in new[]{(1920u,1080u),(1360u,768u),(642u,359u)})
{
    var incoming = MemoryFrameProvider.CaptureDetailedAsync(lib,cache,file,0,bounds.Item1,bounds.Item2,
        default,fitSource:true).GetAwaiter().GetResult();
    using var image=incoming.Frame ?? throw new Exception($"Incoming decode: {incoming.Failure}");
    if (image.PixelSize.Width>bounds.Item1 || image.PixelSize.Height>bounds.Item2 ||
        MemoryFrameProvider.BufferBytes>MemoryFrameProvider.IdleLimit ||
        MemoryFrameProvider.ActiveDecoders!=0 || cache.Stats.ActiveLeases!=0)
        throw new Exception("Incoming bounds or retention error");
    Console.WriteLine($"PASS: fitted first frame {image.PixelSize}, scratch={MemoryFrameProvider.BufferBytes}");
}
var memory = StorageDiagnostics.Memory(process);
if (memory.WorkingSet<=0 || memory.PrivateCommit<=0 ||
    memory.PrivateWorkingSet>memory.WorkingSet) throw new Exception("Invalid memory counters");
Console.WriteLine($"PASS: RSS={memory.WorkingSet}, private commit={memory.PrivateCommit}, private RSS={memory.PrivateWorkingSet?.ToString() ?? "unavailable"}");
var batch = Enumerable.Range(0, 4).Select(n => MemoryFrameProvider.CaptureDetailedAsync(
    lib,cache,file, n*400, 640,360,default)).ToArray();
var results = Task.WhenAll(batch).GetAwaiter().GetResult();
foreach (var result in results) result.Frame?.Dispose();
Console.WriteLine($"Parallel requests: {results.Count(x=>x.Frame!=null)}/4. Outcomes: {string.Join(", ",results.Select(x=>x.Failure))}");
if (results.Any(x => x.Frame==null)) throw new Exception("Parallel requests failed; see outcomes above");
if (MemoryFrameProvider.ActiveDecoders != 0 || cache.Stats.ActiveLeases != 0)
    throw new Exception("Leaked parallel capture");
long baseline = 0;
int recovered=0;
for (int i = 1; i <= count; i++)
{
    if (i == count / 2) cache.Configure(false, 512);
    if (i == count * 3 / 4) cache.Configure(true, 512);
    var (w, h) = (i % 5) switch
    {
        0 => full ? (3840u,2160u) : (1920u,1080u), 1 => (1280u,720u), 2 => (642u,360u),
        3 => (360u,640u), _ => (1280u,720u)
    };
    var capture=Task.Run(()=>MemoryFrameProvider.CaptureDetailedAsync(
        lib,cache,file,(i*137)%1950,w,h,default)).GetAwaiter().GetResult();
    using (var frame = capture.Frame ?? throw new Exception($"Capture failed at {i}: {capture.Failure}"))
    {
        if (capture.Retried) recovered++;
        int d=capture.Retried && w>1920 ? 2 : 1;
        if (frame.PixelSize.Width != w/d || frame.PixelSize.Height != h/d) throw new Exception("Wrong size");
    }
    if (MemoryFrameProvider.ActiveDecoders != 0 || cache.Stats.ActiveLeases != 0)
        throw new Exception("Outstanding decoder or cache lease");
    if (MemoryFrameProvider.BufferBytes > MemoryFrameProvider.IdleLimit)
        throw new Exception("Oversized scratch surface retained");
    if (i == 10) baseline = GC.GetTotalMemory(true);
    if (i % 25 == 0 || i == 10 || i == count)
    {
        process.Refresh();
        Console.WriteLine($"{i} frames, managed={GC.GetTotalMemory(false)/(double)MiB:F1} MiB, RSS={process.WorkingSet64/(double)MiB:F1} MiB, scratch={MemoryFrameProvider.BufferBytes/(double)MiB:F1} MiB");
    }
}
Console.WriteLine($"Recovered on retry: {recovered}, maximum requested width: {(full ? 3840 : 1920)}");
long growth = GC.GetTotalMemory(true) - baseline;
if (growth > 24 * MiB) throw new Exception($"Excess live managed memory: {growth} bytes");
cache.Clear();
MemoryFrameProvider.Trim(force: true);
if (cache.Stats.ResidentBytes != 0 || MemoryFrameProvider.BufferBytes != 0)
    throw new Exception("Cache or scratch memory still allocated");
Console.WriteLine($"PASS: {count} captures, managed growth after warmup={growth/(double)MiB:F2} MiB, no remaining scratch or leased media");
return 0;
