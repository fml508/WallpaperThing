using System;
using System.Runtime.InteropServices;
using System.Text;
using Avalonia;

namespace WallpaperEngine.Services
{
    public static class ForegroundMonitor
    {
        delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        [StructLayout(LayoutKind.Sequential)]
        struct Rect { public int Left, Top, Right, Bottom; }

        [DllImport("user32.dll")] static extern bool EnumWindows(EnumWindowsProc proc, IntPtr lParam);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hWnd);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr hWnd);
        [DllImport("user32.dll")] static extern bool IsZoomed(IntPtr hWnd);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hWnd, out Rect rect);
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr hWnd, int index);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr hWnd, StringBuilder name, int max);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr hWnd, int attribute, out int value, int size);

        // Masik program van-e eloterben (nem az asztal, talca vagy a sajat ablakunk)
        public static bool IsProgramInForeground() => IsProgram(GetForegroundWindow());

        // A single enumeration serves every monitor. Buffers belong to the UI thread.
        public static void ScanAll(PixelRect[] screens, (bool Maximized, bool Fullscreen)[] states)
        {
            Array.Clear(states);
            if (screens.Length == 0) return;
            EnumWindows((hWnd, _) =>
            {
                if (!IsProgram(hWnd) || !GetWindowRect(hWnd, out Rect r)) return true;
                if ((GetWindowLong(hWnd, -20) & 0x080000A0) != 0) return true;
                bool maximized = IsZoomed(hWnd) &&
                    (GetWindowLong(hWnd, -16) & 0x00C00000) == 0x00C00000;
                bool more = false;
                for (int i = 0; i < screens.Length; i++)
                {
                    var screen = screens[i];
                    if (maximized)
                    {
                        int x = screen.X + screen.Width / 2, y = screen.Y + screen.Height / 2;
                        states[i].Maximized |= r.Left <= x && r.Right > x && r.Top <= y && r.Bottom > y;
                    }
                    else
                    {
                        states[i].Fullscreen |= r.Left <= screen.X && r.Top <= screen.Y &&
                            r.Right >= screen.Right && r.Bottom >= screen.Bottom;
                    }
                    more |= !(states[i].Maximized && states[i].Fullscreen);
                }
                return more;
            }, IntPtr.Zero);
        }

        [ThreadStatic] private static StringBuilder? _className;
        private static bool IsProgram(IntPtr hWnd)
        {
            if (hWnd == IntPtr.Zero || !IsWindowVisible(hWnd) || IsIconic(hWnd)) return false;

            GetWindowThreadProcessId(hWnd, out uint pid);
            if (pid == Environment.ProcessId) return false;

            // DWMWA_CLOAKED: lathatatlan UWP vagy masik virtualis asztalon levo ablak
            if (DwmGetWindowAttribute(hWnd, 14, out int cloaked, sizeof(int)) == 0 && cloaked != 0) return false;

            var name = (_className ??= new StringBuilder(256)).Clear();
            GetClassName(hWnd, name, name.Capacity);
            return name.ToString() is not ("Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd"
                or "Windows.UI.Core.CoreWindow" or "XamlExplorerHostIslandWindow");
        }
    }
}
