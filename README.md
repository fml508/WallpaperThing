# WallpaperThing
*Wall & Paper*

## Wallpaper Program
This program allows you to set custom background pictures (and eventually videos) that automatically change at a given interval. It is designed to be multi-platform (Windows & Linux) and currently runs on **Windows**.

### What Works (v1.1)
- **Custom image folder** selection via a built-in folder browser
- **Configurable transition interval** (1 second to 24 hours)
- **Shuffle mode** to randomize wallpaper order
- **Multi-monitor support** displaying the wallpaper across all connected screens
- **Pause toggle** directly from the system tray menu
- **Start with Windows** option (Registry-based autostart toggle in Settings)
- **Persistent settings** automatically saved to `%APPDATA%\WallpaperThing\settings.json`
- **Supported formats:** `.jpg`, `.jpeg`, `.png`, `.bmp`, and `.webp` (case-insensitive)
- **Single-instance protection** to prevent multiple copies from running at once
- **Windows 11 24H2 support** and accurate full-screen coverage with Windows display scaling
- **Automatic cleanup:** restores your original Windows wallpaper when you exit
- **Smooth & lightweight:** decodes images on a background thread and disposes old bitmaps to prevent memory leaks

### Future Features (hopefully)
- Video background integration
- Transition effects when changing backgrounds
- URL-based backgrounds
- A "workshop" where users can upload/download their own pictures and videos
- Linux support

## Tech Stack
- **Framework:** Avalonia UI (C#/.NET)
- **Image processing:** Avalonia's built-in bitmap decoding
- **Windows integration:** Win32 API (`user32.dll` — `Progman` / `WorkerW`) & Windows Registry

## How It Works
This program uses a "layering" technique to turn your desktop background into a dynamic canvas without interfering with your files or shortcuts:
- **Invisible Layer:** The program creates a special, borderless window for each connected monitor that acts as a hidden layer.
- **Desktop Integration:** It uses Windows system commands (`Services/DesktopHost.cs`) to locate the `WorkerW` / `Progman` layer positioned right behind your desktop icons (including the updated Windows 11 24H2 layout).
- **Parenting:** It attaches itself to this layer, making the program a part of the desktop background itself.
- **Z-Order Management:** Finally, it forces itself to the back, ensuring your desktop icons stay visible and interactive while your wallpapers change smoothly behind them.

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