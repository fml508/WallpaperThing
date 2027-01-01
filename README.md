# WallpaperThing
*Wall & Paper*

**English** | [Magyar](README.hu.md)

## Wallpaper Program
This program sets pictures and videos as your desktop background and changes them at a given interval. It is built with cross-platform tools, but currently runs on **Windows only**.

**Current development version:** v3.0.0 (Windows executable version: 3.0.0.0)

### Unified controls

Choose **WallpaperThing** in the tray menu for Home. Existing tray shortcuts select pages in the same window. Closing the separate UI process leaves playback running.

Use **Ctrl + 1–6** for Home, Local library, Online wallpapers, Effects, Performance and Settings. A compact selector replaces the sidebar in narrow windows. **Ctrl + F** filters local media by filename. Applying a local file keeps the normal slideshow schedule and playback rules.

Preview transitions with two sample landscapes. Settings and Effects share one draft. Save applies both pages and Cancel discards both. Choose a system, light or dark theme and Hungarian or English labels in Settings. Some messages and the tray menu remain in Hungarian.

### Adaptive load control and application rules

The profile default enables monitoring for Automatic. Under sustained load, low free memory or battery power, preloading pauses and video transition frames are capped at 720p. The cache budget shrinks gradually under memory pressure and recovers in steps. Emergency memory protection stays active.

Pick a running app or EXE, choose an action, add it to the list and save. Rules match by executable name. A rule replaces the general foreground and window coverage actions for the focused window. Other windows, display sleep, manual pause and audio rules still apply. Halving the cache affects every display. The Windows Direct3D hint supplements fullscreen geometry checks.

### Video decoding

In Settings → Playback, leave **Automatic** selected for normal playback. **Hardware preferred** tries D3D11VA and then DXVA2. Try **Software** for black frames or visual glitches. This may increase CPU use. Saving applies the choice and may restart the current video. Transition frames are captured separately.

Detailed diagnostics show the requested mode and the last VLC hardware report across all displays. It may refer to a previous video. GPU counters are per process. A dash means unavailable. Shared GPU memory can overlap system RAM.

### Getting started

On a new installation, choose a wallpaper folder and save. **Automatic** picks a profile at startup from total and free RAM, logical processors, screen count and height, and Windows power status. This local estimate sends no data and runs no graphics benchmark. The folder scan checks names and sizes in the selected folder. Use **Új felmérés** to refresh the suggestion.

| Profile | Cache | Video transitions |
|---|---|---|
| Energiatakarékos | Off | Direct switch |
| Kiegyensúlyozott | Auto-sized | Up to 1080p |
| Teljesítmény | Auto-sized | Up to 720p |
| Maximális képminőség | Auto-sized | Up to 2160p, capped at 1440p when automatically selected for a QHD display |
| Egyéni | Manual or auto-sized | Your choice, including temporary PNG mode |

Upgrades keep your previous settings under **Egyéni**. Choose **Automatikus** to opt in. Fixed profiles stay selected after restarting. Changing a memory or frame setting selects **Egyéni**. Save to apply, or cancel to keep your previous preferences. Frame resolution affects the transition only. The profile does not change your folder, rotation interval, effects, sound or application rules.

Right-click the tray icon for settings. The foreground rule skips recognized notification-area panels and their menus. Full-screen, maximized, audio and display rules still apply. The performance window shows a summary first. Expand **Részletes diagnosztika** for all counters.

### Features (v3.0.0)

In memory mode the incoming frame is prepared before playback. The 4 MiB idle limit applies only to the temporary video scratch buffer. The media cache has a separate budget.

- Open Settings, Online wallpapers and Diagnostics in a single on-demand process using the same executable. Closing the last window lets that process exit after pending work finishes. Playback, the tray icon and the shared media cache stay in the main process.
- Exchange commands over a local, current-user named pipe. Keep source cooldowns across window sessions. Show player and interface memory separately.
- Add a two-process window lifecycle test.

Two WallpaperThing processes are expected while the controls are open. Both use RAM and may share memory pages. Closing all panels leaves the player running. Use Exit from the tray to quit both.

`dotnet run --project Tests/WallpaperPanels.Tests -c Release`

