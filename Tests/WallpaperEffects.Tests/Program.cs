using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using WallpaperEngine.Services.Transitions;

AppBuilder.Configure<Application>().UseSkia()
    .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
    .SetupWithoutStarting();
using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(120));
int passed = 0;
Exception? error = null;
Dispatcher.UIThread.Post(async () =>
{
    try
    {
        foreach (var effect in TransitionCatalog.Effects)
        {
            foreach (int types in new[] {0, 1, 2, 3})
            foreach (bool cancel in new[] { false, true })
            {
                using var first = CreateBitmap((types & 1) != 0);
                using var second = CreateBitmap((types & 2) != 0);
                var a = new Image { Source = first };
                var b = new Image { Source = second };
                var window = new Window
                {
                    Width = 320, Height = 180, Content = new Panel { Children = { a, b } }
                };
                try
                {
                    window.Show();
                    window.UpdateLayout();
                    using var stop = new CancellationTokenSource();
                    var options = new TransitionOptions(effect.Name, 110, MotionDirection.Left, null);
                    var transition = TransitionRegistry.Create(options) ?? throw new Exception(effect.Name);
                    var task = transition.Start(a, b, true, stop.Token);
                    if (cancel)
                    {
                        await Task.Delay(45);
                        stop.Cancel();
                    }
                    try { await task; }
                    catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
                    if (a.Source != first || b.Source != second ||
                        a.Clip != null || b.Clip != null || a.Effect != null || b.Effect != null)
                        throw new Exception($"Stale image or visual effect: {effect.Name}");
                    if (transition is FrameTransition && (a.RenderTransform != null ||
                        b.RenderTransform != null || a.Opacity != 1 || b.Opacity != 1))
                        throw new Exception($"Frame state not restored: {effect.Name}");
                    passed++;
                    Console.WriteLine($"PASS: {effect.Kind} inputs={types} {(cancel ? "cancellation" : "completion")}");
                }
                finally
                {
                    a.Source = b.Source = null;
                    window.Close();
                }
            }
        }
    }
    catch (Exception ex) { error = ex; }
    finally { timeout.Cancel(); }
});
Dispatcher.UIThread.MainLoop(timeout.Token);
if (error != null) throw error;
if (passed != TransitionCatalog.Effects.Count*8) throw new TimeoutException("Effects test timed out");
passed += StillChecks.Run();
Console.WriteLine($"{passed} checks passed.");

static Bitmap CreateBitmap(bool video)
{
    using var source = new WriteableBitmap(new PixelSize(320,180), new Vector(96,96),
        PixelFormat.Bgra8888, AlphaFormat.Opaque);
    using var pixels = source.Lock();
    if (video) return new WriteableBitmap(PixelFormat.Bgra8888, AlphaFormat.Opaque,
        pixels.Address, pixels.Size, pixels.Dpi, pixels.RowBytes);
    return new Bitmap(PixelFormat.Bgra8888, AlphaFormat.Opaque, pixels.Address,
        pixels.Size, pixels.Dpi, pixels.RowBytes);
}
