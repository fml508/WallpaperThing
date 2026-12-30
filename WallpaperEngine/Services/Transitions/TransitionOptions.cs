using System;
using System.Collections.Generic;
using System.Linq;

namespace WallpaperEngine.Services.Transitions;

public enum MotionDirection { Default, Left, Right, Up, Down, Random }
public enum TransitionKind { None, Random, Fade, Slide, VerticalSlide, Rotate3D, ZoomIn, ZoomOut,
    ZoomFade, FadeBlack, Push, Wipe, DiagonalSlide, Rotate, FlipHorizontal, FlipVertical,
    Cube, CircleReveal, Pixelate, BlurFade, Glitch }

public sealed record TransitionDefinition(string Name, TransitionKind Kind, bool Directional);

public sealed record TransitionOptions(string Name, int DurationMs, MotionDirection Direction, string[]? RandomEffects)
{
    public static TransitionOptions None { get; } = new("Nincs", 800, MotionDirection.Default, null);
}

public static class TransitionCatalog
{
    private static readonly TransitionDefinition[] Definitions =
    {
        new("Nincs", TransitionKind.None, false),
        new("Áttűnés", TransitionKind.Fade, false),
        new("Csúsztatás", TransitionKind.Slide, true),
        new("Függőleges csúsztatás", TransitionKind.VerticalSlide, true),
        new("3D forgatás", TransitionKind.Rotate3D, false),
        new("Nagyítás", TransitionKind.ZoomIn, false),
        new("Kicsinyítés", TransitionKind.ZoomOut, false),
        new("Nagyítás és áttűnés", TransitionKind.ZoomFade, false),
        new("Feketébe áttűnés", TransitionKind.FadeBlack, false),
        new("Kitolás", TransitionKind.Push, true),
        new("Felfedés", TransitionKind.Wipe, true),
        new("Átlós csúsztatás", TransitionKind.DiagonalSlide, true),
        new("Forgatás", TransitionKind.Rotate, true),
        new("Vízszintes átfordulás", TransitionKind.FlipHorizontal, true),
        new("Függőleges átfordulás", TransitionKind.FlipVertical, true),
        new("Kockaforgatás", TransitionKind.Cube, true),
        new("Kör alakú felfedés", TransitionKind.CircleReveal, false),
        new("Pixelesedés", TransitionKind.Pixelate, false),
        new("Elmosódás és áttűnés", TransitionKind.BlurFade, false),
        new("Glitch", TransitionKind.Glitch, false),
        new("Véletlenszerű", TransitionKind.Random, true)
    };

    public static IReadOnlyList<TransitionDefinition> All { get; } = Array.AsReadOnly(Definitions);
    public static IReadOnlyList<TransitionDefinition> Effects { get; } =
        Array.AsReadOnly(Definitions.Where(d => d.Kind is not (TransitionKind.None or TransitionKind.Random)).ToArray());
    public static TransitionDefinition Find(string? name) =>
        Definitions.FirstOrDefault(d => d.Name == name) ?? Definitions[1];

    public static int ClampDuration(int ms) => Math.Clamp(ms, 100, 3000);
    public static MotionDirection NormalizeDirection(MotionDirection direction) =>
        Enum.IsDefined(direction) ? direction : MotionDirection.Default;

    // null means legacy/default settings: all real effects. An explicit empty list
    // remains empty (random mode then makes a direct switch).
    public static string[] NormalizeRandomEffects(IEnumerable<string>? names)
    {
        if (names == null) return Effects.Select(d => d.Name).ToArray();
        var allowed = new HashSet<string>(names, StringComparer.Ordinal);
        return Effects.Where(d => allowed.Contains(d.Name)).Select(d => d.Name).ToArray();
    }

    public static (TransitionKind Kind, int DurationMs, MotionDirection Direction) Resolve(
        TransitionOptions options, Random? random = null)
    {
        random ??= Random.Shared;
        var definition = Find(options.Name);
        if (definition.Kind == TransitionKind.Random)
        {
            var names = NormalizeRandomEffects(options.RandomEffects);
            definition = names.Length == 0 ? Definitions[0] : Find(names[random.Next(names.Length)]);
        }
        var direction = NormalizeDirection(options.Direction);
        if (definition.Directional && direction == MotionDirection.Random)
            direction = (MotionDirection)random.Next((int)MotionDirection.Left, (int)MotionDirection.Down + 1);
        if (!definition.Directional) direction = MotionDirection.Default;
        return (definition.Kind, ClampDuration(options.DurationMs), direction);
    }

    // Direction describes movement of the incoming image, not its starting location.
    public static (int X, int Y) Vector(MotionDirection direction, bool vertical = false)
    {
        if (vertical)
            return direction is MotionDirection.Right or MotionDirection.Down ? (0, 1) : (0, -1);
        return direction switch
        {
            MotionDirection.Right => (1, 0), MotionDirection.Up => (0, -1),
            MotionDirection.Down => (0, 1), _ => (-1, 0)
        };
    }
}
