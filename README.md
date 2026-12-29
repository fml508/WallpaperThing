# WallpaperThing
*Wall & Paper*

## Wallpaper Program
This program sets pictures and videos as your desktop background and changes them at a given interval. It is built with cross-platform tools, but currently runs on **Windows only**.

### What Works (v2.1.1)
**Wallpapers**
- **Images:** `.jpg`, `.jpeg`, `.png`, `.bmp`, `.webp` (case-insensitive)
- **Videos:** `.mp4`, `.mkv`, `.webm`, `.mov`, `.avi`, `.wmv`, `.m4v`, `.gif`, looped and muted by default
- **Transitions** between images: none, fade, slide, vertical slide, 3D rotate or random
- **Custom folder**, **interval** (1 second to 24 hours) and **shuffle mode**

**Monitors**
- Wallpaper on every connected screen, the same or a **different one per monitor**
- Follows monitor, resolution and scaling changes
- With several monitors, only one window plays audio to avoid echo

**Behavior while other programs run**
- A program in the foreground: mute the video (on by default), keep or stop changing wallpapers (keeps changing by default)
- A fullscreen or borderless program: stop the video and the wallpaper changes (both on by default), on the affected monitor only or on all monitors

**System**
- **Single-file portable `.exe`:** self-contained .NET 8 build with bundled LibVLC, no installer
- LibVLC is extracted on first launch to `%LocalAppData%\WallpaperThing\libvlc-<version>`; older versions are removed
- **Pause** from the tray menu and **Start with Windows** option
- Recovers when Windows Explorer restarts
- Settings are saved to `%APPDATA%\WallpaperThing\settings.json`, errors are logged to `log.txt` in the same folder
- Only one instance can run at a time
- Restores your original Windows wallpaper on exit
- **Windows 11 24H2 support** (`10.0.26100`) and correct coverage with display scaling

### Future Features (hopefully)
- URL-based backgrounds
- A "workshop" where users can upload/download their own pictures and videos
- Linux support

## Tech Stack
- **Framework:** Avalonia UI (C# / .NET 8), using software rendering for stability across Explorer restarts
- **Video playback:** LibVLCSharp (bundled `libvlc.zip` embedded resource)
- **Image processing:** Avalonia's built-in bitmap decoding, on a background thread
- **Windows integration:** Win32 API (`user32.dll`, `dwmapi.dll`) and the Windows Registry

## How It Works
This program uses a "layering" technique to turn your desktop background into a dynamic canvas without interfering with your files or shortcuts:
- **Invisible Layer:** The program creates a special, borderless window for each connected monitor that acts as a hidden layer.
- **Desktop Integration:** It uses Windows system commands (`Services/DesktopHost.cs`) to locate the `Progman` / `SHELLDLL_DefView` / `WorkerW` hierarchy positioned right behind your desktop icons (including the updated Windows 11 24H2 layout).
- **Parenting:** It attaches itself to this layer as a child window (`SetParent` + `SetWindowPos`), making the program a part of the desktop background itself.
- **Z-Order Management:** The window is placed below `SHELLDLL_DefView`, so your desktop icons stay visible and interactive.
- **Foreground Detection:** Twice a second `Services/ForegroundMonitor.cs` checks for foreground and fullscreen windows and applies your settings.

## Build Single-File Executable
1. `WallpaperEngine\libvlc.zip` is not stored in the repository. Create it once from the NuGet package (PowerShell, in the repository root):
   ```powershell
   # Downloads the packages; the build itself may still fail here because the zip is missing
   dotnet restore WallpaperEngine\WallpaperEngine.csproj
   Compress-Archive -Path "$env:USERPROFILE\.nuget\packages\videolan.libvlc.windows\3.0.23.1\build\x64\*" -DestinationPath WallpaperEngine\libvlc.zip -Force
   ```
2. Publish as a single self-contained `.exe`:
   ```cmd
   dotnet publish WallpaperEngine\WallpaperEngine.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=none -o publish
   ```
The standalone executable will be generated in `.\publish`.

## System Tray & Settings
The application runs quietly in the background to keep your desktop clean.
- **System Tray:** You can find the app icon in the system tray (next to your clock). If it’s not immediately visible, check the "hidden icons" menu (the small arrow pointing up).
- **Controls:** Right-click the tray icon to:
  - **Következő kép** (next wallpaper): skip to the next file immediately.
  - **Szüneteltetés** (pause): pause or resume switching and video playback.
  - **Beállítások** (settings): folder, interval, shuffle, transition, per-monitor mode, audio, behavior rules and start with Windows.
  - **Kilépés** (exit): close the application and restore your original wallpaper.

The user interface is in Hungarian.

## Changelog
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

## License
MIT License.

## Disclaimer
*Note: This project is an independent, open-source utility and is not affiliated with, authorized, maintained, or endorsed by the official Wallpaper Engine application or its developers.*