using System;
using System.Runtime.InteropServices;

namespace WallpaperEngine.Services
{
    // Kikapcsolt-e a kijelzo (energiagazdalkodasi ertesites)
    public static class DisplayState
    {
        private delegate uint Callback(IntPtr context, uint type, IntPtr setting);

        [StructLayout(LayoutKind.Sequential)]
        private struct Subscription
        {
            public Callback Callback;
            public IntPtr Context;
        }

        [DllImport("powrprof.dll")]
        private static extern uint PowerSettingRegisterNotification(ref Guid setting, uint flags,
            ref Subscription recipient, out IntPtr handle);

        private static Subscription _subscription;
        private static volatile bool _off;

        public static bool IsOff => _off;

        public static void Watch()
        {
            // GUID_CONSOLE_DISPLAY_STATE: 0 = ki, 1 = be, 2 = halvanyitva
            var guid = new Guid("6fe69556-704a-47a0-8f24-c28d936fda47");
            _subscription = new Subscription
            {
                Callback = (_, _, setting) =>
                {
                    _off = Marshal.ReadByte(setting, 20) == 0;
                    return 0;
                }
            };
            if (PowerSettingRegisterNotification(ref guid, 2, ref _subscription, out _) != 0)
                Log.Write("A kijelzo allapota nem figyelheto");
        }
    }
}
