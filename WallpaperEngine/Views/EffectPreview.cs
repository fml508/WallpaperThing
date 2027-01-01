using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using WallpaperEngine.Services.Transitions;

namespace WallpaperEngine.Views;

public partial class SettingsWindow
{
    private CancellationTokenSource? _preview;
    private WriteableBitmap? _day, _night;
    private bool _flip;
    private TransitionDefinition SelectedEffect =>
        TransitionCatalog.All[Math.Clamp(TransitionComboBox.SelectedIndex,0,TransitionCatalog.All.Count-1)];

    internal void EffectsMode(bool active)
    {
        General.IsVisible=Other.IsVisible=!active;
        EffectsPane.IsVisible=active;
        SettingsScroll.Offset=default;
        if(active && _day==null)
        {
            _day=Landscape(false);
            _night=Landscape(true);
            Stage.Children.Add(Picture(_day));
        }
    }

    private static Image Picture(Bitmap bitmap) => new() { Source=bitmap,Stretch=Stretch.UniformToFill };
    private static WriteableBitmap Landscape(bool night)
    {
        const int w=640,h=260;
        var image=new WriteableBitmap(new PixelSize(w,h),new Vector(96,96),PixelFormat.Bgra8888,AlphaFormat.Opaque);
        using var buffer=image.Lock();
        var row=new int[w];
        for(int y=0;y<h;y++)
        {
            for(int x=0;x<w;x++)
            {
                int dx=x-(night?415:212), dy=y-103;
                int color=night ? (22+y/4)*65536+(32+y/5)*256+84+y/2 :
                    (244+y/26)*65536+(105+y/2)*256+97+y/4;
                if(night && (x*319+y*29+x*y)%907==0) color=0xffffff;
                if(dx*dx+dy*dy<1089) color=night?0xcdeaff:0xffe7a5;
                if(y>145+29*Math.Sin(x*.019)+8*Math.Cos(x*.045)) color=night?0x393e83:0xbd5362;
                if(y>174+19*Math.Cos(x*.024)+10*Math.Sin(x*.04)) color=night?0x212857:0x752f55;
                if(y>205+24*Math.Sin(x*.013)) color=night?0x111931:0x3c2047;
                row[x]=color | unchecked((int)0xff000000);
            }
            System.Runtime.InteropServices.Marshal.Copy(row,0,buffer.Address+y*buffer.RowBytes,w);
        }
        return image;
    }
    internal void StopPreview()
    {
        _preview?.Cancel();
        if (_closed && _preview==null) FreeImages();
    }
    private void FreeImages()
    {
        Stage.Children.Clear();
        _day?.Dispose(); _night?.Dispose();
        _day=_night=null;
    }
    private async void Preview_Click(object? sender,RoutedEventArgs e)
    {
        if(_preview!=null || _day==null || _night==null || _closed) return;
        using var cancel=_preview=new CancellationTokenSource();
        PlayPreview.IsEnabled=false;
        var from=Picture(_flip?_night:_day);
        var to=Picture(_flip?_day:_night);
        try
        {
            Stage.Children.Clear();
            Stage.Children.Add(from);
            Stage.Children.Add(to);
            Stage.UpdateLayout();
            var options=new TransitionOptions(SelectedEffect.Name,(int)(TransitionDurationNumeric.Value??800),
                (MotionDirection)Math.Max(0,TransitionDirectionBox.SelectedIndex),
                RandomEffectsPanel.Children.OfType<CheckBox>().Where(c=>c.IsChecked==true).Select(c=>(string)c.Tag!).ToArray());
            if(TransitionRegistry.Create(options) is { } effect)
                await effect.Start(from,to,true,cancel.Token);
            if(!cancel.IsCancellationRequested) _flip=!_flip;
        }
        catch(OperationCanceledException) { }
        catch(Exception ex) { ErrorText.Text=ex.Message; ErrorText.IsVisible=true; }
        finally
        {
            _preview=null;
            Stage.Children.Clear();
            if(_closed) FreeImages();
            else { Stage.Children.Add(Picture(_flip?_night!:_day!)); PlayPreview.IsEnabled=true; }
        }
    }
}
