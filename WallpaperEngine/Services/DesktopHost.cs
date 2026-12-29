using System;
using System.Runtime.InteropServices;

namespace WallpaperEngine.Services
{
    public static class DesktopHost
    {
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern IntPtr FindWindow(string lpClassName, string? lpWindowName);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern IntPtr FindWindowEx(IntPtr parent, IntPtr childAfter, string lpszClass, string? lpszWindow);

        [DllImport("user32.dll")]
        static extern IntPtr SendMessageTimeout(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam,
            uint flags, uint timeout, out IntPtr result);

        [DllImport("user32.dll")]
        static extern bool EnumWindows(EnumWindowsProc proc, IntPtr lParam);

        [DllImport("user32.dll")]
        static extern IntPtr SetParent(IntPtr child, IntPtr newParent);

        [DllImport("user32.dll")]
        static extern int GetWindowLong(IntPtr hWnd, int index);

        [DllImport("user32.dll")]
        static extern int SetWindowLong(IntPtr hWnd, int index, int value);

        [DllImport("user32.dll")]
        static extern bool SetLayeredWindowAttributes(IntPtr hWnd, uint key, byte alpha, uint flags);

        [DllImport("user32.dll")]
        static extern bool SetWindowPos(IntPtr hWnd, IntPtr after, int x, int y, int cx, int cy, uint flags);

        [DllImport("user32.dll")]
        static extern bool GetWindowRect(IntPtr hWnd, out Rect rect);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern bool SystemParametersInfo(uint action, uint param, string? value, uint winIni);

        delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        [StructLayout(LayoutKind.Sequential)]
        struct Rect { public int Left, Top, Right, Bottom; }

        const int GWL_STYLE = -16;
        const int GWL_EXSTYLE = -20;
        const int WS_CHILD = 0x40000000;
        const int WS_POPUP = unchecked((int)0x80000000);
        const int WS_EX_TOOLWINDOW = 0x00000080;
        const int WS_EX_LAYERED = 0x00080000;
        const int WS_EX_NOACTIVATE = 0x08000000;
        const uint LWA_ALPHA = 0x2;
        const uint SWP_NOACTIVATE = 0x0010;
        const uint SWP_SHOWWINDOW = 0x0040;

        [DllImport("user32.dll")]
        public static extern bool IsWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        static extern bool ShowWindow(IntPtr hWnd, int command);

        // SW_SHOWNA / SW_HIDE: nem veszi el a fokuszt
        public static void SetVisible(IntPtr hwnd, bool visible) => ShowWindow(hwnd, visible ? 8 : 0);

        // Az Explorer ujrainditasa kozben nincs Progman ablak
        public static bool IsShellRunning() => FindWindow("Progman", null) != IntPtr.Zero;

        public static bool Attach(IntPtr hwnd, int x, int y, int width, int height)
        {
            IntPtr progman = FindWindow("Progman", null);
            if (progman == IntPtr.Zero) return false;

            SendMessageTimeout(progman, 0x052C, new IntPtr(0xD), new IntPtr(1), 0, 1000, out _);

            IntPtr parent;
            IntPtr insertAfter;
            IntPtr defView = FindWindowEx(progman, IntPtr.Zero, "SHELLDLL_DefView", null);

            if (defView != IntPtr.Zero)
            {
                parent = progman;
                insertAfter = defView;
            }
            else
            {
                parent = FindWallpaperWorker();
                insertAfter = IntPtr.Zero;
            }

            if (parent == IntPtr.Zero) return false;

            int style = GetWindowLong(hwnd, GWL_STYLE);
            SetWindowLong(hwnd, GWL_STYLE, (style & ~WS_POPUP) | WS_CHILD);

            int exStyle = GetWindowLong(hwnd, GWL_EXSTYLE);
            SetWindowLong(hwnd, GWL_EXSTYLE, exStyle | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_LAYERED);
            SetLayeredWindowAttributes(hwnd, 0, 255, LWA_ALPHA);

            SetParent(hwnd, parent);

            GetWindowRect(parent, out Rect area);
            return SetWindowPos(hwnd, insertAfter, x - area.Left, y - area.Top, width, height,
                SWP_NOACTIVATE | SWP_SHOWWINDOW);
        }

        public static void RestoreWallpaper() => SystemParametersInfo(0x0014, 0, null, 0x02);

        private static IntPtr FindWallpaperWorker()
        {
            IntPtr worker = IntPtr.Zero;
            EnumWindows((window, _) =>
            {
                if (FindWindowEx(window, IntPtr.Zero, "SHELLDLL_DefView", null) != IntPtr.Zero)
                    worker = FindWindowEx(IntPtr.Zero, window, "WorkerW", null);
                return worker == IntPtr.Zero;
            }, IntPtr.Zero);
            return worker;
        }
    }
}
