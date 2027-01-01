using System;
using System.Diagnostics;
using WallpaperEngine.Services.Caching;
using WallpaperEngine.Services.Performance;
using WallpaperEngine.Services.Rendering;
using WallpaperEngine.Views;

namespace WallpaperEngine.Services.Panels;

internal sealed class Metrics
{
    public bool CanClear { get; set; }
    public bool Visible { get; set; }
    public double Progress { get; set; }
    public string Overview { get; set; } = "";
    public string SimpleCache { get; set; } = "";
    public string SimpleFrames { get; set; } = "";
    public string RetentionText { get; set; } = "";
    public string DecoderText { get; set; } = "";
    public string GpuText { get; set; } = "";
    public string ProcessText { get; set; } = "";
    public string MemoryText { get; set; } = "";
    public string CacheText { get; set; } = "";
    public string SnapshotText { get; set; } = "";
}

internal sealed class PlayerMetrics(MediaRamCache cache) : IDisposable
{
    private readonly Process proc=Process.GetCurrentProcess();
    private readonly MediaRamCache _cache=cache;
    private readonly GpuMeter _gpu=new();
    private IoTotals? _previous;
    private long _last;
    private TimeSpan _cpu;
    public void Dispose() { proc.Dispose(); _gpu.Dispose(); }
    private static double MiB(long bytes)=>bytes/1048576d;
    internal Metrics Capture(bool details, bool english=false)
    {
        var data=new Metrics();
        proc.Refresh();
        long now=Environment.TickCount64;
        double seconds=Math.Max(.001,(now-_last)/1000d);
        var cpu=proc.TotalProcessorTime;
        var io=StorageDiagnostics.ProcessIo(proc);
        string usage=_last==0?"—":$"{Math.Clamp((cpu-_cpu).TotalSeconds/seconds/Environment.ProcessorCount*100,0,100):F1}%";
        var memory = StorageDiagnostics.Memory(proc);
        data.Overview = $"Processzorhasználat: {usage}\nLejátszó RAM (munkakészlet): {MiB(memory.WorkingSet):N0} MiB (a gyorsítótárral együtt)";
        long ok = StorageDiagnostics.MemoryFrames + StorageDiagnostics.SnapshotCount;
        long missed = StorageDiagnostics.FailedFrames;
        data.SimpleFrames = ok + missed == 0 ? "Még nem volt videós képkockakérés." :
            $"{ok} sikeres képkocka • {missed} sikertelen kérés az indítás óta." +
            (missed > 0 ? "\nHa gyakran kimarad az áttűnés, próbálj kisebb felbontást vagy kompatibilitási módot." : "");
        if(_cache!=null)
        {
            var c=_cache.Stats;
            data.SimpleCache = c.LimitBytes == 0 ? "Kikapcsolva. A fájlok közvetlenül nyílnak meg." :
                $"{c.Entries} háttér a memóriában • {MiB(c.ResidentBytes):N0} / {MiB(c.LimitBytes):N0} MiB";
            data.CanClear = c.Entries > 0 || c.ReservedBytes > 0;
            data.Visible = c.LimitBytes > 0;
            var status = _cache.PlaybackStatus;
            data.RetentionText = status.UnderPressure ? "Kevés a szabad memória. Az új fájlok betöltése a tárba szünetel." :
                !status.Stopped ? "A háttér aktív vagy szünetel." :
                c.RetiredBytes > 0 ? "A tár ürítése az utolsó olvasó bezárásakor fejeződik be." :
                c.Entries == 0 ? "A háttér leállt. A tár üres." :
                status.DueAt is long due ? $"A háttér leállt. Ürítésig még {TimeSpan.FromMilliseconds(Math.Max(0,due-now)):mm\\:ss}." :
                "A háttér leállt. A fájlok a memóriában maradnak.";
            data.Progress=c.LimitBytes==0?0:Math.Clamp(100d*c.ResidentBytes/c.LimitBytes,0,100);
        }
        if (english)
        {
            data.Overview=$"Player CPU: {usage} • RAM including cache: {MiB(memory.WorkingSet):N0} MiB";
            data.SimpleFrames=$"Captured: {ok} • Failed: {missed}";
            if (_cache!=null)
            {
                var stats=_cache.Stats;
                data.SimpleCache=stats.LimitBytes==0?"Off. Files open directly.":
                    $"{stats.Entries} cached • {MiB(stats.ResidentBytes):N0} / {MiB(stats.LimitBytes):N0} MiB";
                var state=_cache.PlaybackStatus;
                data.RetentionText=state.UnderPressure?"Low memory. Cache loading suspended.":
                    !state.Stopped?"Playing or paused.":stats.RetiredBytes>0?"Waiting for readers to close.":
                    stats.Entries==0?"Stopped. Cache empty.":state.DueAt is long deadline?
                    $"Stopped. Clearing in {Math.Max(0,deadline-now)/1000} s.":"Stopped. Keeping cached files.";
            }
        }
        if (!details)
        {
            _last=now; _cpu=cpu; _previous=io;
            return data;
        }
        data.DecoderText = $"Kért videómód: {VideoDecoder.Label(VideoDecoder.Requested)}\nUtolsó VLC hardveres jelzés: {VideoDecoder.Last} • Összesen: {VideoDecoder.HardwareReports}\nSzoftveres újrapróbálkozások: {VideoDecoder.SoftwareRetries}";
        data.GpuText = _gpu.Poll().ToString();
        string rate=io is {} current && _previous is {} old && current.Read>=old.Read && current.Written>=old.Written
            ? $"Olvasás: {(current.Read-old.Read)/1048576d/seconds:F2} MiB/s | Írás: {(current.Written-old.Written)/1048576d/seconds:F2} MiB/s"
            : "Olvasás/írás: —";
        string totals=io is {} count?$"Folyamat összesen: {count.Read/1048576d:F1} MiB olvasás, {count.Written/1048576d:F1} MiB írás":"Folyamat I/O nem érhető el";
        data.ProcessText=$"CPU: {usage}\n{rate}\n{totals}";
        var heap = GC.GetGCMemoryInfo();
        string privateRam = memory.PrivateWorkingSet is long value ? $"{MiB(value):F1} MiB" : "nem elérhető";
        string loh = heap.Index > 0 && heap.GenerationInfo.Length > 3
            ? $"{MiB(heap.GenerationInfo[3].SizeAfterBytes):F1} MiB, ebből töredezett: {MiB(heap.GenerationInfo[3].FragmentationAfterBytes):F1} MiB"
            : "nincs adat";
        data.MemoryText =
            $"Teljes munkakészlet: {MiB(memory.WorkingSet):F1} MiB   •   Privát munkakészlet: {privateRam}\n" +
            $"Privát lekötés: {MiB(memory.PrivateCommit):F1} MiB   •   .NET becslés most: {MiB(GC.GetTotalMemory(false)):F1} MiB\n" +
            $"Utolsó GC után: {MiB(heap.TotalCommittedBytes):F1} MiB lekötve   •   Gen 2 GC: {GC.CollectionCount(2)}\n" +
            $"Halom: {MiB(heap.HeapSizeBytes):F1} MiB, ebből töredezett: {MiB(heap.FragmentedBytes):F1} MiB\n" +
            $"Nagy objektumok (LOH): {loh}\n" +
            $"Átmeneti puffer: {MiB(MemoryFrameProvider.BufferBytes):F1} MiB   •   Aktív segédlejátszó: {MemoryFrameProvider.ActiveDecoders}\n" +
            $"Háttérréteg képei: {MainWindow.LiveImages}   •   Nyitott cache-olvasók: {_cache?.Stats.ActiveLeases ?? 0}\n" +
            $"Betöltött állóképek: {MainWindow.Decoded}   •   Folyamatban: {MainWindow.ActiveDecodes}   •   Hibák: {MainWindow.DecodeErrors}\n" +
            $"Nyitott Windows-objektumok (handle): {proc.HandleCount}   •   .NET-munkaszálak: {System.Threading.ThreadPool.ThreadCount}";
        _last=now;_cpu=cpu;_previous=io;
        if (_cache != null)
        {
            var c = _cache.Stats;
            double hit=c.Hits+c.Misses==0?0:100d*c.Hits/(c.Hits+c.Misses);
            data.CacheText=$"Használat: {MiB(c.ResidentBytes):F1} / {MiB(c.LimitBytes):F0} MiB | Betöltés alatt: {MiB(c.ReservedBytes):F1} MiB\n" +
                $"Ebből olvasóra váró törölt adat: {MiB(c.RetiredBytes):F1} MiB\n" +
                $"Elemei: {c.Entries} | Találat: {c.Hits}, hiány: {c.Misses} ({hit:F1}%) | Előtöltve: {_cache.Preloaded}\n" +
                $"Cache-be olvasva: {MiB(c.DiskBytes):F1} MiB | Közvetlen megnyitások: {c.Bypasses}";
        }
        data.SnapshotText=$"Indítás előtt előkészített videóképek: {StorageDiagnostics.Prepared} • Sikertelen: {StorageDiagnostics.PrepareMiss}\n"+
            $"Memóriából kinyert képkockák: {StorageDiagnostics.MemoryFrames}\n"+
            $"Kompatibilitási PNG-k: {StorageDiagnostics.SnapshotCount} ({MiB(StorageDiagnostics.SnapshotBytes):F1} MiB sikeresen beolvasott PNG)\n"+
            $"Újrapróbálva: {StorageDiagnostics.Retried}   •   Ebből sikeres: {StorageDiagnostics.Recovered}   •   Megszakítva: {StorageDiagnostics.Cancelled}\n"+
            $"Sikertelen képkockakérések: {StorageDiagnostics.FailedFrames}\n"+
            $"Foglalt: {N(FrameFailure.Busy)}   •   Időtúllépés: {N(FrameFailure.Timeout)}   •   Videó vége: {N(FrameFailure.Ended)}\n"+
            $"Kimenet: {N(FrameFailure.Output)}   •   Méret: {N(FrameFailure.Size)}   •   Dekóder: {N(FrameFailure.Decoder)}   •   Indítás: {N(FrameFailure.Play)}\n"+
            $"PNG: {N(FrameFailure.Png)}   •   Egyéb: {N(FrameFailure.Unexpected)}\n"+
            $"Utolsó hiba: {StorageDiagnostics.LastFailure}";
        if(english)
        {
            data.DecoderText=$"Decoder: {VideoDecoder.Requested} • VLC: {VideoDecoder.Last} • Reports: {VideoDecoder.HardwareReports} • Software retries: {VideoDecoder.SoftwareRetries}";
            data.GpuText=data.GpuText.Replace("GPU videódekódolás (legaktívabb motor)","GPU video decode (busiest engine)").Replace("Saját GPU-memória","Dedicated GPU memory").Replace("Megosztott","Shared");
            data.ProcessText=data.ProcessText.Replace("Olvasás","Read").Replace("Írás","Write").Replace("Folyamat összesen","Process total").Replace("olvasás","read").Replace("írás","written").Replace("Folyamat I/O nem érhető el","Process I/O unavailable");
            data.MemoryText=$"Working set: {MiB(memory.WorkingSet):F1} MiB • Private: {privateRam.Replace("nem elérhető","unavailable")}\n"+
                $"Private commit: {MiB(memory.PrivateCommit):F1} MiB • .NET: {MiB(GC.GetTotalMemory(false)):F1} MiB\n"+
                $"GC committed: {MiB(heap.TotalCommittedBytes):F1} MiB • Gen 2: {GC.CollectionCount(2)}\n"+
                $"Heap: {MiB(heap.HeapSizeBytes):F1} MiB • Fragmentation: {MiB(heap.FragmentedBytes):F1} MiB\n"+
                $"LOH: {loh.Replace("ebből töredezett","fragmented").Replace("nincs adat","unavailable")}\n"+
                $"Frame buffer: {MiB(MemoryFrameProvider.BufferBytes):F1} MiB • Helpers: {MemoryFrameProvider.ActiveDecoders}\n"+
                $"Images: {MainWindow.LiveImages} • Cache readers: {_cache?.Stats.ActiveLeases ?? 0}\n"+
                $"Decoded: {MainWindow.Decoded} • Active: {MainWindow.ActiveDecodes} • Errors: {MainWindow.DecodeErrors}\n"+
                $"Handles: {proc.HandleCount} • .NET pool threads: {System.Threading.ThreadPool.ThreadCount}";
            data.CacheText=data.CacheText.Replace("Használat","Used").Replace("Betöltés alatt","Loading").Replace("Ebből olvasóra váró törölt adat","Retired").Replace("Elemei","Entries").Replace("Találat","Hits").Replace("hiány","misses").Replace("Előtöltve","Preloaded").Replace("Cache-be olvasva","Read into cache").Replace("Közvetlen megnyitások","Direct opens");
            data.SnapshotText=data.SnapshotText.Replace("Indítás előtt előkészített videóképek","Prepared frames").Replace("Sikertelen képkockakérések","Failed requests").Replace("Sikertelen","Failed").Replace("Memóriából kinyert képkockák","Memory frames").Replace("Kompatibilitási PNG-k","Compatibility PNGs").Replace("sikeresen beolvasott PNG","read").Replace("Újrapróbálva","Retries").Replace("Ebből sikeres","Recovered").Replace("Megszakítva","Cancelled").Replace("Foglalt","Busy").Replace("Időtúllépés","Timeout").Replace("Videó vége","End of video").Replace("Kimenet","Output").Replace("Méret","Size").Replace("Dekóder","Decoder").Replace("Indítás","Start").Replace("Egyéb","Other").Replace("Utolsó hiba","Last error");
        }
        return data;
        static long N(FrameFailure reason) => StorageDiagnostics.Count(reason);
    }
}
