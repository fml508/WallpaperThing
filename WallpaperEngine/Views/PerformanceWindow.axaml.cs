using System;
using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using WallpaperEngine.Services.Panels;

namespace WallpaperEngine.Views;

public partial class PerformanceWindow : UserControl
{
    private readonly PanelClient? _client;
    private readonly DispatcherTimer _timer=new(){Interval=TimeSpan.FromSeconds(1)};
    private bool _reading, _closed;
    public PerformanceWindow() { InitializeComponent(); }
    internal PerformanceWindow(PanelClient client) : this()
    {
        _client=client;
        _timer.Tick+=(_,_)=>Refresh();

        Details.PropertyChanged+=(_,e)=>{ if(e.Property==Expander.IsExpandedProperty && Details.IsExpanded) Refresh(); };
    }
    internal void Monitor(bool active)
    {
        if (active) { Refresh(); _timer.Start(); }
        else
        {
            _timer.Stop();
            if (_client != null) _ = _client.Request(new(Command.EndMeasure));
        }
    }
    internal void Shutdown()
    {
        _closed=true;
        Monitor(false);
    }
    private async void Refresh()
    {
        if (_closed || _reading || _client==null || !IsVisible || (TopLevel.GetTopLevel(this) as Window)?.WindowState==WindowState.Minimized) return;
        _reading=true;
        try
        {
            bool details=Details.IsExpanded;
            var reply=await _client.Request(new(Command.Measure, Details:details));
            if (_closed) return;
            if (reply.Stats is not { } data)
            {
                Overview.Text="A lejátszó adatai nem érhetők el.";
                return;
            }
            using var self=Process.GetCurrentProcess();
            Overview.Text=data.Overview+(_client.Settings.EnglishUI ? $"\nUI RAM: {self.WorkingSet64/1048576d:N0} MiB" : $"\nKezelőfelület RAM (munkakészlet): {self.WorkingSet64/1048576d:N0} MiB");
            EmptyCache.IsEnabled=data.CanClear;
            CacheProgress.IsVisible=RetentionText.IsVisible=data.Visible;
            CacheProgress.Value=data.Progress;
            SimpleCache.Text=data.SimpleCache;
            SimpleFrames.Text=data.SimpleFrames;
            RetentionText.Text=data.RetentionText;
            if (!details) return;
            DecoderText.Text=data.DecoderText;
            GpuText.Text=data.GpuText;
            ProcessText.Text=data.ProcessText;
            MemoryText.Text=data.MemoryText;
            CacheText.Text=data.CacheText;
            SnapshotText.Text=data.SnapshotText;
        }
        finally { _reading=false; }
    }
    private async void ClearCache_Click(object? sender,RoutedEventArgs e)
    {
        if (_client==null) return;
        EmptyCache.IsEnabled=false;
        await _client.Request(new(Command.Clear));
        Refresh();
    }
}
