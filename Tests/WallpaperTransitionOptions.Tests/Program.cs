using WallpaperEngine.Services.Performance;
using WallpaperEngine.Services.Caching;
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

var machine = new Machine(16384, 7000, 8, 1440, 1, false);
Check(machine.Suggest().Profile == PerformanceProfile.Quality, "single QHD display");
Check((machine with { Battery = true }).Suggest().Profile == PerformanceProfile.Eco, "battery overrides quality");
Check((machine with { FreeMiB = 800 }).Suggest().Profile == PerformanceProfile.Eco, "low available memory");
Check((machine with { TotalMiB = 0 }).Suggest().Profile == PerformanceProfile.Eco, "unknown RAM conservative");
Check((machine with { Threads = 2 }).Suggest().Profile == PerformanceProfile.Eco, "limited CPU");
Check((machine with { Displays = 2 }).Suggest().Profile == PerformanceProfile.Fast, "multiple displays");
Check((machine with { Height = 1080 }).Suggest().Profile == PerformanceProfile.Balanced, "standard screen");
var preset = new AppSettings { IntervalSeconds=13, FolderPath="folder", TransitionDurationMs=1300 };
machine.Apply(preset,PerformanceProfile.Automatic);
Check(preset.SnapshotMaxHeight == 1440 && preset.Profile==PerformanceProfile.Automatic, "automatic QHD cap");
(machine with { Height=2160 }).Apply(preset,PerformanceProfile.Automatic);
Check(preset.SnapshotMaxHeight == 2160 && preset.MediaCacheEnabled && preset.MediaCacheAuto, "automatic 4K");
(machine with { Battery=true }).Apply(preset,PerformanceProfile.Quality);
Check(preset.Profile==PerformanceProfile.Quality && preset.SnapshotMaxHeight==2160, "fixed profile wins");
machine.Apply(preset,PerformanceProfile.Eco);
Check(!preset.MediaCacheEnabled && preset.VideoSnapshotMode==SnapshotMode.Disabled, "eco avoids video captures");
Check(preset.IntervalSeconds==13 && preset.TransitionDurationMs==1300 && preset.FolderPath=="folder", "unrelated settings unchanged");
var legacyProfile=JsonSerializer.Deserialize<AppSettings>("{\"MediaCacheLimitMiB\":384,\"SnapshotMaxHeight\":480,\"VideoSnapshotMode\":1}")!;
machine.Apply(legacyProfile,legacyProfile.Profile);
Check(legacyProfile.Profile==PerformanceProfile.Custom && legacyProfile.MediaCacheLimitMiB==384 && legacyProfile.SnapshotMaxHeight==480 && legacyProfile.VideoSnapshotMode==SnapshotMode.Compatibility, "legacy settings preserved");
var draft=legacyProfile.CopyForEditing();
machine.Apply(draft,PerformanceProfile.Fast);
Check(legacyProfile.Profile==PerformanceProfile.Custom && legacyProfile.SnapshotMaxHeight==480, "draft isolated from saved preferences");
Check(JsonSerializer.Deserialize<AppSettings>(JsonSerializer.Serialize(draft))!.Profile==PerformanceProfile.Fast, "profile survives restart");
foreach(var name in new[]{"Shell_TrayWnd","Shell_SecondaryTrayWnd","NotifyIconOverflowWindow","TopLevelWindowForOverflowXamlIsland","TrayNotifyWnd","TrayClockWClass","ControlCenterWindow"})
    Check(ForegroundRules.Ignore(name,"",false), $"skip tray surface {name}");
Check(ForegroundRules.Ignore("#32768","Shell_TrayWnd",false),"tray menu");
Check(ForegroundRules.Ignore("Popup","TopLevelWindowForOverflowXamlIsland",false),"hidden icons popup");
Check(ForegroundRules.Ignore("Xaml_WindowedPopupClass","",true),"shell XAML popup");
Check(!ForegroundRules.Ignore("CabinetWClass","",true),"Explorer file window stays eligible");
Check(!ForegroundRules.Ignore("#32770","Notepad",false),"application dialog stays eligible");
Check(!ForegroundRules.Ignore("GameWindow","",false),"game stays eligible");
var defaults = new AppSettings();
Check(defaults is { Retention: CacheRetention.Automatic, OnForeground: PlaybackAction.Stop,
    OnMaximized: PlaybackAction.Stop, OnFullscreen: PlaybackAction.StopAndClear,
    OnDisplayOff: PlaybackAction.StopAndClear, OnAudio: PlaybackAction.Mute }, "fresh playback defaults");
var prior = AppSettings.Parse("""{"OnForeground":1,"OnMaximized":3,"OnFullscreen":3,"OnDisplayOff":3}""")!;
Check(prior is { OnForeground: PlaybackAction.Mute, OnMaximized: PlaybackAction.Stop,
    OnFullscreen: PlaybackAction.StopAndClear, OnDisplayOff: PlaybackAction.StopAndClear },
    "legacy mute preserved and full-screen/sleep stops keep immediate release");
var persisted = new AppSettings { OnForeground = PlaybackAction.StopAndClear,
    OnFullscreen = PlaybackAction.Stop, OnDisplayOff = PlaybackAction.Stop, Retention = CacheRetention.Keep };
var restored = AppSettings.Parse(JsonSerializer.Serialize(persisted))!;
Check(restored is { OnForeground: PlaybackAction.StopAndClear, OnFullscreen: PlaybackAction.Stop,
    OnDisplayOff: PlaybackAction.Stop, Retention: CacheRetention.Keep }, "custom stop choices survive reload");
var bad = AppSettings.Parse("""{"Retention":-5,"OnAudio":3,"OnDisplayOff":1,"OnForeground":73}""")!;
Check(bad is { Retention: CacheRetention.Automatic, OnAudio: PlaybackAction.Mute,
    OnDisplayOff: PlaybackAction.StopAndClear, OnForeground: PlaybackAction.Stop }, "invalid rules normalized");
new Machine(16384,7000,8,1440,1,false).Apply(restored, PerformanceProfile.Automatic);
Check(restored.Retention == CacheRetention.Keep && restored.OnForeground == PlaybackAction.StopAndClear,
    "automatic profile does not overwrite stop settings");
Check(PlaybackAction.StopAndClear > PlaybackAction.Stop && (int)PlaybackAction.Stop == 3,
    "new action has highest priority and stable old identifiers");
Console.WriteLine($"{passed} checks passed.");
