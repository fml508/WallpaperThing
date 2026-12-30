using System;
using Avalonia;

namespace WallpaperEngine.Services.Transitions;

internal sealed class ZoomTransition : FrameTransition
{
    private readonly TransitionKind _kind;
    private readonly MotionDirection _direction;
    public ZoomTransition(TimeSpan duration, TransitionKind kind, MotionDirection direction) : base(duration)
    { _kind = kind; _direction = direction; }

    protected override void Apply(Visual a, Visual b, double p, double w, double h, bool forward)
    {
        a.Opacity = 1; b.Opacity = p;
        switch (_kind)
        {
            case TransitionKind.ZoomIn:
                Transform(b, sx: .55 + .45 * p, sy: .55 + .45 * p);
                break;
            case TransitionKind.ZoomOut:
                a.Opacity = 1 - p;
                Transform(a, sx: 1 - .4 * p, sy: 1 - .4 * p);
                b.Opacity = p;
                break;
            case TransitionKind.ZoomFade:
                Transform(a, sx: 1 + .13 * p, sy: 1 + .13 * p);
                Transform(b, sx: 1.18 - .18 * p, sy: 1.18 - .18 * p);
                break;
            case TransitionKind.FadeBlack:
                a.Opacity = Math.Max(0, 1 - 2 * p);
                b.Opacity = Math.Max(0, 2 * p - 1);
                break;
            case TransitionKind.Rotate:
                double sign = _direction is MotionDirection.Right or MotionDirection.Down ? 1 : -1;
                Transform(b, sx: .65 + .35 * p, sy: .65 + .35 * p,
                    angle: sign * (forward ? 1 : -1) * 55 * (1 - p));
                break;
        }
    }
}
