using System;
using System.Runtime.InteropServices;

namespace WallpaperEngine.Services
{
    // Ad-e hangot masik program az alapertelmezett kimeneten (Windows Core Audio)
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    public static class AudioMonitor
    {
        private static DateTime _lastSound = DateTime.MinValue;

        public static bool IsOtherPlaying()
        {
            try
            {
                if (HasSound()) _lastSound = DateTime.UtcNow;
            }
            catch (Exception e) when (e is COMException or InvalidCastException)
            {
                return false;
            }
            // Rovid csendnel ne valtogasson oda-vissza
            return DateTime.UtcNow - _lastSound < TimeSpan.FromSeconds(3);
        }

        private static bool HasSound()
        {
            IMMDeviceEnumerator? enumerator = null;
            IMMDevice? device = null;
            IAudioSessionEnumerator? sessions = null;
            object? activated = null;
            try
            {
                enumerator = (IMMDeviceEnumerator)new DeviceEnumerator();
                enumerator.GetDefaultAudioEndpoint(0, 1, out device);
                Guid iid = typeof(IAudioSessionManager2).GUID;
                device.Activate(ref iid, 23, IntPtr.Zero, out activated);
                ((IAudioSessionManager2)activated).GetSessionEnumerator(out sessions);
                sessions.GetCount(out int count);
                for (int i = 0; i < count; i++)
                {
                    object? session = null;
                    try
                    {
                        sessions.GetSession(i, out session);
                        var control = (IAudioSessionControl2)session;
                        control.GetState(out int state);
                        if (state != 1) continue;
                        control.GetProcessId(out uint pid);
                        if (pid == 0 || pid == Environment.ProcessId) continue;
                        ((IAudioMeterInformation)session).GetPeakValue(out float peak);
                        if (peak > 0.001f) return true;
                    }
                    finally { if (session != null) Marshal.ReleaseComObject(session); }
                }
                return false;
            }
            finally
            {
                if (sessions != null) Marshal.ReleaseComObject(sessions);
                if (activated != null) Marshal.ReleaseComObject(activated);
                if (device != null) Marshal.ReleaseComObject(device);
                if (enumerator != null) Marshal.ReleaseComObject(enumerator);
            }
        }

        [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
        private class DeviceEnumerator { }

        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDeviceEnumerator
        {
            void EnumAudioEndpoints();
            void GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice device);
        }

        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDevice
        {
            void Activate(ref Guid iid, int context, IntPtr parameters, [MarshalAs(UnmanagedType.IUnknown)] out object result);
        }

        [ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioSessionManager2
        {
            void GetAudioSessionControl();
            void GetSimpleAudioVolume();
            void GetSessionEnumerator(out IAudioSessionEnumerator sessions);
        }

        [ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioSessionEnumerator
        {
            void GetCount(out int count);
            void GetSession(int index, [MarshalAs(UnmanagedType.IUnknown)] out object session);
        }

        [ComImport, Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioSessionControl2
        {
            void GetState(out int state);
            void GetDisplayName();
            void SetDisplayName();
            void GetIconPath();
            void SetIconPath();
            void GetGroupingParam();
            void SetGroupingParam();
            void RegisterAudioSessionNotification();
            void UnregisterAudioSessionNotification();
            void GetSessionIdentifier();
            void GetSessionInstanceIdentifier();
            void GetProcessId(out uint processId);
        }

        [ComImport, Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioMeterInformation
        {
            void GetPeakValue(out float peak);
        }
    }
}
