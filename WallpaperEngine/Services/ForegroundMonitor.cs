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

        // Lefedi-e valamelyik program ablaka a teljes monitort
        public static bool IsFullscreenOn(PixelRect screen)
        {
            bool found = false;
            EnumWindows((hWnd, _) =>
            {
                if (!IsProgram(hWnd) || !GetWindowRect(hWnd, out Rect r)) return true;

                // WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE: atlatszo retegek (overlay)
                if ((GetWindowLong(hWnd, -20) & 0x080000A0) != 0) return true;

                // A maximalizalt, cimsoros ablak nem szamit (rejtett talcanal is lefedne a monitort)
                if (IsZoomed(hWnd) && (GetWindowLong(hWnd, -16) & 0x00C00000) == 0x00C00000) return true;

                found = r.Left <= screen.X && r.Top <= screen.Y
                        && r.Right >= screen.Right && r.Bottom >= screen.Bottom;
                return !found;
            }, IntPtr.Zero);
            return found;
        }

        private static bool IsProgram(IntPtr hWnd)
        {
            if (hWnd == IntPtr.Zero || !IsWindowVisible(hWnd) || IsIconic(hWnd)) return false;

            GetWindowThreadProcessId(hWnd, out uint pid);
            if (pid == Environment.ProcessId) return false;

            // DWMWA_CLOAKED: lathatatlan UWP vagy masik virtualis asztalon levo ablak
            if (DwmGetWindowAttribute(hWnd, 14, out int cloaked, sizeof(int)) == 0 && cloaked != 0) return false;

            var name = new StringBuilder(256);
            GetClassName(hWnd, name, name.Capacity);
            return name.ToString() is not ("Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd"
                or "Windows.UI.Core.CoreWindow" or "XamlExplorerHostIslandWindow");
        }
    }
}
