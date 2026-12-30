using System;
using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using WallpaperEngine.Services.Caching;
using WallpaperEngine.Services.Performance;
using WallpaperEngine.Services.Rendering;

namespace WallpaperEngine.Views;

public partial class PerformanceWindow : Window
{
    private readonly MediaRamCache? _cache;
    private readonly DispatcherTimer _timer=new(){Interval=TimeSpan.FromSeconds(1)};
    private IoTotals? _previous;
    private long _last;
    private TimeSpan _cpu;
    public PerformanceWindow() { InitializeComponent(); }
    public PerformanceWindow(MediaRamCache cache) : this()
    {
        _cache=cache;
        _timer.Tick+=(_,_)=>Refresh();
        Opened+=(_,_)=>{Refresh();_timer.Start();};
        Closed+=(_,_)=>_timer.Stop();
    }
    private static double MiB(long bytes)=>bytes/1048576d;
    private void Refresh()
    {
        using var proc=Process.GetCurrentProcess();
        long now=Environment.TickCount64;
        double seconds=Math.Max(.001,(now-_last)/1000d);
        var cpu=proc.TotalProcessorTime;
        var io=StorageDiagnostics.ProcessIo(proc);
        string usage=_last==0?"—":$"{Math.Clamp((cpu-_cpu).TotalSeconds/seconds/Environment.ProcessorCount*100,0,100):F1}%";
        string rate=io is {} current && _previous is {} old && current.Read>=old.Read && current.Written>=old.Written
            ? $"Olvasás: {(current.Read-old.Read)/1048576d/seconds:F2} MiB/s | Írás: {(current.Written-old.Written)/1048576d/seconds:F2} MiB/s"
            : "Olvasás/írás: —";
        string totals=io is {} count?$"Folyamat összesen: {count.Read/1048576d:F1} MiB olvasás, {count.Written/1048576d:F1} MiB írás":"Folyamat I/O nem érhető el";
        ProcessText.Text=$"CPU: {usage} | RAM: {MiB(proc.WorkingSet64):F1} MiB\n{rate}\n{totals}";
        var heap = GC.GetGCMemoryInfo();
        MemoryText.Text = $"Privát memória: {MiB(proc.PrivateMemorySize64):F1} MiB   •   .NET becslés: {MiB(GC.GetTotalMemory(false)):F1} MiB\n" +
            $".NET által lefoglalt lapok az utolsó GC-nél: {MiB(heap.TotalCommittedBytes):F1} MiB   •   Gen 2 GC: {GC.CollectionCount(2)}\n" +
            $"Átmeneti puffer: {MiB(MemoryFrameProvider.BufferBytes):F1} MiB   •   Aktív segédlejátszó: {MemoryFrameProvider.ActiveDecoders}\n" +
            $"Háttérréteg képei: {MainWindow.LiveImages}   •   Nyitott cache-olvasók: {_cache?.Stats.ActiveLeases ?? 0}";
        _last=now;_cpu=cpu;_previous=io;
        if(_cache!=null)
        {
            var c=_cache.Stats;
            double hit=c.Hits+c.Misses==0?0:100d*c.Hits/(c.Hits+c.Misses);
            CacheText.Text=$"Használat: {MiB(c.ResidentBytes):F1} / {MiB(c.LimitBytes):F0} MiB | Betöltés alatt: {MiB(c.ReservedBytes):F1} MiB\n" +
                $"Elemei: {c.Entries} | Cache-találatok: {c.Hits}, hiányok: {c.Misses} ({hit:F1}%)\n" +
                $"Cache-be olvasva: {MiB(c.DiskBytes):F1} MiB | Közvetlen megnyitások: {c.Bypasses}";
            CacheProgress.Value=c.LimitBytes==0?0:Math.Clamp(100d*c.ResidentBytes/c.LimitBytes,0,100);
        }
        SnapshotText.Text=$"Memóriából kinyert képkockák: {StorageDiagnostics.MemoryFrames}\n"+
            $"Kompatibilitási PNG-k: {StorageDiagnostics.SnapshotCount} ({MiB(StorageDiagnostics.SnapshotBytes):F1} MiB sikeresen beolvasott PNG)\n"+
            $"Sikertelen képkockakérések: {StorageDiagnostics.FailedFrames}";
    }
    private void ClearCache_Click(object? sender,RoutedEventArgs e) { _cache?.Clear(); Refresh(); }
}
