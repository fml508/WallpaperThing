using System.Text.Json;
using WallpaperEngine.Services;
using WallpaperEngine.Services.Transitions;

int passed = 0;
void Check(bool ok, string description)
{
    if (!ok) throw new Exception("FAIL: " + description);
    Console.WriteLine("PASS: " + description);
    passed++;
}
var old = JsonSerializer.Deserialize<AppSettings>("""{"Transition":"3D forgatás","IntervalSeconds":10,"Muted":true}""")!;
var legacy = old.GetTransitionOptions();
Check(legacy.Name == "3D forgatás" && legacy.DurationMs == 800 &&
    legacy.Direction == MotionDirection.Default && legacy.RandomEffects!.Length == 19,
    "legacy JSON keeps effect and default duration, direction, random pool");
Check(TransitionCatalog.All.Count == 21 && TransitionCatalog.Effects.Count == 19 &&
    TransitionCatalog.All.Select(e => e.Name).Distinct().Count() == 21 &&
    TransitionCatalog.All.Select(e => e.Kind).Distinct().Count() == 21, "unique catalog: 19 real effects plus None and Random");
Check(TransitionCatalog.Find("invalid").Kind == TransitionKind.Fade &&
    TransitionCatalog.Find(null).Kind == TransitionKind.Fade, "unknown or null effect is safe");
Check(TransitionCatalog.ClampDuration(-1) == 100 && TransitionCatalog.ClampDuration(99999) == 3000 &&
    TransitionCatalog.ClampDuration(1250) == 1250, "duration boundaries");
Check(TransitionCatalog.NormalizeDirection((MotionDirection)999) == MotionDirection.Default, "invalid direction normalized");
Check(TransitionCatalog.NormalizeRandomEffects(new[] { "Nincs", "Véletlenszerű", "Áttűnés", "Áttűnés", "unknown" })
    .SequenceEqual(new[] { "Áttűnés" }), "random pool filters invalid entries, pseudo-effects and duplicates");
Check(TransitionCatalog.Resolve(new("Véletlenszerű", 800, MotionDirection.Random, Array.Empty<string>())).Kind
    == TransitionKind.None, "explicit empty random pool performs direct switch");
Check(TransitionCatalog.Resolve(new("Véletlenszerű", 800, MotionDirection.Default, new[] { "Glitch" })).Kind
    == TransitionKind.Glitch, "single checked random effect is respected");
var chosen = new HashSet<TransitionKind>();
var rng = new Random(123);
for (int i = 0; i < 128; i++)
    chosen.Add(TransitionCatalog.Resolve(new("Véletlenszerű", 800, MotionDirection.Default,
        new[] { "Nagyítás", "Kör alakú felfedés" }), rng).Kind);
Check(chosen.SetEquals(new[]{TransitionKind.ZoomIn, TransitionKind.CircleReveal}), "random choice restricted to enabled pool");
var directions = new HashSet<MotionDirection>();
for (int i = 0; i < 128; i++)
    directions.Add(TransitionCatalog.Resolve(new("Kitolás", 800, MotionDirection.Random, null), rng).Direction);
Check(directions.SetEquals(new[] { MotionDirection.Left, MotionDirection.Right, MotionDirection.Up, MotionDirection.Down }),
    "random direction only resolves to concrete directions");
Check(TransitionCatalog.Resolve(new("Áttűnés", 800, MotionDirection.Right, null)).Direction == MotionDirection.Default,
    "non-directional effect ignores direction");
Check(TransitionCatalog.Vector(MotionDirection.Left) == (-1, 0) &&
    TransitionCatalog.Vector(MotionDirection.Right) == (1, 0) &&
    TransitionCatalog.Vector(MotionDirection.Up) == (0, -1) &&
    TransitionCatalog.Vector(MotionDirection.Down) == (0, 1) &&
    TransitionCatalog.Vector(MotionDirection.Right, true) == (0, 1), "movement direction and vertical axis mapping");
var current = new AppSettings { Transition = "Véletlenszerű", TransitionDurationMs = 1700,
    TransitionDirection = MotionDirection.Down, RandomTransitionEffects = new[] { "Glitch", "Kockaforgatás" },
    IntervalSeconds = 12, Muted = false, FolderPath = "test" };
var round = JsonSerializer.Deserialize<AppSettings>(JsonSerializer.Serialize(current))!;
var opt = round.GetTransitionOptions();
Check(opt.Name == current.Transition && opt.DurationMs == 1700 && opt.Direction == MotionDirection.Down &&
    opt.RandomEffects!.ToHashSet().SetEquals(current.RandomTransitionEffects!) && round.IntervalSeconds == 12 &&
    !round.Muted && round.FolderPath == "test", "new and existing settings survive JSON round-trip");
current.RandomTransitionEffects = Array.Empty<string>();
Check(JsonSerializer.Deserialize<AppSettings>(JsonSerializer.Serialize(current))!.GetTransitionOptions().RandomEffects!.Length == 0,
    "explicit empty pool survives JSON round-trip");
var source = new[] { "Glitch" };
current.RandomTransitionEffects = source;
var captured = current.GetTransitionOptions();
source[0] = "Áttűnés";
Check(captured.RandomEffects!.SequenceEqual(new[] { "Glitch" }), "transition captures an independent options array");
Check(TransitionCatalog.Effects.All(d => TransitionCatalog.Resolve(new(d.Name, 800, MotionDirection.Default, null)).Kind == d.Kind),
    "every registered concrete effect resolves correctly");
Console.WriteLine($"{passed} checks passed.");
