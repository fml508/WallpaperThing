using System.Diagnostics;
using Avalonia;
using Avalonia.Headless;
using Avalonia.Threading;
using SkiaSharp;
using WallpaperEngine.Services;
using WallpaperEngine.Services.Caching;
using WallpaperEngine.Services.Transitions;
using WallpaperEngine.Views;

DecoderChecks.Run();
int rounds = args.Length == 0 ? 100 : Math.Clamp(int.Parse(args[0]), 10, 10000);
bool allFades = args.Contains("--fade");
AppBuilder.Configure<Application>().UseSkia()
    .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
    .SetupWithoutStarting();
using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(2 + rounds / 30));
var folder = Directory.CreateTempSubdirectory("WallpaperStillTest-");
Exception? error = null;
bool done = false;
static void Require(bool ok, string description)
{
    if (!ok) throw new Exception(description);
}
Dispatcher.UIThread.Post(async () =>
{
    var cache = new MediaRamCache(() => 8L * 1024 * 1048576);
    cache.Configure(true,128);
    var view = new MainWindow(cache) { Width = 480, Height = 270 };
    using var proc = Process.GetCurrentProcess();
    async Task Wait()
    {
        while (view.IsTransitioning || MainWindow.ActiveDecodes > 0) await Task.Delay(2,timeout.Token);
    }
    try
    {
        var paths = new string[5];
        for (int i=0; i<paths.Length; i++)
        {
            paths[i] = Path.Combine(folder.FullName, $"árvíz-{i}.png");
            using var picture = i==0 ? new SKBitmap(1080,1920) : new SKBitmap(1920,1080);
            picture.Erase(new SKColor((byte)(i*40),80,155));
            using var data = picture.Encode(SKEncodedImageFormat.Png,100);
            using var file = File.Create(paths[i]);
            data.SaveTo(file);
        }
        view.Show();
        var fade = new TransitionOptions("Áttűnés",100,MotionDirection.Default,null);
        long warmed = 0;
        for (int i=0; i<rounds; i++)
        {
            view.ShowMedia(paths[i%5], (allFades || i%10==0) ? fade : TransitionOptions.None, false);
            await Wait();
            Require(MainWindow.LiveImages==1 && cache.Stats.ActiveLeases==0 &&
                MainWindow.Decoded==i+1 && MainWindow.DecodeErrors==0, $"ownership at {i}");
            if (i==4) warmed = cache.Stats.DiskBytes;
            if (i>=5) Require(warmed==cache.Stats.DiskBytes, "warm playlist reread");
            if ((i+1)%100==0 || i==9)
            {
                proc.Refresh();
                Console.WriteLine($"{i+1} stills, private={proc.PrivateMemorySize64/1048576d:F1} MiB, RSS={proc.WorkingSet64/1048576d:F1} MiB, handles={proc.HandleCount}, leases={cache.Stats.ActiveLeases}");
            }
        }
        for (int j=0; j<10; j++)
        {
            view.ShowMedia(paths[(rounds+j)%5],fade,false);
            await Task.Delay(20,timeout.Token);
            cache.UpdatePlayback(true,false,CacheRetention.Automatic,0);
            view.Apply(PlaybackAction.Stop);
            await Wait();
            Require(MainWindow.LiveImages==0 && cache.Stats.Entries==5, "stop during image load or animation");
            cache.UpdatePlayback(false,false,CacheRetention.Automatic,1000);
            view.Apply(PlaybackAction.Run);
            await Wait();
            Require(MainWindow.LiveImages==1 && warmed==cache.Stats.DiskBytes, "resume from RAM");
        }
        cache.UpdatePlayback(true,true,CacheRetention.Keep,2000);
        view.Apply(PlaybackAction.StopAndClear);
        await Wait();
        Require(cache.Stats is { ResidentBytes:0, ActiveLeases:0, ReservedBytes:0, RetiredBytes:0 } &&
            MainWindow.LiveImages==0 && MainWindow.DecodeErrors==0, "hard stop cleanup");
        done=true;
    }
    catch(Exception e) { error=e; }
    finally
    {
        try { await view.ShutdownAsync(); }
        catch(Exception e) { error ??= e; }
        cache.Clear();
        timeout.Cancel();
    }
});
try { Dispatcher.UIThread.MainLoop(timeout.Token); }
finally { folder.Delete(true); }
if (error!=null) throw error;
if (!done) throw new TimeoutException();
Console.WriteLine($"PASS: {rounds} stills, 10 stop/resume cycles, no warm reload, no remaining layer images or cache leases");
