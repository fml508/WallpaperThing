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

        [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr hWnd, uint flags);
        [DllImport("user32.dll")] static extern IntPtr GetShellWindow();

        // Masik program van-e eloterben (nem az asztal, talca vagy a sajat ablakunk)
        public static bool IsProgramInForeground() => IsProgram(GetForegroundWindow());

        [DllImport("shell32.dll")]
        private static extern int SHQueryUserNotificationState(out int state);
        // QUNS_RUNNING_D3D_FULL_SCREEN is a system-wide hint. Associate it only
        // with a foreground window covering a display, never with shell menus.
        internal static bool Direct3DHint(IntPtr active) =>
            active != IntPtr.Zero && SHQueryUserNotificationState(out int state) == 0 && state == 3;

        private static uint _lastPid;
        private static long _expires;
        private static string? _exe;
        internal static IntPtr Active(out string? exe, bool resolve)
        {
            exe = null;
            var hwnd = GetForegroundWindow();
            if (!IsProgram(hwnd)) return IntPtr.Zero;
            if (!resolve) return hwnd;
            GetWindowThreadProcessId(hwnd, out uint pid);
            long now = Environment.TickCount64;
            if (pid != _lastPid || now >= _expires)
            {
                _lastPid = pid;
                _expires = now + 5000;
                _exe = null;
                try
                {
                    using var p = System.Diagnostics.Process.GetProcessById((int)pid);
                    _exe = p.ProcessName + ".exe";
                }
                catch (Exception e) when (e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException) { }
            }
            exe = _exe;
            return hwnd;
        }

        // A single enumeration serves every monitor. Buffers belong to the UI thread.
        public static void ScanAll(PixelRect[] screens, (bool Maximized, bool Fullscreen)[] states, IntPtr excluded = default, IntPtr game = default)
        {
            Array.Clear(states);
            if (screens.Length == 0) return;
            EnumWindows((hWnd, _) =>
            {
                if (hWnd == excluded || !IsProgram(hWnd) || !GetWindowRect(hWnd, out Rect r)) return true;
                if ((GetWindowLong(hWnd, -20) & 0x080000A0) != 0) return true;
                bool maximized = hWnd != game && IsZoomed(hWnd) &&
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
            if (pid == Environment.ProcessId || (pid!=0 && pid==Panels.PanelHost.PanelPid)) return false;

            // DWMWA_CLOAKED: lathatatlan UWP vagy masik virtualis asztalon levo ablak
            if (DwmGetWindowAttribute(hWnd, 14, out int cloaked, sizeof(int)) == 0 && cloaked != 0) return false;

            string name = ClassOf(hWnd);
            if (ForegroundRules.Tray(name)) return false;
            const uint GA_ROOTOWNER = 3;
            var root = GetAncestor(hWnd, GA_ROOTOWNER);
            string owner = root == IntPtr.Zero || root == hWnd ? "" : ClassOf(root);
            if (root != IntPtr.Zero && root != hWnd)
            {
                GetWindowThreadProcessId(root, out uint ownerPid);
                if (ownerPid == Environment.ProcessId || (ownerPid!=0 && ownerPid==Panels.PanelHost.PanelPid)) return false;
            }
            if (ForegroundRules.Ignore(name, owner, false)) return false;
            if (!ForegroundRules.NeedsShellCheck(name)) return true;
            GetWindowThreadProcessId(GetShellWindow(), out uint shellPid);
            return !ForegroundRules.Ignore(name, owner, pid != 0 && pid == shellPid);
        }

        private static string ClassOf(IntPtr window)
        {
            var name = (_className ??= new StringBuilder(256)).Clear();
            GetClassName(window, name, name.Capacity);
            return name.ToString();
        }
    }
}
