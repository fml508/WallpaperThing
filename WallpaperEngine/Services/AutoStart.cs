using System;
using System.Runtime.Versioning;
using Microsoft.Win32;

namespace WallpaperEngine.Services
{
    [SupportedOSPlatform("windows")]
    public static class AutoStart
    {
        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string Name = "WallpaperThing";

        public static bool IsEnabled()
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey);
            return key?.GetValue(Name) != null;
        }

        public static void Set(bool enabled)
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKey);
            if (enabled)
                key.SetValue(Name, $"\"{Environment.ProcessPath}\"");
            else
                key.DeleteValue(Name, false);
        }
    }
}
