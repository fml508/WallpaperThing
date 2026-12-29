using System.Collections.Generic;
using WallpaperEngine.Services.WallpaperSources.Sources;

namespace WallpaperEngine.Services.WallpaperSources;

public static class WallpaperSourceRegistry
{
    public static IReadOnlyList<IWallpaperSource> Create(WallpaperHttpClient http) =>
        new IWallpaperSource[] { new MoeWallsSource(http), new MotionBgsSource(http), new DesktopHutSource(http) };
}
