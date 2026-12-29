# WallpaperThing
*Wall & Paper*

## Wallpaper Program
This program sets pictures and videos as your desktop background and changes them at a given interval. It is built with cross-platform tools, but currently runs on **Windows only**.

**Current release:** v2.4.0 (Windows executable version: 2.4.0.0)

### Features (v2.4.0)
**Wallpapers**
- **Images:** `.jpg`, `.jpeg`, `.png`, `.bmp`, `.webp` (case-insensitive)
- **Videos:** `.mp4`, `.mkv`, `.webm`, `.mov`, `.avi`, `.wmv`, `.m4v`, `.gif`, looped and muted by default
- **Transitions** between images: none, fade, slide, vertical slide, 3D rotate or random
- **Custom folder**, **interval** (1 second to 24 hours) and **shuffle mode**

**Monitors**
- Wallpaper on every connected screen, the same or a **different one per monitor**
- Follows monitor, resolution and scaling changes
- With several monitors, only one window plays audio to avoid echo

**Playback behavior (introduced in v2.2.0)**

Configure how the wallpaper behaves in each of the following situations:

| Situation | Default action |
| --- | --- |
| Another application is in the foreground | Mute |
| Another application is maximized | Stop |
| Another application is fullscreen | Stop |
| Another application is playing audio | Mute |
| The display is asleep | Stop |

- Available actions: **Keep playing**, **Mute**, **Pause** and **Stop**. Audio detection offers Keep playing/Mute, and display sleep offers Keep playing/Pause/Stop.
- When several conditions apply at once, the strictest action takes priority: **Stop > Pause > Mute > Keep playing**.
- **Stop** releases the video decoder or image resources and hides the wallpaper window, revealing the original Windows desktop background. When playback resumes, the video continues from its previous position.
- The current wallpaper is preserved when settings are applied without changing the media folder; the playback order is also preserved unless shuffle mode changes.
- Maximized/fullscreen rules can apply to the affected monitor or to all monitors.
- Audio is restored after a short delay (approximately three seconds) when other applications stop playing sound.

**Upgrade note:** The old foreground/fullscreen checkboxes were replaced by action selectors in v2.2.0. Review and reconfigure these rules after upgrading from an earlier version.

**System**
- **Single-file portable `.exe`:** self-contained .NET 8 build with bundled LibVLC, no installer
- LibVLC is extracted on first launch to `%LocalAppData%\WallpaperThing\libvlc-<version>`; older versions are removed
- **Pause** from the tray menu and **Start with Windows** option
- Recovers when Windows Explorer restarts
- Settings are saved to `%APPDATA%\WallpaperThing\settings.json`, errors are logged to `log.txt` in the same folder
- Only one instance can run at a time
- Restores your original Windows wallpaper on exit
- **Windows 11 24H2 support** (`10.0.26100`) and correct coverage with display scaling

