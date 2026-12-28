# WallpaperThing
*Wall & Paper*

## Wallpaper Program
This program allows you to set custom background pictures and videos that automatically change at a given interval. It is designed to be multi-platform (Windows & Linux) and currently runs on **Windows**.

### What Works (v2.0.0.0)
- **Single-file portable `.exe`:** Self-contained .NET 8 build with bundled LibVLC—no separate `libvlc` folder or installer required.
- **Automatic LibVLC extraction:** Extracts embedded video playback dependencies to `%LocalAppData%\WallpaperThing\libvlc` on first launch for fast subsequent startups.
- **Video wallpapers** (`.mp4`, `.mkv`, `.webm`, `.mov`, `.avi`, `.wmv`, `.m4v`, `.gif`), muted and looped
- **Transition effects** between images
- **Different wallpaper per monitor** (optional)
- **Custom image folder** selection via a built-in folder browser
- **Configurable transition interval** (1 second to 24 hours)
- **Shuffle mode** to randomize wallpaper order
- **Multi-monitor support** displaying the wallpaper across all connected screens
- **Pause toggle** directly from the system tray menu
- **Start with Windows** option (Registry-based autostart toggle in Settings)
- **Persistent settings** automatically saved to `%APPDATA%\WallpaperThing\settings.json`
- **Supported formats:** `.jpg`, `.jpeg`, `.png`, `.bmp`, and `.webp` (case-insensitive)
- **Single-instance protection** to prevent multiple copies from running at once
- **Windows 11 24H2 support** (`10.0.26100`) and accurate full-screen coverage with Windows display scaling
- **Automatic cleanup:** restores your original Windows wallpaper when you exit
- **Smooth & lightweight:** decodes images on a background thread and disposes old bitmaps to prevent memory leaks

### Future Features (hopefully)
- URL-based backgrounds
- A "workshop" where users can upload/download their own pictures and videos
- Linux support

## Tech Stack
- **Framework:** Avalonia UI (C# / .NET 8)
- **Video playback:** LibVLCSharp (bundled `libvlc.zip` embedded resource)
- **Image processing:** Avalonia's built-in bitmap decoding
- **Windows integration:** Win32 API (`user32.dll` — `Progman` / `SHELLDLL_DefView` / `WorkerW`) & Windows Registry

## How It Works
This program uses a "layering" technique to turn your desktop background into a dynamic canvas without interfering with your files or shortcuts:
- **Invisible Layer:** The program creates a special, borderless window for each connected monitor that acts as a hidden layer.
- **Desktop Integration:** It uses Windows system commands (`Services/DesktopHost.cs`) to locate the `Progman` / `SHELLDLL_DefView` / `WorkerW` hierarchy positioned right behind your desktop icons (including the updated Windows 11 24H2 layout).
- **Parenting:** It attaches itself to this layer as a child window (`SWP_FRAMECHANGED` + `ShowWindow`), making the program a part of the desktop background itself.
- **Z-Order Management:** Finally, it forces `SHELLDLL_DefView` to the top layer, ensuring your desktop icons stay visible and interactive while your wallpapers change smoothly behind them.

## Build Single-File Executable
1. Archive the `libvlc\win-x64` directory from your build output into `WallpaperEngine\libvlc.zip`:
   ```powershell
   powershell -Command "Compress-Archive -Path 'WallpaperEngine\bin\Debug\net8.0\libvlc\win-x64\*' -DestinationPath 'WallpaperEngine\libvlc.zip' -Force"
   ```
2. Publish as a single self-contained `.exe`:
   ```cmd
   dotnet publish WallpaperEngine\WallpaperEngine.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o .\publish_exe
   ```
The standalone executable will be generated in `.\publish_exe`.

## System Tray & Settings
The application runs quietly in the background to keep your desktop clean.
- **System Tray:** You can find the app icon in the system tray (next to your clock). If it’s not immediately visible, check the "hidden icons" menu (the small arrow pointing up).
- **Controls:** Right-click the tray icon to:
  - **Next Wallpaper:** Immediately skip to the next image.
  - **Pause:** Pause or resume automatic wallpaper switching.
  - **Settings:** Configure your wallpaper folder, transition interval, shuffle mode, and start with Windows option.
  - **Exit:** Close the application and restore your original wallpaper.

## Disclaimer
*Note: This project is an independent, open-source utility and is not affiliated with, authorized, maintained, or endorsed by the official Wallpaper Engine application or its developers.*