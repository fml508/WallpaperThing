using System;
using System.IO;
using System.IO.Pipes;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;
using Avalonia.Themes.Fluent;
using WallpaperEngine.Services.Performance;
using WallpaperEngine.Services.WallpaperSources;
using WallpaperEngine.Views;

namespace WallpaperEngine.Services.Panels;

internal sealed class PanelApp : Application
{
    public PanelApp() { }
    public override void Initialize() => Styles.Add(new FluentTheme());
    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.ShutdownMode=ShutdownMode.OnExplicitShutdown;
            App.DisableAvaloniaDataAnnotationValidation();
            Dispatcher.UIThread.Post(()=>new PanelClient(desktop).Run());
        }
        base.OnFrameworkInitializationCompleted();
    }
}

internal sealed class PanelClient(IClassicDesktopStyleApplicationLifetime desktop)
{
    internal AppSettings Settings { get; private set; } = new();
    internal Machine SystemInfo { get; private set; }
    internal long Limit { get; private set; }
    internal bool FirstRun { get; private set; }
    private PanelWire? _wire;
    private readonly SemaphoreSlim _gate=new(1,1);
    private TaskCompletionSource<Packet>? _answer;
    private long _serial;
    private bool _closing;
    private int _draining;
    private SettingsWindow? _settings;
    private WallpaperBrowserWindow? _browser;
    private PerformanceWindow? _performance;

    internal async void Run()
    {
        try
        {
            var args=desktop.Args ?? Array.Empty<string>();
            if (args.Length!=3 || !args[1].StartsWith("WallpaperThing-",StringComparison.Ordinal)
                || !Guid.TryParseExact(args[1].Substring("WallpaperThing-".Length),"N",out _)
                || !int.TryParse(args[2],out int parentId) || parentId<=0) return;
            using var pipe=new NamedPipeClientStream(".",args[1],PipeDirection.InOut,
                PipeOptions.CurrentUserOnly|PipeOptions.Asynchronous,System.Security.Principal.TokenImpersonationLevel.Identification);
            await pipe.ConnectAsync(10000);
            PanelWire.Verify(pipe,parentId,false);
            using var parent=Process.GetProcessById(parentId);
            if (OperatingSystem.IsWindows() && !string.Equals(parent.MainModule?.FileName,
                Environment.ProcessPath,StringComparison.OrdinalIgnoreCase)) return;
            await Exchange(pipe);
        }
        catch(EndOfStreamException) { }
        catch(Exception e) { Log.Write("Panel kapcsolat: "+e.Message); }
        finally { await Close(); }
    }

    internal async Task Exchange(Stream connection)
    {
        using var wire=new PanelWire(connection);
        _wire=wire;
        SourceRequestPolicy.Shared.Restricted=Changed;
        await wire.Send(new(Command.Ready));
        while(true)
        {
            Packet msg=await wire.Receive();
            if (msg.Kind==Command.Answer && _answer!=null) _answer.TrySetResult(msg);
            else if (msg.Kind==Command.Open && msg.Settings!=null && msg.Serial>_serial)
            {
                if (_serial==0) SourceRequestPolicy.Shared.Restore(msg.Limits);
                _serial=msg.Serial;
                Settings=msg.Settings;
                SystemInfo=msg.Machine;
                FirstRun=msg.FirstRun;
                Limit=msg.Limit;
                Show(msg.Window);
            }
            else throw new InvalidDataException();
        }
    }

    internal async Task Close()
    {
        _closing=true;
        SourceRequestPolicy.Shared.Restricted=null;
        _answer?.TrySetResult(new(Command.Answer));
        _settings?.Close();
        _performance?.Close();
        if (_browser!=null) await _browser.CloseAndDrainAsync();
        desktop.Shutdown();
    }

    private void Changed() => Dispatcher.UIThread.Post(()=>_ = Signal(Command.Policy));
    private async Task Signal(Command kind)
    {
        if (_closing || _wire==null) return;
        try { await _wire.Send(new(kind,Serial:_serial,Limits:SourceRequestPolicy.Shared.Export())); }
        catch { _wire.Dispose(); }
    }

    private void Show(Panel panel)
    {
        Window? current=panel switch
        {
            Panel.Settings=>_settings, Panel.Browser=>_browser, Panel.Performance=>_performance,
            _=>throw new InvalidDataException()
        };
        if (current!=null)
        {
            if (current.WindowState==WindowState.Minimized) current.WindowState=WindowState.Normal;
            current.Activate();
            return;
        }
        Window created=panel switch
        {
            Panel.Settings=>_settings=new SettingsWindow(this),
            Panel.Browser=>_browser=new WallpaperBrowserWindow(this),
            _=>_performance=new PerformanceWindow(this)
        };
        created.Closed+=async (_,_) =>
        {
            if (created==_settings) _settings=null;
            if (created==_performance) _performance=null;
            if (created==_browser) _browser=null;
            _draining++;
            try
            {
                if (created is WallpaperBrowserWindow browser) await browser.PendingOperation;
                if (created is PerformanceWindow && !_closing) await Request(new(Command.EndMeasure));
            }
            finally
            {
                _draining--;
                if (!_closing && _draining==0 && _settings==null && _browser==null && _performance==null)
                    await Signal(Command.Idle);
            }
        };
        created.Show();
        created.Activate();
    }

    internal async Task<Packet> Request(Packet request)
    {
        await _gate.WaitAsync();
        try
        {
            if (_closing || _wire==null) return new(Command.Answer);
            _answer=new(TaskCreationOptions.RunContinuationsAsynchronously);
            await _wire.Send(request);
            return await _answer.Task.WaitAsync(TimeSpan.FromSeconds(60));
        }
        catch(Exception e)
        {
            Log.Write("Panel kérés: "+e.Message);
            _wire?.Dispose();
            return new(Command.Answer);
        }
        finally { _answer=null; _gate.Release(); }
    }

    internal async Task<bool> Save(AppSettings draft, bool autoRun)
    {
        var reply=await Request(new(Command.Save,Settings:draft,AutoRun:autoRun));
        if (!reply.Ok) return false;
        Settings=draft;
        FirstRun=false;
        Limit=reply.Limit;
        SystemInfo=reply.Machine;
        _browser?.FolderChanged();
        return true;
    }

    internal Machine ScanMachine()
    {
        var screens=_settings?.Screens.All;
        return screens==null ? SystemInfo : Machine.Read(screens.Select(s=>s.Bounds.Height).DefaultIfEmpty(0).Max(),screens.Count);
    }
    internal bool IsInMediaFolder(string path) =>
        string.Equals(Path.GetDirectoryName(Path.GetFullPath(path)),
            Path.TrimEndingDirectorySeparator(Path.GetFullPath(Settings.FolderPath)),StringComparison.OrdinalIgnoreCase)
            && File.Exists(path);
    internal Task RefreshMediaLibraryAsync() => Request(new(Command.Refresh));
    internal async Task<bool> ShowDownloadedWallpaperAsync(string path) =>
        (await Request(new(Command.Apply,Path:path))).Ok;
}
