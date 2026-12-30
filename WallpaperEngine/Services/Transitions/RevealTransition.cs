using System;
using Avalonia;
using Avalonia.Media;

namespace WallpaperEngine.Services.Transitions;

internal sealed class RevealTransition : FrameTransition
{
    private readonly TransitionKind _kind;
    private readonly MotionDirection _direction;
    private readonly EllipseGeometry _circle = new();
    private readonly RectangleGeometry _rectangle = new();
    public RevealTransition(TimeSpan duration, TransitionKind kind, MotionDirection direction) : base(duration)
    { _kind = kind; _direction = direction; }
    protected override void Apply(Visual a, Visual b, double p, double w, double h, bool forward)
    {
        a.Opacity = b.Opacity = 1;
        if (_kind == TransitionKind.CircleReveal)
        {
            double r = Math.Sqrt(w * w + h * h) * .5 * p;
            _circle.Rect = new Rect(w / 2 - r, h / 2 - r, 2 * r, 2 * r);
            if (b.Clip != _circle) b.Clip = _circle;
        }
        else
        {
            var (x, y) = TransitionCatalog.Vector(_direction);
            if (!forward) { x = -x; y = -y; }
            _rectangle.Rect = x != 0
                ? new Rect(x < 0 ? w * (1 - p) : 0, 0, w * p, h)
                : new Rect(0, y < 0 ? h * (1 - p) : 0, w, h * p);
            if (b.Clip != _rectangle) b.Clip = _rectangle;
        }
    }
}
