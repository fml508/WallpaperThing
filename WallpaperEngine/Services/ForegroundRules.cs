namespace WallpaperEngine.Services;

// Keep real Explorer windows (CabinetWClass) and ordinary dialogs eligible.
// Windows 10 and Windows 11 host the hidden-icons panel differently.
internal static class ForegroundRules
{
    internal static bool Tray(string name) => name is
        "Shell_TrayWnd" or "Shell_SecondaryTrayWnd" or "NotifyIconOverflowWindow" or
        "TopLevelWindowForOverflowXamlIsland" or "TrayNotifyWnd" or "TrayClockWClass" or
        "TrayShowDesktopButtonWClass" or "SystemTray.Main" or "ControlCenterWindow";

    internal static bool Ignore(string name, string owner, bool fromDesktopShell)
    {
        if (Tray(name) || Tray(owner)) return true;
        if (name is "WorkerW" or "Progman" or "Windows.UI.Core.CoreWindow" or
            "XamlExplorerHostIslandWindow" or "tooltips_class32") return true;
        // A regular app's menu still counts as that app. Shell and unowned
        // transient menu windows must not tear down the media player.
        if (name == "#32768") return fromDesktopShell || owner.Length == 0;
        return fromDesktopShell && NeedsShellCheck(name);
    }

    internal static bool NeedsShellCheck(string name) =>
        name is "#32768" or "Windows.UI.Composition.DesktopWindowContentBridge"
            or "Microsoft.UI.Content.DesktopChildSiteBridge" or "Xaml_WindowedPopupClass"
            or "Windows.UI.Input.InputSite.WindowClass" or "Taskbar.TaskbarFrame";
}
