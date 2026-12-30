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
        ProcessText.Text=$"CPU: {usage}\n{rate}\n{totals}";
        var memory = StorageDiagnostics.Memory(proc);
        var heap = GC.GetGCMemoryInfo();
        string privateRam = memory.PrivateWorkingSet is long value ? $"{MiB(value):F1} MiB" : "nem elérhető";
        string loh = heap.Index > 0 && heap.GenerationInfo.Length > 3
            ? $"{MiB(heap.GenerationInfo[3].SizeAfterBytes):F1} MiB, ebből töredezett: {MiB(heap.GenerationInfo[3].FragmentationAfterBytes):F1} MiB"
            : "nincs adat";
        MemoryText.Text =
            $"Teljes munkakészlet: {MiB(memory.WorkingSet):F1} MiB   •   Privát munkakészlet: {privateRam}\n" +
            $"Privát lekötés: {MiB(memory.PrivateCommit):F1} MiB   •   .NET becslés most: {MiB(GC.GetTotalMemory(false)):F1} MiB\n" +
            $"Utolsó GC után: {MiB(heap.TotalCommittedBytes):F1} MiB lekötve   •   Gen 2 GC: {GC.CollectionCount(2)}\n" +
            $"Halom: {MiB(heap.HeapSizeBytes):F1} MiB, ebből töredezett: {MiB(heap.FragmentedBytes):F1} MiB\n" +
            $"Nagy objektumok (LOH): {loh}\n" +
            $"Átmeneti puffer: {MiB(MemoryFrameProvider.BufferBytes):F1} MiB   •   Aktív segédlejátszó: {MemoryFrameProvider.ActiveDecoders}\n" +
            $"Háttérréteg képei: {MainWindow.LiveImages}   •   Nyitott cache-olvasók: {_cache?.Stats.ActiveLeases ?? 0}";
        _last=now;_cpu=cpu;_previous=io;
        if(_cache!=null)
        {
            var c=_cache.Stats;
            double hit=c.Hits+c.Misses==0?0:100d*c.Hits/(c.Hits+c.Misses);
            CacheText.Text=$"Használat: {MiB(c.ResidentBytes):F1} / {MiB(c.LimitBytes):F0} MiB | Betöltés alatt: {MiB(c.ReservedBytes):F1} MiB\n" +
                $"Ebből olvasóra váró törölt adat: {MiB(c.RetiredBytes):F1} MiB\n" +
                $"Elemei: {c.Entries} | Cache-találatok: {c.Hits}, hiányok: {c.Misses} ({hit:F1}%)\n" +
                $"Cache-be olvasva: {MiB(c.DiskBytes):F1} MiB | Közvetlen megnyitások: {c.Bypasses}";
            CacheProgress.Value=c.LimitBytes==0?0:Math.Clamp(100d*c.ResidentBytes/c.LimitBytes,0,100);
        }
        SnapshotText.Text=$"Memóriából kinyert képkockák: {StorageDiagnostics.MemoryFrames}\n"+
            $"Kompatibilitási PNG-k: {StorageDiagnostics.SnapshotCount} ({MiB(StorageDiagnostics.SnapshotBytes):F1} MiB sikeresen beolvasott PNG)\n"+
            $"Újrapróbálva: {StorageDiagnostics.Retried}   •   Ebből sikeres: {StorageDiagnostics.Recovered}   •   Megszakítva: {StorageDiagnostics.Cancelled}\n"+
            $"Sikertelen képkockakérések: {StorageDiagnostics.FailedFrames}\n"+
            $"Foglalt: {N(FrameFailure.Busy)}   •   Időtúllépés: {N(FrameFailure.Timeout)}   •   Videó vége: {N(FrameFailure.Ended)}\n"+
            $"Kimenet: {N(FrameFailure.Output)}   •   Méret: {N(FrameFailure.Size)}   •   Dekóder: {N(FrameFailure.Decoder)}   •   Indítás: {N(FrameFailure.Play)}\n"+
            $"PNG: {N(FrameFailure.Png)}   •   Egyéb: {N(FrameFailure.Unexpected)}\n"+
            $"Utolsó hiba: {StorageDiagnostics.LastFailure}";
        static long N(FrameFailure reason) => StorageDiagnostics.Count(reason);
    }
    private void ClearCache_Click(object? sender,RoutedEventArgs e) { _cache?.Clear(); Refresh(); }
}
