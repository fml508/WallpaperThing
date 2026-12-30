using System;
using Avalonia;

namespace WallpaperEngine.Services.Transitions;

// Lightweight 2D projection approximation, not a 3D scene or GPU shader.
internal sealed class FoldTransition : FrameTransition
{
    private readonly TransitionKind _kind;
    private readonly MotionDirection _direction;
    public FoldTransition(TimeSpan duration, TransitionKind kind, MotionDirection direction) : base(duration)
    { _kind = kind; _direction = direction; }
    protected override void Apply(Visual a, Visual b, double p, double w, double h, bool forward)
    {
        bool vertical = _kind == TransitionKind.FlipVertical ||
            (_kind == TransitionKind.Cube && _direction is MotionDirection.Up or MotionDirection.Down);
        double sign = (_direction is MotionDirection.Right or MotionDirection.Down ? 1 : -1) * (forward ? 1 : -1);
        if (_kind == TransitionKind.Cube)
        {
            double u = Math.Max(.001, Math.Cos(p * Math.PI / 2));
            double v = Math.Max(.001, Math.Sin(p * Math.PI / 2));
            a.Opacity = 1 - .35 * p; b.Opacity = .65 + .35 * p;
            Transform(a, sx: vertical ? 1 : u, sy: vertical ? u : 1,
                x: vertical ? 0 : sign * w * p / 2, y: vertical ? sign * h * p / 2 : 0,
                shear: vertical ? 0 : sign * .15 * p);
            Transform(b, sx: vertical ? 1 : v, sy: vertical ? v : 1,
                x: vertical ? 0 : -sign * w * (1-p) / 2, y: vertical ? -sign * h * (1-p) / 2 : 0,
                shear: vertical ? 0 : -sign * .15 * (1-p));
            return;
        }
        double scale = Math.Max(.001, Math.Abs(Math.Cos(Math.PI * p)));
        a.Opacity = p < .5 ? 1 : 0; b.Opacity = p < .5 ? 0 : 1;
        Transform(a, sx: vertical ? 1 : scale, sy: vertical ? scale : 1,
            x: vertical ? 0 : sign * w * .08 * (1-scale), y: vertical ? sign * h * .08 * (1-scale) : 0);
        Transform(b, sx: vertical ? 1 : scale, sy: vertical ? scale : 1,
            x: vertical ? 0 : -sign * w * .08 * (1-scale), y: vertical ? -sign * h * .08 * (1-scale) : 0);
    }
}
