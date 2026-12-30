using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Media;
using Avalonia.Threading;

namespace WallpaperEngine.Services.Transitions;

// The caller runs and cancels animations on the UI thread. Only two
// existing visuals are animated; no additional native video player is used.
internal abstract class FrameTransition : IPageTransition
{
    private readonly TimeSpan _duration;
    protected FrameTransition(TimeSpan duration) => _duration = duration;

    public async Task Start(Visual? from, Visual? to, bool forward, CancellationToken cancellationToken)
    {
        if (from == null || to == null || cancellationToken.IsCancellationRequested) return;
        Dispatcher.UIThread.VerifyAccess();
        var a = new VisualState(from);
        var b = new VisualState(to);
        bool restored = false;
        void Restore()
        {
            if (restored) return;
            restored = true;
            try { End(); }
            finally { a.Restore(); b.Restore(); _firstVisual = null; }
        }

        // Cancellation is synchronous on the UI thread in MainWindow.CancelLoad.
        // Restore before the next operation removes or reuses the incoming image.
        using var registration = cancellationToken.Register(() =>
        {
            if (Dispatcher.UIThread.CheckAccess()) Restore();
        });
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            to.Opacity = 0;
            // The outgoing control already has the correct arranged extent.
            double width = Math.Max(1, from.Bounds.Width), height = Math.Max(1, from.Bounds.Height);
            Begin(from, to);
            cancellationToken.ThrowIfCancellationRequested();
            var clock = Stopwatch.StartNew();
            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                double p = Math.Clamp(clock.Elapsed.TotalMilliseconds / _duration.TotalMilliseconds, 0, 1);
                // Smoothstep, with endpoints fixed at 0 and 1.
                Apply(from, to, p * p * (3 - 2 * p), width, height, forward);
                if (p >= 1) break;
                await Task.Delay(16, cancellationToken);
            }
        }
        finally { Restore(); }
    }

    protected virtual void Begin(Visual from, Visual to) { }
    protected virtual void End() { }
    protected abstract void Apply(Visual a, Visual b, double p, double w, double h, bool forward);

    private readonly MatrixTransform _first = new(), _second = new();
    private Visual? _firstVisual;
    protected void Transform(Visual v, double sx = 1, double sy = 1, double x = 0, double y = 0,
        double angle = 0, double shear = 0)
    {
        double r = angle * Math.PI / 180;
        double c = Math.Cos(r), s = Math.Sin(r);
        _firstVisual ??= v;
        var transform = ReferenceEquals(v, _firstVisual) ? _first : _second;
        transform.Matrix = new Matrix(sx * c, sx * s, -sy * s + shear, sy * c, x, y);
        if (!ReferenceEquals(v.RenderTransform, transform)) v.RenderTransform = transform;
    }

    private sealed class VisualState
    {
        private readonly Visual _visual;
        private readonly double _opacity;
        private readonly ITransform? _transform;
        private readonly Geometry? _clip;
        private readonly IEffect? _effect;
        public VisualState(Visual visual)
        {
            _visual = visual; _opacity = visual.Opacity; _transform = visual.RenderTransform;
            _clip = visual.Clip; _effect = visual.Effect;
        }
        public void Restore()
        {
            _visual.Opacity = _opacity; _visual.RenderTransform = _transform;
            _visual.Clip = _clip; _visual.Effect = _effect;
        }
    }
}
