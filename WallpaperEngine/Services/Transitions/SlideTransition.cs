using System;
using Avalonia;

namespace WallpaperEngine.Services.Transitions;

internal sealed class SlideTransition : FrameTransition
{
    private readonly TransitionKind _kind;
    private readonly MotionDirection _direction;
    public SlideTransition(TimeSpan duration, TransitionKind kind, MotionDirection direction) : base(duration)
    { _kind = kind; _direction = direction; }

    protected override void Apply(Visual a, Visual b, double p, double w, double h, bool forward)
    {
        var (x, y) = TransitionCatalog.Vector(_direction, _kind == TransitionKind.VerticalSlide);
        if (_kind == TransitionKind.DiagonalSlide)
        {
            if (x == 0) x = y;
            if (y == 0) y = x;
        }
        if (!forward) { x = -x; y = -y; }
        a.Opacity = b.Opacity = 1;
        double scale = _kind == TransitionKind.Push ? 1 - .12 * p : 1;
        Transform(a, sx: scale, sy: scale, x: x * w * p, y: y * h * p);
        Transform(b, x: -x * w * (1 - p), y: -y * h * (1 - p));
    }
}