- If the library exceeds the cache budget, smaller files take priority and the rest play directly. The next wallpaper loads in the background. Prefetches have their own counter and the hit rate covers cache lookups only. Files over 8 MiB can start playing without waiting for a full cache fill.
- Automatic sizing adds 10% headroom and rounds up in 64 MiB steps within 128 MiB to 8 GiB, capped at a quarter of available memory. With less than 1 GiB free, the recommendation is zero. Save automatic settings again to recalculate the stored limit.
- Clearing the native RAM cache frees idle blocks immediately. Active blocks stay valid until their last reader closes. The limit covers cached media bytes. Diagnostics distinguish total and private working set, private commit and managed heap fragmentation. The last GC snapshot can differ from the current estimate.
- **Storage optimization:** optional shared bounded RAM cache for compressed media, automatic recommendation based on folder size and available RAM, experimental memory-only video frame extraction with direct-switch fallback, optional PNG compatibility mode, configurable snapshot resolution, and live logical process I/O/cache diagnostics.
**Wallpapers**
- **Images:** `.jpg`, `.jpeg`, `.png`, `.bmp`, `.webp` (case-insensitive)
- **Videos:** `.mp4`, `.mkv`, `.webm`, `.mov`, `.avi`, `.wmv`, `.m4v`, `.gif`, looped and muted by default
- **Transitions** between images and videos: none, 19 effects (including fade, slide, 3D rotate, zoom, wipe, flip, cube, circle reveal, pixelate, blur and glitch), or random. Configure duration (100–3000 ms), direction for directional effects, and the random-effect pool. Video effects use briefly still snapshots; unavailable snapshots fall back to a direct switch. Cube/flip are 2D projections.
- **Custom folder**, **interval** (1 second to 24 hours) and **shuffle mode**

**Monitors**
- Wallpaper on every connected screen, the same or a **different one per monitor**
- Follows monitor, resolution and scaling changes
- With several monitors, only one window plays audio to avoid echo

**Playback behavior (introduced in v2.2.0)**

Configure how the wallpaper behaves in each of the following situations:

| Situation | Default action |
| --- | --- |
| Another application is in the foreground | Stop |
| Another application is maximized | Stop |
| Another application is fullscreen | Stop and clear immediately |
| Another application is playing audio | Mute |
| The display is asleep | Stop and clear immediately |

- Priority from highest to lowest is **Stop and clear immediately**, **Stop**, **Pause**, **Mute**, **Keep playing**. Audio detection offers only Keep playing and Mute. Display sleep excludes Mute.
- Find **Cache on stop** under games, applications and sleep. Automatic keeps loaded files for five minutes. Resuming cancels the countdown. You can also clear immediately, wait 1, 5, 15 or 30 minutes or keep files without a timer.
- An explicit immediate release overrides the timer once all displays stop. Preloading then stops too. Clearing the cache leaves files on disk intact.
- Every 10 seconds, if less than 1 GiB is free, the app tries to reclaim a quarter of the active cache, starting with the oldest idle entries. Below 512 MiB it clears the cache, deferring leased buffers until the final reader closes. New admissions then require 1280 MiB free. Memory pressure overrides every retention choice.
- Existing fullscreen and display sleep stops keep immediate release. Existing foreground and maximized stops use automatic retention. Other valid choices are preserved. Changing a performance profile leaves these rules alone.
- Still images are center-cropped to the display. The view handles upscaling small images. A single decoded surface is limited to 96 million pixels. An image is skipped if its decoder cannot scale below this limit.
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
See [CHANGELOG.md](CHANGELOG.md) for the complete release history in English and Hungarian.

## Testing & Verification

The five v2.7.0 test projects cover online sources using fixtures (53 checks), PNG capture (9), transitions, profiles and playback rules (50), caching (63), effects and still image decoding (159). Run these 334 checks from the repository root.

```powershell
dotnet run --project WallpaperEngine\Tests\WallpaperSources.Tests.csproj
dotnet run --project Tests\WallpaperTransitions.Tests\WallpaperTransitions.Tests.csproj
dotnet run --project Tests\WallpaperTransitionOptions.Tests\WallpaperTransitionOptions.Tests.csproj
dotnet run --project Tests\WallpaperStorage.Tests\WallpaperStorage.Tests.csproj
dotnet run --project Tests\WallpaperEffects.Tests -c Release
```

Run `dotnet run --project Tests/WallpaperStillStress.Tests -c Release -- 1440` for accelerated slideshow testing with five temporary images, stop/resume checks and cleanup. The default runs a fade every tenth switch. Append `--fade` after the count for a fade on every switch.

Use a local H.264 video at least two seconds long for the separate memory test. It exercises the temporary LibVLC player and frame cleanup. Check private memory and managed heap trends separately in the full Windows application once the cache has warmed up.

The optional cache test fills and clears 521 MiB of synthetic data three times. Allow 1 GiB of free RAM and 600 MiB of temporary disk space. In the frame test, the optional `--4k` switch requests 3840 × 2160 output every fifth capture.

```powershell
dotnet run --project Tests\WallpaperRetention.Tests -c Release
dotnet run --project Tests\WallpaperFrameStress.Tests -c Release -- "C:\Videos\test.mp4" 150 --4k
```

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
