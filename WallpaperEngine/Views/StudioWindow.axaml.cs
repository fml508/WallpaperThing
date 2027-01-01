using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Styling;
using WallpaperEngine.Services.Panels;
using WallpaperEngine.Services.Performance;
using WallpaperEngine.ViewModels;
using WallpaperEngine.Services.Transitions;
using Panel = WallpaperEngine.Services.Panels.Panel;

namespace WallpaperEngine.Views;

public partial class StudioWindow : Window
{
    private static readonly Panel[] Order = {Panel.Home,Panel.Library,Panel.Browser,Panel.Effects,Panel.Performance,Panel.Settings};
    private readonly PanelClient _client = null!;
    private bool _changing, _closed;
    private CancellationTokenSource? _scan;
    private string[] _files = Array.Empty<string>(), _filtered = Array.Empty<string>();
    internal SettingsWindow? Editor { get; private set; }
    internal PerformanceWindow? MetricsPage { get; private set; }
    internal WallpaperBrowserWindow? Online { get; private set; }
    internal Panel Current { get; private set; }
    private string L(string hu,string en) => _client.Settings.EnglishUI ? en : hu;

    public StudioWindow() { InitializeComponent(); }
    internal StudioWindow(PanelClient client) : this()
    {
        _client = client;
        Appearance();
        CompactMenu.SelectionChanged += (_,_) =>
        {
            int i=CompactMenu.SelectedIndex;
            if (!_changing && i>=0 && i<Order.Length) Navigate(Order[i]);
        };
        GoLocal.Click += (_,_)=>Navigate(Panel.Library);
        GoOnline.Click += (_,_)=>Navigate(Panel.Browser);
        GoEffects.Click += (_,_)=>Navigate(Panel.Effects);
        GoSettings.Click += (_,_)=>Navigate(Panel.Settings);
        Filter.TextChanged += (_,_)=>FilterFiles();
        Reload.Click += (_,_)=>Scan();
        ApplyFile.Click += async (_,_)=>await ApplySelected();
        Files.DoubleTapped += async (_,_)=>await ApplySelected();
        Files.SelectionChanged += (_,_)=>ApplyFile.IsEnabled=Files.SelectedIndex>=0;
        SizeChanged += (_,e)=>
        {
            Rail.IsVisible=e.NewSize.Width>=910;
            CompactMenu.IsVisible=!Rail.IsVisible;
        };
        PropertyChanged += (_,e)=> { if(e.Property==WindowStateProperty) Online?.VisibilityChanged(); };
        KeyDown += (_,e)=>
        {
            if(e.KeyModifiers!=KeyModifiers.Control) return;
            int index=Array.IndexOf(new[]{Key.D1,Key.D2,Key.D3,Key.D4,Key.D5,Key.D6},e.Key);
            if(index>=0) Navigate(Order[index]);
            else if(e.Key==Key.F) { Navigate(Panel.Library); Filter.Focus(); Filter.SelectAll(); }
            else return;
            e.Handled=true;
        };
    }

    private void Appearance()
    {
        _changing=true;
        Translate();
        RequestedThemeVariant=_client.Settings.UiTheme switch {1=>ThemeVariant.Light,2=>ThemeVariant.Dark,_=>ThemeVariant.Default};
        var labels=_client.Settings.EnglishUI ?
            new[]{"Home","Local library","Online wallpapers","Effects","Performance","Settings"} :
            new[]{"Kezdőlap","Helyi médiatár","Online hátterek","Effektek","Teljesítmény","Beállítások"};
        MenuButtons.Children.Clear();
        CompactMenu.ItemsSource=labels;
        CompactMenu.SelectedIndex=Array.IndexOf(Order,Current);
        for(int i=0;i<Order.Length;i++)
        {
            var page=Order[i];
            var button=new Button { Content=labels[i] };
            button.Classes.Add("nav");
            button.Click+=(_,_)=>Navigate(page);
            MenuButtons.Children.Add(button);
        }
        Intro.Text=L("Válassz hátteret az asztalodra","Choose your desktop wallpaper");
        CurrentFolder.Text=_client.Settings.FolderPath;
        GoLocal.Content=LocalTitle.Text=labels[1];
        GoOnline.Content=labels[2];
        GoEffects.Content=labels[3];
        GoSettings.Content=labels[5];
        SummaryTitle.Text=L("Aktuális beállítások","Current settings");
        var s=_client.Settings;
        Summary.Text=L($"Váltás {s.IntervalSeconds} másodpercenként\nÁtmenet • {s.Transition}  /  {s.TransitionDurationMs} ms\nProfil • {Machine.Label(s.Profile)}",
            $"Switch every {s.IntervalSeconds} seconds\nEffect • {TransitionCatalog.Find(s.Transition).Kind}  /  {s.TransitionDurationMs} ms\nProfile • {s.Profile}");
        Tip.Text=L("Az ablak bezárása után a háttér tovább fut. A tálcaikonról bármikor visszatérhetsz.",
            "Closing this window keeps playback running. Reopen it from the tray icon.");
        Filter.Watermark=L("Keresés fájlnév alapján  •  Ctrl + F","Find by filename  •  Ctrl + F");
        Reload.Content=L("Frissítés","Refresh");
        ApplyFile.Content=L("Beállítás háttérként","Set as wallpaper");
        _changing=false;
    }