**Online wallpapers (introduced in v2.3.0, expanded in v2.4.0)**
- Search and browse live wallpapers from [MoeWalls](https://moewalls.com/), [MotionBGS](https://motionbgs.com/) and [DesktopHut](https://www.desktophut.com/) in a native Avalonia window
- Search all enabled sources in parallel or filter by individual source; browse the latest wallpapers with an empty search
- Enable or disable each source independently, with persistent preferences and links to the source's applicable terms or policies; DesktopHut is disabled by default
- Thumbnail previews, source labels, pagination and original source links
- Lazy thumbnail loading prioritizes visible results and nearby rows, with bounded parallelism and cancellation
- Short-lived search caching and a bounded local thumbnail cache reduce repeat requests and improve browsing responsiveness
- Per-source request throttling, shared protection for source and CDN requests, and respectful handling of HTTP 403 and 429 responses
- Select an available download quality (such as HD or 4K), with progress and cancellation
- Download directly to the configured local media folder, refresh the slideshow library and optionally set the downloaded video as wallpaper immediately
- Independent source adapters, isolated search failures and duplicate-result filtering
- Basic download validation, temporary-file cleanup on cancellation and local `.source.json` metadata alongside downloaded videos
- No central server, rehosting, API key, Steam account or Wallpaper Engine installation required

### Future Features (hopefully)
- Transitions involving video wallpapers (image-to-video, video-to-image and video-to-video)
- URL-based backgrounds
- Additional online wallpaper sources and improved browsing filters
- A community workshop for user uploads (not currently implemented)
- Linux support

## Tech Stack
- **Framework:** Avalonia UI (C# / .NET 8), using software rendering for stability across Explorer restarts
- **Video playback:** LibVLCSharp (bundled `libvlc.zip` embedded resource)
- **Image processing:** Avalonia's built-in bitmap decoding, on a background thread
- **Online sources:** .NET `HttpClient` and AngleSharp 1.11.4 for HTML parsing
- **Windows integration:** Win32 API (`user32.dll`, `dwmapi.dll`) and the Windows Registry

## How It Works
This program uses a "layering" technique to turn your desktop background into a dynamic canvas without interfering with your files or shortcuts:
- **Invisible Layer:** The program creates a special, borderless window for each connected monitor that acts as a hidden layer.
- **Desktop Integration:** It uses Windows system commands (`Services/DesktopHost.cs`) to locate the `Progman` / `SHELLDLL_DefView` / `WorkerW` hierarchy positioned right behind your desktop icons (including the updated Windows 11 24H2 layout).
- **Parenting:** It attaches itself to this layer as a child window (`SetParent` + `SetWindowPos`), making the program a part of the desktop background itself.
- **Z-Order Management:** The window is placed below `SHELLDLL_DefView`, so your desktop icons stay visible and interactive.
- **Playback Rules:** Twice a second `MainWindowViewModel` checks the foreground, maximized and fullscreen window states and applies the configured priority rules. `Services/ForegroundMonitor.cs`, `AudioMonitor.cs` and `DisplayState.cs` provide window, other-application audio and display sleep detection.

## Online Wallpaper Browser
1. Right-click the tray icon and select **Online hátterek** (online wallpapers).
2. Enter a search term, such as `forest`, or leave it empty to browse.
3. Expand **Források és felhasználási feltételek** (sources and terms) to manage sources or open their policies. Choose all active sources or an individual website and start the search.
4. Select a result, load its download options and choose an available quality.
5. Download to your configured media folder or open the original source page. After downloading, you can set the video as your wallpaper.

### Supported sources

| Source | Enabled by default | Source policies |
| --- | --- | --- |
| [MoeWalls](https://moewalls.com/) | Yes | [Terms of Service](https://moewalls.com/terms-of-service/) |
| [MotionBGS](https://motionbgs.com/) | Yes | [Privacy Policy](https://motionbgs.com/page/privacy), [DMCA](https://motionbgs.com/page/dmca) |
| [DesktopHut](https://www.desktophut.com/) | No | [Terms of Service](https://www.desktophut.com/page/terms-of-service) |

DesktopHut supports original MP4/WebM video downloads exposed by the website, not WEB/Scene wallpapers, ZIP archives or preview videos. It is an opt-in source; check the operator's terms and obtain permission where required before automated use.

### Request protection and caching (v2.4.0)
- Source preferences are saved to `%APPDATA%\WallpaperThing\online-sources.json`. Disabled sources cannot issue requests or serve stale cached search results.
- Requests to a source and its CDN share the same request policy. Normal requests (search, details and downloads) use at least 1 second of spacing; consecutive thumbnail-only requests use a 300 ms minimum. Mixed requests retain the stricter spacing.
- HTTP 403 blocks further network requests to the affected provider for the current application session; other providers remain available.
- HTTP 429 honors the server's `Retry-After` delay (seconds or HTTP date), or waits at least 60 seconds when no usable delay is provided. No automatic retry is performed; subsequent explicitly initiated requests use adaptive slower spacing. Do not restart the application to evade a source-imposed restriction.
- Search results are cached in memory for 10 minutes (up to 128 pages and 10,000 results).
- Thumbnail data is cached in memory and on disk at `%LOCALAPPDATA%\WallpaperThing\Cache\Thumbnails`. The disk cache has a 24-hour lifetime and is capped at 512 entries or 64 MiB.
- Preview requests prioritize visible and nearby cards, with up to three concurrent preview loads in total and at most one per provider. The browser cancels obsolete thumbnail requests and gives user-initiated catalog and download operations priority.
- Preview failures are handled separately from search results. Invalid image data is not retained in the cache; a failed decode invalidates the corresponding cache entries. Previews may remain unavailable if a source blocks requests or an image is missing.
- Searches and media downloads are initiated by the user; no bulk media downloads or automatic background catalog crawling.

### Online Source Architecture
The shared `IWallpaperSource` interface allows new websites to be added without rewriting the browser or downloader. `WallpaperSourceManager` coordinates parallel searches and `WallpaperHttpClient` handles direct HTTPS requests. Each adapter parses its own website and resolves its download options. The provider registry, shared request policy, source preferences and bounded caches centralize network protections for existing and future adapters. `WallpaperDownloader` streams files to temporary `.part` files, performs basic format and size checks, and saves completed downloads without overwriting existing files. Source metadata (title, provider, original page URL, quality and download time) is stored locally in a `.source.json` sidecar file. The application creates this file itself; deleting it does not prevent the video from being played.

The integrations use public website HTML rather than official documented APIs, so website changes may require adapter updates. See [ONLINE-WALLPAPERS.md](WallpaperEngine/ONLINE-WALLPAPERS.md) for implementation and test instructions.

## Build Single-File Executable
1. `WallpaperEngine\libvlc.zip` is not stored in the repository. Create it once from the NuGet package (PowerShell, in the repository root):
   ```powershell
   # Restore the packages before creating the embedded LibVLC archive
   dotnet restore WallpaperEngine\WallpaperEngine.csproj
   Compress-Archive -Path "$env:USERPROFILE\.nuget\packages\videolan.libvlc.windows\3.0.23.1\build\x64\*" -DestinationPath WallpaperEngine\libvlc.zip -Force
   ```
2. Publish as a single self-contained `.exe`:
   ```cmd
   dotnet publish WallpaperEngine\WallpaperEngine.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=none -o publish
   ```
The standalone executable will be generated in `.\publish`. For development builds, the project can also use the VideoLAN.LibVLC.Windows NuGet package when `libvlc.zip` is absent. Keep the embedded archive for the portable single-file build.

## System Tray & Settings
The application runs quietly in the background to keep your desktop clean.
- **System Tray:** You can find the app icon in the system tray (next to your clock). If it’s not immediately visible, check the "hidden icons" menu (the small arrow pointing up).
- **Controls:** Right-click the tray icon to:
  - **Következő kép** (next wallpaper): skip to the next file immediately.
  - **Szüneteltetés** (pause): pause or resume switching and video playback.
  - **Beállítások** (settings): folder, interval, shuffle, transition, per-monitor mode, audio, playback rules for all five situations and start with Windows.
  - **Online hátterek** (online wallpapers): search, browse and download from supported websites.
  - **Kilépés** (exit): close the application and restore your original wallpaper.

The user interface is in Hungarian.

## Changelog
### 2.4.0
- Added DesktopHut as a third online wallpaper source, with original video downloads and source-specific filtering; disabled by default
- Added persistent per-source enable/disable settings and direct links to provider terms and policies
- Added shared per-provider request throttling, including CDN requests and redirects
- Added session-wide provider blocking on HTTP 403 and Retry-After handling for HTTP 429, without automatic retries
- Added a bounded 10-minute search cache and thumbnail memory cache
- Optimized preview loading with visible-area prioritization, bounded concurrency and cancellation instead of waiting for the entire result list
- Improved thumbnail request scheduling while retaining stricter mixed-request spacing and adaptive slowdown after HTTP 429
- Removed the shared thumbnail batch timeout that could leave later results without previews; individual requests still time out
- Added a persistent 24-hour thumbnail cache with size and entry limits, expiry and invalid-image cleanup
- Expanded offline regression coverage for DesktopHut parsing, source preferences, request protections, caching and preview optimization
- All 49 offline source/downloader regression checks passed on Windows

### 2.3.0
- Added a native online wallpaper browser with MoeWalls and MotionBGS integration
- Added a reusable multi-source architecture for future website adapters
- Parallel search, source filtering, thumbnails, pagination and duplicate-result filtering
- Direct local downloads with quality selection, progress, cancellation and basic file validation
- Automatic media library refresh and optional immediate wallpaper selection after downloading
- Added local source metadata in sidecar JSON files alongside downloaded videos
- Added AngleSharp for HTML parsing and offline source/downloader test fixtures
- Added a NuGet-based LibVLC fallback for development when the embedded archive is missing

### 2.2.0
- Redesigned playback rules for foreground, maximized and fullscreen applications, other-application audio and display sleep
- Added configurable playback actions: Keep playing, Mute, Pause and Stop, with the strictest applicable rule taking precedence
- Added maximized-window detection, audio monitoring and display power-state monitoring
- Added memory/resource release when stopping wallpaper playback; the original Windows background is shown while stopped
- Resume videos from their previous playback position after stopping
- Preserve the current wallpaper when applying settings without changing the media folder, and keep the slideshow order unless shuffle mode changes
- Replaced the previous foreground/fullscreen checkboxes with configurable action selectors; existing users should review the new settings

### 2.1.1
- Fixed a crash when Windows Explorer restarts; the wallpaper now comes back
- Fixed: an interrupted LibVLC extraction or an update could leave broken or old libraries in use
- Errors are now written to `log.txt`

### 2.1.0
- Optional video audio
- Rules for foreground and fullscreen programs
- Fixed image shifting during transitions

### 2.0.0
- Video wallpapers, transitions and different wallpaper per monitor
- Follows monitor changes
- Single-file portable executable with bundled LibVLC
- Windows 11 24H2 fix

### 1.1.0
- Multi-monitor support, pause from the tray and start with Windows

### 1.0.0
- Image slideshow as desktop background: custom folder, interval, shuffle, saved settings

## Testing & Verification
The v2.4.0 offline test suite passed **49 of 49 checks** in the developer's Windows environment:

| Test group | Result |
| --- | ---: |
| Online source adapters and download validation (v2.3.0) | 14/14 passed |
| DesktopHut and request protections (v2.4.0) | 23/23 passed |
| Thumbnail cache and preview request optimization (v2.4.0) | 12/12 passed |
| **Total** | **49/49 passed** |

Run the offline regression tests from the repository root:

```powershell
dotnet run --project WallpaperEngine\Tests\WallpaperSources.Tests.csproj
```

These tests do not need live wallpaper websites. They cover HTML fixtures, source isolation, safe download handling, request limits, HTTP response handling, source toggles, caching, invalid previews and cancellation. The test project and its source files belong in the repository; generated `bin/` and `obj/` directories do not.

Wallpaper playback, resource release when an application is maximized and local media playback from a network share have also been manually tested in a Windows 10 virtual machine. The online browser and DesktopHut download/playback were manually tested on Windows. These observations are not a guarantee of compatibility with every Windows version, graphics driver, media file or future website change.

### Manual release checks
1. Maximize and restore an application: check resource release and video resume position.
2. Set the foreground action to Stop and switch repeatedly between the desktop and an application: check for excessive flickering.
3. Start and stop audio in another application: check muting and restoration after the short delay.
4. Let the display sleep and wake it again: check that wallpapers recover.
5. Save settings during video playback without changing the media folder: confirm the same wallpaper continues.
6. Search enabled online sources, test pagination and quality selection, download a permitted sample from each source, and verify that it enters the local slideshow.
7. Scroll through a large result list, repeat a search, cancel an operation and reopen the browser: check thumbnail responsiveness and cache reuse.
8. Verify that disabled sources remain disabled after restarting the application and that the portable release runs on the target Windows installation.

Check `%APPDATA%\WallpaperThing\log.txt` if playback or integration errors occur. The offline checks do not replace manual UI and live-source testing; adapters rely on external website markup and may need updates when the websites change.

## License
MIT License.

## Disclaimer
*Note: This project is an independent, open-source utility and is not affiliated with, authorized, maintained, or endorsed by the official Wallpaper Engine application or its developers.*

Online wallpapers are downloaded directly from their original sources to the user’s computer. WallpaperThing does not host or redistribute these files. Third-party content remains subject to its respective rights and source terms. Request throttling, caching and opt-in controls reduce unnecessary traffic but do not grant permission to access or redistribute third-party content. Respect source restrictions and obtain permission where required.
