using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using WallpaperEngine.Services.WallpaperSources;
using WallpaperEngine.ViewModels;

namespace WallpaperEngine.Services.Panels;

// All state transitions run on the playback dispatcher. Pipe I/O is asynchronous.
internal sealed class PanelHost(MainWindowViewModel player)
{
    private readonly HashSet<Panel> _waiting = new();
    private PanelWire? _wire;
    private readonly CancellationTokenSource _stop = new();
    private Task? _lifetime;
    private bool _running;
    private long _serial;
    private SourceRequestPolicy.Entry[] _limits = Array.Empty<SourceRequestPolicy.Entry>();
    internal static int PanelPid { get; private set; }

    internal void Open(Panel panel)
    {
        if (_stop.IsCancellationRequested) return;
        if (_wire is { } wire) { _ = Notify(wire,panel); return; }
        _waiting.Add(panel);
        if (_running) return;
        _running = true;
        _lifetime = Run();
    }

    private async Task Notify(PanelWire wire,Panel window)
    {
        try
        {
            await wire.Send(new(Command.Open,window,++_serial,player.Settings,player.SystemInfo,
                player.Settings.FirstRun,player.MediaCache.Stats.LimitBytes,Limits:_limits));
        }
        catch (Exception e) { Log.Write("UI értesítés: "+e.Message); wire.Dispose(); }
    }

    internal static ProcessStartInfo Launch(string name)
    {
        string exe=Environment.ProcessPath ?? throw new InvalidOperationException();
        var info = new ProcessStartInfo(exe) { UseShellExecute=false, WorkingDirectory=AppContext.BaseDirectory };
        if (Path.GetFileNameWithoutExtension(exe).Equals("dotnet",StringComparison.OrdinalIgnoreCase))
            info.ArgumentList.Add(Environment.GetCommandLineArgs()[0]);
        info.ArgumentList.Add("--wallpaper-ui");
        info.ArgumentList.Add(name);
        info.ArgumentList.Add(Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture));
        return info;
    }

    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet=System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern int MessageBox(IntPtr hwnd,string text,string title,uint flags);

    private async Task Run()
    {
        await Task.Yield();
        Process? child=null;
        try
        {
            string name="WallpaperThing-"+Guid.NewGuid().ToString("N");
            using var pipe = new NamedPipeServerStream(name,PipeDirection.InOut,1,PipeTransmissionMode.Byte,
                PipeOptions.Asynchronous|PipeOptions.CurrentUserOnly);
            using var close = _stop.Token.Register(pipe.Dispose);
            child=Process.Start(Launch(name)) ?? throw new IOException("Panel start failed");
            PanelPid=child.Id;
            using var startup=CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
            startup.CancelAfter(TimeSpan.FromSeconds(20));
            await pipe.WaitForConnectionAsync(startup.Token);
            PanelWire.Verify(pipe,child.Id,true);
            using var wire=new PanelWire(pipe);
            using (startup.Token.Register(pipe.Dispose))
                if ((await wire.Receive()).Kind!=Command.Ready) throw new InvalidDataException();
            _wire=wire;
            var initial=new List<Panel>(_waiting);
            _waiting.Clear();
            foreach(var p in initial) await Notify(wire,p);
            using var session=new PlayerSession(player);
            while (!_stop.IsCancellationRequested)
            {
                Packet req=await wire.Receive();
                if (_stop.IsCancellationRequested) return;
                if (req.Kind is Command.Idle or Command.Policy)
                {
                    if (req.Limits is { Length: <=32 } states) _limits=states;
                    if (req.Kind==Command.Idle && req.Serial==_serial)
                    {
                        // A subsequent tray click waits for this child to leave.
                        _wire=null;
                        return;
                    }
                    continue;
                }
                await wire.Send(await session.Handle(req));
            }
        }
        catch (Exception e)
        {
            if (!_stop.IsCancellationRequested)
            {
                Log.Write("Kezelőfelület: "+e.Message);
                _waiting.Clear();
                if (_wire==null && OperatingSystem.IsWindows())
                    _ = Task.Run(() => MessageBox(IntPtr.Zero,
                        "A kezelőfelület indítása sikertelen. Próbáld újra a tálcaikon menüjéből.",
                        "WallpaperThing", 0x30));
            }
        }
        finally
        {
            _wire=null;
            if (child!=null)
            {
                try
                {
                    await child.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(8));
                }
                catch (Exception e) { Log.Write("UI kilépés: "+e.Message); }
                child.Dispose();
            }
            PanelPid=0;
            _running=false;
            if (_waiting.Count!=0 && !_stop.IsCancellationRequested)
                Open(System.Linq.Enumerable.First(_waiting));
        }
    }

    internal async Task Stop()
    {
        _stop.Cancel();
        if (_lifetime!=null) await _lifetime;
    }
}

internal sealed class PlayerSession(MainWindowViewModel player) : IDisposable
{
    private PlayerMetrics? _metrics;
    public void Dispose() { _metrics?.Dispose(); _metrics=null; }

    internal async Task<Packet> Handle(Packet req)
    {
        var no=new Packet(Command.Answer);
        var yes=no with { Ok=true };
        try
        {
            switch(req.Kind)
            {
                case Command.Measure:
                    _metrics ??= new PlayerMetrics(player.MediaCache);
                    var stats = _metrics.Capture(req.Details,player.Settings.EnglishUI);
                    stats.Overview += "\n" + player.RuleStatus;
                    return yes with { Stats=stats };
                case Command.EndMeasure:
                    Dispose();
                    return yes;
                case Command.Clear:
                    player.MediaCache.Clear();
                    return yes;
                case Command.Refresh:
                    await player.RefreshMediaLibraryAsync();
                    return yes;
                case Command.Apply when req.Path is { } path && Path.IsPathFullyQualified(path):
                    return await player.ShowDownloadedWallpaperAsync(path) ? yes : no;
                case Command.Save when req.Settings is { } draft:
                    if (draft.UiTheme is < 0 or > 2 || !draft.ValidRules() || !Path.IsPathFullyQualified(draft.FolderPath) || draft.IntervalSeconds is <1 or >86400 ||
                        !Enum.IsDefined(draft.VideoDecoderMode) || !Enum.IsDefined(draft.Profile)) return no;
                    var machine=player.ScanMachine();
                    if (!await Task.Run(draft.Save)) return no;
                    player.ApplySavedSettings(machine,draft);
                    if (OperatingSystem.IsWindows() && req.AutoRun is bool enabled)
                    {
                        try { if (AutoStart.IsEnabled()!=enabled) AutoStart.Set(enabled); }
                        catch(Exception e) { Log.Write("Windows automatikus indítás: "+e.Message); }
                    }
                    return yes with { Limit=player.MediaCache.Stats.LimitBytes, Machine=machine };
                default: return no;
            }
        }
        catch (Exception e) { Log.Write("UI művelet: "+e.Message); return no; }
    }
}