    internal void Saved()
    {
        Appearance();
        Online?.FolderChanged();
        if(Current==Panel.Library) Scan();
    }

    private T Add<T>(T page) where T:UserControl
    {

        Pages.Children.Add(page);
        return page;
    }
    internal void Navigate(Panel target)
    {
        if (_closed) return;
        int i=Array.IndexOf(Order,target);
        if(i<0) return;
        if(Current==Panel.Performance && target!=Current) MetricsPage?.Monitor(false);
        if(Current==Panel.Effects && target!=Current) Editor?.StopPreview();
        if(Current==Panel.Library && target!=Current) _scan?.Cancel();
        Current=target;
        _changing=true;
        CompactMenu.SelectedIndex=i;
        for(int j=0;j<Order.Length;j++)
        {
            var classes=MenuButtons.Children[j].Classes;
            classes.Remove("active");
            if(j==i) classes.Add("active");
        }
        _changing=false;
        Control page;
        switch(target)
        {
            case Panel.Settings:
            case Panel.Effects:
                if(Editor==null)
                {
                    var editor=Editor=Add(new SettingsWindow(_client));
                    editor.Finished+=()=>
                    {
                        if (_closed || Editor!=editor) return;
                        editor.Shutdown();
                        Pages.Children.Remove(editor);
                        Editor=null;
                        Navigate(Panel.Home);
                    };
                }
                Editor.EffectsMode(target==Panel.Effects);
                page=Editor;
                break;
            case Panel.Browser: page=Online??=Add(new WallpaperBrowserWindow(_client)); break;
            case Panel.Performance: page=MetricsPage??=Add(new PerformanceWindow(_client)); break;
            case Panel.Library: page=LocalPage; break;
            default: page=HomePage; break;
        }
        foreach(var child in Pages.Children) child.IsVisible=child==page;
        if(target==Panel.Performance) MetricsPage!.Monitor(true);
        if(target==Panel.Library) Scan();
        Online?.VisibilityChanged();
    }

    private async void Scan()
    {
        _scan?.Cancel();
        using var request=new CancellationTokenSource();
        _scan=request;
        string folder=_client.Settings.FolderPath;
        _files=Array.Empty<string>();
        FilterFiles();
        LibraryState.Text=L("Mappa beolvasása…","Reading folder…");
        try
        {
            var list=await Task.Run(()=>Directory.EnumerateFiles(folder)
                .TakeWhile(_=>!request.IsCancellationRequested)
                .Where(MainWindowViewModel.IsSupportedMedia).OrderBy(f=>f,StringComparer.OrdinalIgnoreCase).ToArray());
            if(!request.IsCancellationRequested) { _files=list; FilterFiles(); }
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            if(!request.IsCancellationRequested) LibraryState.Text=L("Válassz elérhető mappát a Beállításokban.","Select an accessible folder in Settings.");
        }
        finally { if(_scan==request) _scan=null; }
    }
    private void FilterFiles()
    {
        string query=Filter.Text?.Trim()??"";
        _filtered=_files.Where(f=>Path.GetFileName(f).Contains(query,StringComparison.OrdinalIgnoreCase)).ToArray();
        Files.SelectedIndex=-1;
        Files.ItemsSource=_filtered.Select(f=>(MainWindowViewModel.IsVideo(f)?"▶   ":"▧   ")+Path.GetFileName(f)).ToArray();
        ApplyFile.IsEnabled=false;
        LibraryState.Text=$"{_filtered.Length} / {_files.Length}  •  {_client.Settings.FolderPath}";
    }
    private bool _applying;
    private async Task ApplySelected()
    {
        int i=Files.SelectedIndex;
        if(_applying || i<0 || i>=_filtered.Length) return;
        _applying=true;
        try
        {
            bool ok=await _client.ShowDownloadedWallpaperAsync(_filtered[i]);
            if(!_closed) LibraryState.Text=ok?L("Háttér kiválasztva.","Wallpaper selected."):L("Nem elérhető. Frissítsd a listát.","Unavailable. Refresh the list.");
        }
        finally { _applying=false; }
    }
    internal async Task Finish()
    {
        _closed=true;
        _scan?.Cancel();
        MetricsPage?.Shutdown();
        Editor?.Shutdown();
        if(Online!=null) await Online.CloseAndDrainAsync();
    }
    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        var screen = Screens.ScreenFromWindow(this) ?? Screens.Primary;
        if (screen == null || WindowState != Avalonia.Controls.WindowState.Normal) return;
        var area = screen.WorkingArea;
        if (area.Width <= 0 || area.Height <= 0) return;
        var scale = screen.Scaling;
        var (width, height) = WallpaperBrowserWindow.FitBrowser(area, scale);
        MinWidth = Math.Min(MinWidth, width);
        MinHeight = Math.Min(MinHeight, height);
        Width = width;
        Height = height;
        Position = new PixelPoint(area.X + Math.Max(0, (area.Width - (int)((width + 16) * scale)) / 2),
                                  area.Y + Math.Max(0, (area.Height - (int)((height + 48) * scale)) / 2));
    }

}
