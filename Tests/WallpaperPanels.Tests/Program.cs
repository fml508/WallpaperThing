using Panel=WallpaperEngine.Services.Panels.Panel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Headless;
using Avalonia.Interactivity;
using Avalonia.Threading;
using System.Diagnostics;
using System.IO.Pipes;
using System.Net;
using WallpaperEngine.Services;
using WallpaperEngine.Services.Panels;
using WallpaperEngine;
using WallpaperEngine.Services.Performance;
using WallpaperEngine.Services.WallpaperSources;
using WallpaperEngine.Services.Caching;
using WallpaperEngine.Views;

internal static class Program
{
    static bool done;
    static void Check(bool success,string action)
    {
        if (!success) throw new Exception(action);
        Console.Error.WriteLine("PASS: "+action);
    }

    [STAThread]
    public static int Main(string[] args)
    {
        if(args.Length==3 && args[0]=="--wallpaper-ui")
        {
            var builder=OperatingSystem.IsWindows() ? AppBuilder.Configure<PanelApp>() : AppBuilder.Configure<StreamApp>();
            builder.UseHeadless(new AvaloniaHeadlessPlatformOptions())
                .AfterSetup(_=>Dispatcher.UIThread.Post(Exercise))
                .StartWithClassicDesktopLifetime(args);
            return done ? 0 : 1;
        }
        Parent().GetAwaiter().GetResult();
        return 0;
    }

    private static async void Exercise()
    {
        var life=(IClassicDesktopStyleApplicationLifetime)Application.Current!.ApplicationLifetime!;
        for(int i=0;i<300 && life.Windows.OfType<StudioWindow>().FirstOrDefault()?.Current!=Panel.Performance;i++) await Task.Delay(30);
        Check(life.Windows.Count==1,"one shell for repeated tray commands");
        var shell=life.Windows.OfType<StudioWindow>().Single();
        var settings=shell.Editor!;
        var perf=shell.MetricsPage!;
        var browser=shell.Online!;
        Check(shell.SystemDecorations==SystemDecorations.Full && shell.CanResize &&
              !shell.ExtendClientAreaToDecorationsHint, "native shell caption enabled");
        Check(!browser.IsVisible && perf.IsVisible && !settings.IsVisible,"one visible page");
        for(int i=0;i<150 && perf.FindControl<TextBlock>("Overview")!.Text?.Contains("Lejátszó RAM")!=true;i++)
            await Task.Delay(20);
        Check(perf.FindControl<TextBlock>("Overview")!.Text?.Contains("Lejátszó RAM")==true,"metrics received");
        perf.FindControl<Button>("EmptyCache")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        shell.Navigate(Panel.Settings);
        foreach(double scale in new[] {1.0,1.25,1.5,2.0})
        {
            var area=new PixelRect(-1360,0,1360,728);
            var (width,height)=WallpaperBrowserWindow.FitBrowser(area,scale);
            Check((width+16)*scale<=area.Width && (height+48)*scale<=area.Height,
                  $"browser fits work area at {scale}");
        }
        Check(settings.FindControl<ComboBox>("DecoderBox")!.SelectedIndex==1,"received hardware preference");
        settings.FindControl<ComboBox>("DecoderBox")!.SelectedIndex=2;
        settings.FindControl<ComboBox>("AdaptiveBox")!.SelectedIndex=1;
        settings.FindControl<TextBox>("RuleExe")!.Text="sample.exe";
        settings.FindControl<ComboBox>("RuleAction")!.SelectedIndex=2;
        settings.FindControl<Button>("AddRuleButton")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        settings.FindControl<ComboBox>("ThemeChoice")!.SelectedIndex=2;
        settings.FindControl<ComboBox>("LanguageChoice")!.SelectedIndex=1;
        foreach(var page in new[]{Panel.Library,Panel.Home,Panel.Browser,Panel.Settings})
            shell.Navigate(page);
        Check(shell.Editor==settings && shell.Online==browser && life.Windows.Count==1,"page reuse");
        settings.FindControl<Button>("SaveSettings")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        for(int i=0;i<200 && settings.IsVisible;i++) await Task.Delay(25);
        Check(shell.Current==Panel.Home && shell.Editor==null && shell.IsVisible,"save returns home");
        Check(shell.FindControl<Button>("GoSettings")!.Content?.ToString()=="Settings","English navigation");
        Check(shell.RequestedThemeVariant==Avalonia.Styling.ThemeVariant.Dark,"dark theme");
        done=true;
        shell.Close();
    }

