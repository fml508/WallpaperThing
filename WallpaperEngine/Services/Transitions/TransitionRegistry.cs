using System;
using Avalonia.Animation;

namespace WallpaperEngine.Services.Transitions;

public static class TransitionRegistry
{
    public static IPageTransition? Create(TransitionOptions options)
    {
        var (kind, ms, direction) = TransitionCatalog.Resolve(options);
        var duration = TimeSpan.FromMilliseconds(ms);
        return kind switch
        {
            TransitionKind.None => null,
            TransitionKind.Fade => new CrossFade(duration),
            TransitionKind.Rotate3D => new Rotate3DTransition(duration),
            TransitionKind.Slide when direction == MotionDirection.Default => new PageSlide(duration),
            TransitionKind.VerticalSlide when direction == MotionDirection.Default =>
                new PageSlide(duration, PageSlide.SlideAxis.Vertical),
            TransitionKind.Slide or TransitionKind.VerticalSlide or TransitionKind.Push or TransitionKind.DiagonalSlide =>
                new SlideTransition(duration, kind, direction),
            TransitionKind.ZoomIn or TransitionKind.ZoomOut or TransitionKind.ZoomFade or TransitionKind.FadeBlack or TransitionKind.Rotate =>
                new ZoomTransition(duration, kind, direction),
            TransitionKind.Wipe or TransitionKind.CircleReveal => new RevealTransition(duration, kind, direction),
            TransitionKind.FlipHorizontal or TransitionKind.FlipVertical or TransitionKind.Cube =>
                new FoldTransition(duration, kind, direction),
            TransitionKind.Pixelate => new PixelateTransition(duration),
            TransitionKind.BlurFade or TransitionKind.Glitch => new StylizedTransition(duration, kind),
            _ => new CrossFade(duration)
        };
    }
}
