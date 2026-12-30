using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace WallpaperEngine.Services.Transitions;

// At most two tiny proxy bitmaps. Original ownership stays with MainWindow.
// Source and interpolation are restored synchronously before cancellation
// can remove or dispose the visuals.
internal sealed class PixelateTransition : FrameTransition
{
    private Image? _a, _b;
    private Bitmap? _originalA, _originalB, _smallA, _smallB;
    private BitmapInterpolationMode _modeA, _modeB;
    private bool _pixel;
    public PixelateTransition(TimeSpan duration) : base(duration) { }

    protected override void Begin(Visual from, Visual to)
    {
        if (from is not Image a || to is not Image b ||
            a.Source is not Bitmap origA || b.Source is not Bitmap origB) return;
        _a = a; _b = b; _originalA = origA; _originalB = origB;
        _modeA = RenderOptions.GetBitmapInterpolationMode(a);
        _modeB = RenderOptions.GetBitmapInterpolationMode(b);
        _smallA = MakeProxy(origA);
        _smallB = MakeProxy(origB);
    }

    private static Bitmap MakeProxy(Bitmap source)
    {
        var size = source.PixelSize;
        double ratio = Math.Min(1, 96.0 / Math.Max(size.Width, size.Height));
        var target = new PixelSize(Math.Max(1, (int)(size.Width * ratio)),
            Math.Max(1, (int)(size.Height * ratio)));
        if (source is not WriteableBitmap)
            return source.CreateScaledBitmap(target, BitmapInterpolationMode.LowQuality);

        // Skia cannot use CreateScaledBitmap on a writable frame. Draw directly
        // into the small proxy without an intermediate full-resolution copy.
        var proxy = new RenderTargetBitmap(target, new Vector(96,96));
        try
        {
            using var context = proxy.CreateDrawingContext();
            context.DrawImage(source, new Rect(proxy.Size));
            return proxy;
        }
        catch { proxy.Dispose(); throw; }
    }

    protected override void Apply(Visual a, Visual b, double p, double w, double h, bool forward)
    {
        a.Opacity = 1; b.Opacity = p;
        if (_a == null || _b == null || _smallA == null || _smallB == null) return;
        bool pixel = p >= .2 && p < .8;
        if (pixel == _pixel) return;
        _pixel = pixel;
        _a.Source = pixel ? _smallA : _originalA;
        _b.Source = pixel ? _smallB : _originalB;
        RenderOptions.SetBitmapInterpolationMode(_a, pixel ? BitmapInterpolationMode.None : _modeA);
        RenderOptions.SetBitmapInterpolationMode(_b, pixel ? BitmapInterpolationMode.None : _modeB);
    }

    protected override void End()
    {
        if (_a != null) { _a.Source = _originalA; RenderOptions.SetBitmapInterpolationMode(_a, _modeA); }
        if (_b != null) { _b.Source = _originalB; RenderOptions.SetBitmapInterpolationMode(_b, _modeB); }
        if (!ReferenceEquals(_smallA, _originalA)) _smallA?.Dispose();
        if (!ReferenceEquals(_smallB, _originalB)) _smallB?.Dispose();
        _smallA = _smallB = _originalA = _originalB = null;
        _a = _b = null;
        _pixel = false;
    }
}