    static async Task Parent()
    {
        foreach(var bytes in new[]{new byte[4],BitConverter.GetBytes(PanelWire.Maximum+1),new byte[]{2,0,0,0,1}})
        {
            try { using var bad=new PanelWire(new MemoryStream(bytes)); await bad.Receive(); throw new Exception("accepted invalid packet"); }
            catch(Exception e) when (e is InvalidDataException or EndOfStreamException) {}
        }
        Check(true,"reject invalid and truncated packets");
        var policy=new SourceRequestPolicy();
        foreach(var code in new[]{HttpStatusCode.Forbidden,HttpStatusCode.TooManyRequests})
            try { await policy.SendAsync(code.ToString(),_=>Task.FromResult(new HttpResponseMessage(code)),default); }
            catch(HttpRequestException) {}
        var next=new SourceRequestPolicy();
        next.Restore(policy.Export());
        Check(next.GetBlockMessage("Forbidden")!=null && next.GetBlockMessage("TooManyRequests")!=null,"403 and 429 survive reopening");
        for (int cycle=0;cycle<2;cycle++)
        {
            string name="WallpaperThing-"+Guid.NewGuid().ToString("N");
            using var server=OperatingSystem.IsWindows() ? new NamedPipeServerStream(name,PipeDirection.InOut,1,PipeTransmissionMode.Byte,
                PipeOptions.CurrentUserOnly|PipeOptions.Asynchronous) : null;
            var info=PanelHost.Launch(name);
            if(Path.GetFileNameWithoutExtension(info.FileName)=="dotnet") info.ArgumentList[0]=typeof(Program).Assembly.Location;
            if(server==null) info.RedirectStandardInput=info.RedirectStandardOutput=true;
            using var child=Process.Start(info)!;
            using var timeout=new CancellationTokenSource(20000);
            if(server!=null)
            {
                await server.WaitForConnectionAsync(timeout.Token);
                PanelWire.Verify(server,child.Id,true);
            }
            Stream channel=server is null ? new Pair(child.StandardOutput.BaseStream,child.StandardInput.BaseStream) : server;
            using var cancel=timeout.Token.Register(channel.Dispose);
            using var wire=new PanelWire(channel);
            Check((await wire.Receive()).Kind==Command.Ready,"child connected");
            long serial=0;
            var draft=new AppSettings{FolderPath=AppContext.BaseDirectory,VideoDecoderMode=DecodeMode.Hardware};
            foreach(var p in new[]{Panel.Settings,Panel.Settings,Panel.Browser,Panel.Performance})
                await wire.Send(new(Command.Open,p,++serial,draft,new Machine(16000,8000,4,1080,1,false),Limits:policy.Export()));
            bool saved=false,cleared=false;
            using var metrics=new PlayerMetrics(new MediaRamCache());
            while(true)
            {
                Packet req=await wire.Receive();
                if(req.Kind==Command.Idle) { Check(req.Serial==serial,"idle after last window"); break; }
                if(req.Kind==Command.Save) saved=req.Settings is { VideoDecoderMode: DecodeMode.Software, AdaptiveEnabled: true, EnglishUI: true, UiTheme: 2,
                    Rules: [{ Exe: "sample.exe", Action: PlaybackAction.Pause, Enabled: true }] };
                if(req.Kind==Command.Clear) cleared=true;
                await wire.Send(new(Command.Answer,Ok:true,Stats:req.Kind==Command.Measure ? metrics.Capture(true):null));
            }
            wire.Dispose();
            await child.WaitForExitAsync(timeout.Token);
            Check(saved && cleared && child.ExitCode==0,"save, clear and orderly UI exit");
        }
    }
}

// Unix CI uses redirected streams if local Unix sockets are unavailable.
// The Windows test launches PanelApp and uses the production named pipe.
internal sealed class StreamApp : Application
{
    public StreamApp() { }
    public override void Initialize() => Styles.Add(new Avalonia.Themes.Fluent.FluentTheme());
    public override void OnFrameworkInitializationCompleted()
    {
        var life=(IClassicDesktopStyleApplicationLifetime)ApplicationLifetime!;
        life.ShutdownMode=ShutdownMode.OnExplicitShutdown;
        App.DisableAvaloniaDataAnnotationValidation();
        Dispatcher.UIThread.Post(async () =>
        {
            var client=new PanelClient(life);
            try { await client.Exchange(new Pair(Console.OpenStandardInput(),Console.OpenStandardOutput())); }
            catch(EndOfStreamException) {}
            finally { await client.Close(); }
        });
        base.OnFrameworkInitializationCompleted();
    }
}

internal sealed class Pair(Stream input,Stream output) : Stream
{
    public override ValueTask<int> ReadAsync(Memory<byte> b,CancellationToken ct=default)=>new(Task.Run(()=>input.Read(b.Span),ct));
    public override ValueTask WriteAsync(ReadOnlyMemory<byte> b,CancellationToken ct=default)=>new(Task.Run(()=>{output.Write(b.Span);output.Flush();},ct));
    public override bool CanRead=>true;
    public override bool CanSeek=>false;
    public override bool CanWrite=>true;
    public override long Length=>throw new NotSupportedException();
    public override long Position {get=>throw new NotSupportedException();set=>throw new NotSupportedException();}
    public override long Seek(long x,SeekOrigin y)=>throw new NotSupportedException();
    public override void SetLength(long x)=>throw new NotSupportedException();
    public override int Read(byte[] data,int offset,int size)=>input.Read(data,offset,size);
    public override void Write(byte[] data,int offset,int size)=>output.Write(data,offset,size);
    public override void Flush()=>output.Flush();
    protected override void Dispose(bool disposing)
    {
        if(disposing){output.Dispose();input.Dispose();}
        base.Dispose(disposing);
    }
}
