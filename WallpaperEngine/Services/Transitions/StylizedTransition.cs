using System;
using Avalonia;
using Avalonia.Media;

namespace WallpaperEngine.Services.Transitions;

internal sealed class StylizedTransition : FrameTransition
{
    private readonly TransitionKind _kind;
    private readonly BlurEffect _oldBlur = new();
    private readonly BlurEffect _newBlur = new();
    public StylizedTransition(TimeSpan duration, TransitionKind kind) : base(duration) => _kind = kind;
    protected override void Apply(Visual a, Visual b, double p, double w, double h, bool forward)
    {
        a.Opacity = 1; b.Opacity = p;
        if (_kind == TransitionKind.BlurFade)
        {
            // Bounded blur, applied only during the transition.
            _oldBlur.Radius = 8 * p;
            _newBlur.Radius = 8 * (1 - p);
            a.Effect = _oldBlur; b.Effect = _newBlur;
        }
        else
        {
            // Short digital displacement, without strobing or full-screen flashes.
            double envelope = Math.Sin(Math.PI * p);
            double offset = Math.Sin(Math.Floor(p * 18) * 2.4) * envelope * w * .025;
            Transform(a, x: -offset, sx: 1 + .02 * envelope);
            Transform(b, x: offset, sx: 1 + .03 * envelope, shear: .025 * envelope);
        }
    }
}
