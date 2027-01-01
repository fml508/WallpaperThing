using WallpaperEngine.Services.Caching;
int count=0;
void Check(bool ok,string message)
{
    if(!ok) throw new Exception("FAIL: "+message);
    Console.WriteLine("PASS: "+message); count++;
}
const long MiB=CacheSizeAdvisor.MiB;
Check(CacheSizeAdvisor.Recommend(546_164_473,8*1024*MiB)==576,"521 MiB library gets 576 MiB with headroom");
Check(CacheSizeAdvisor.Recommend(546_164_473,2*1024*MiB)==512,"recommendation respects available RAM");
Check(CacheSizeAdvisor.Recommend(100*MiB,400*MiB)==0,"low RAM recommendation disabled");
Check(CacheSizeAdvisor.ClampLimit(-1)==128 && CacheSizeAdvisor.ClampLimit(90000)==8192,"manual limit boundaries");
var folder=Path.Combine(Path.GetTempPath(),"WallpaperThingCacheTest-"+Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(folder);
try
{
    var a=Path.Combine(folder,"a.mp4");var b=Path.Combine(folder,"b.png");
    File.WriteAllBytes(a,new byte[]{1,2,3,4});File.WriteAllBytes(b,new byte[]{5,6});
    File.WriteAllText(a+".source.json","{}");
    var advice=CacheSizeAdvisor.Scan(folder,p=>p.EndsWith(".mp4")||p.EndsWith(".png"));
    Check(advice.MediaCount==2 && advice.MediaBytes==6,"scan excludes sidecar metadata");
    long avail=8*1024*MiB;
    var cache=new MediaRamCache(()=>avail);
    Check(cache.TryOpen(a,CancellationToken.None)==null,"cache defaults disabled");
    cache.Configure(true,128);
    using var first=cache.TryOpen(a,CancellationToken.None)!;
    Check(first.ReadByte()==1 && cache.Stats.DiskBytes==4 && cache.Stats.ResidentBytes==4,"miss loads compressed bytes");
    using var second=cache.TryOpen(a,CancellationToken.None)!;
    Check(second.ReadByte()==1 && first.Position==1 && cache.Stats.Hits==1 && cache.Stats.DiskBytes==4,"hit has independent seek position and no cache reload");
    Check(second.CanWrite==false,"cache bytes read-only");
    File.WriteAllBytes(a,new byte[]{9,8,7});
    using(var changed=cache.TryOpen(a,CancellationToken.None)!)
        Check(changed.ReadByte()==9 && cache.Stats.ResidentBytes==7,"changed file invalidates old entry while lease active");
    cache.Adjust(50,true);
    Check(cache.Stats.LimitBytes==64*MiB && cache.ConfiguredBytes==128*MiB,"temporary cap preserves configured budget");
    cache.Adjust(100,false);
    Check(cache.Stats.LimitBytes==128*MiB,"restore configured budget");
    Check(first.ReadByte()==2,"retired lease remains valid");
    cache.Clear();
    Check(cache.Stats.Entries==0 && cache.Stats.ResidentBytes==4,"clear retires active entries without freeing leased bytes");
    first.Dispose();second.Dispose();
    Check(cache.Stats.ResidentBytes==0,"last lease release frees retired entry");
    using(var v=cache.TryOpen(b,CancellationToken.None)) Check(v!=null,"second file cached");
    avail=100*MiB;
    cache.TrimForPressure();
    Check(cache.Stats.Entries==0 && cache.Stats.ResidentBytes==0,"memory pressure trims unleased cache");
    Check(cache.TryOpen(b,CancellationToken.None)==null,"low memory bypasses cache");
    avail=8*1024*MiB;
    var huge=Path.Combine(folder,"huge.mp4");
    using(var fs=File.Create(huge)) fs.SetLength(129*MiB);
    long read=cache.Stats.DiskBytes;
    Check(cache.TryOpen(huge,CancellationToken.None)==null && cache.Stats.DiskBytes==read,"oversize file bypass without read");
    using(var cts=new CancellationTokenSource())
    {
        cts.Cancel();
        try { cache.TryOpen(b,cts.Token); throw new Exception("Expected cancellation"); }
        catch(OperationCanceledException) { Check(true,"cancelled load does not enter cache"); }
    }
    cache.Configure(false,128);
    Check(cache.Stats.LimitBytes==0 && cache.TryOpen(b,CancellationToken.None)==null,"disable restores direct playback");
    cache.Configure(true,128);
    cache.Clear();
    var before = cache.Stats.DiskBytes;
    Parallel.For(0, 1000, i =>
    {
        using var v = cache.TryOpen(b, default) ?? throw new Exception("missing shared file");
        if (v.ReadByte()!=5 || v.Position!=1) throw new Exception("stream position shared");
        v.Dispose(); // Double disposal must release exactly once.
    });
    Check(cache.Stats.ActiveLeases==0 && cache.Stats.DiskBytes==before+2, "1000 concurrent readers share one load and balance releases");
    using (var pending = cache.TryOpen(b,default)!)
    {
        cache.Configure(false,128);
        Check(cache.Stats.ActiveLeases==1 && cache.Stats.Entries==0 && pending.ReadByte()==5, "disable keeps active stream readable");
    }
    Check(cache.Stats.ActiveLeases==0 && cache.Stats.ResidentBytes==0, "last retired lease releases bytes on disable");
    try { CacheSizeAdvisor.Scan(folder,_=>true,new CancellationToken(true)); throw new Exception("missing cancellation"); }
    catch(OperationCanceledException) { Check(true,"cancelled folder scan stops before enumeration"); }
    Check(CacheSizeAdvisor.Recommend(521*MiB,4075*MiB)==576,"between-tier recommendation fits library and RAM budget");
    Check(CacheSizeAdvisor.Recommend(521*MiB,2092*MiB)==523,"strict RAM ceiling between tiers");
    Check(CacheSizeAdvisor.Recommend(long.MaxValue,16384*MiB)==4096,"huge libraries stay within budget");
    cache.Configure(true,128);
    var pattern=new byte[131079];
    new Random(12).NextBytes(pattern);
    File.WriteAllBytes(a,pattern);
    var lease=cache.TryOpen(a,default)!;
    byte[] copy=new byte[pattern.Length];
    lease.ReadExactly(copy);
    Check(copy.SequenceEqual(pattern) && lease.ReadByte()==-1,"native stream crosses chunk boundaries with an exact tail");
    lease.Seek(-3,SeekOrigin.End);
    cache.Clear();
    Check(cache.Stats.RetiredBytes==pattern.Length && lease.ReadByte()==pattern[^3],"retired native bytes stay readable");
    try { lease.WriteByte(111); throw new Exception("write accepted"); }
    catch(NotSupportedException) { Check(true,"native reader rejects writes"); }
    Parallel.For(0,100,_=>lease.Dispose());
    Check(cache.Stats.RetiredBytes==0 && cache.Stats.ActiveLeases==0 && cache.Stats.ResidentBytes==0,"parallel disposal releases once");
    try { lease.ReadByte(); throw new Exception("disposed stream read"); }
    catch(ObjectDisposedException) { Check(true,"disposed reader cannot access freed memory"); }
    using (var keep=cache.TryOpen(a,default)!)
    {
        avail=100*MiB;
        cache.TrimForPressure();
        Check(keep.ReadByte()==pattern[0],"memory pressure preserves active read");
        avail=8192*MiB;
    }
    cache.Clear();
    var large=Path.Combine(folder,"large.mp4");
    using (var file=File.Create(large)) file.SetLength(9*MiB);
    var paths=new[]{large,a,b};
    var small=MediaRamCache.Plan(paths.Select(x=>new FileInfo(x)),pattern.Length+2,default);
    Check(small.SetEquals(new[]{a,b}),"a partial cache keeps smaller files");
    Check(small.SetEquals(MediaRamCache.Plan(paths.Reverse().Select(x=>new FileInfo(x)),pattern.Length+2,default)),
        "selection is independent of playback order");
    cache.SetPlan(small);
    long baselineBytes=cache.Stats.DiskBytes;
    for(int loop=0;loop<5;loop++)
        foreach(string path in paths)
        {
            using var stream=cache.TryOpen(path,default);
            if ((path==large)!=(stream==null)) throw new Exception("unexpected admission");
        }
    Check(cache.Stats.DiskBytes-baselineBytes==pattern.Length+2,"five loops read each admitted file just once");
    cache.SetPlan(MediaRamCache.Plan(paths.Select(x=>new FileInfo(x)),128*MiB,default));
    baselineBytes=cache.Stats.DiskBytes;
    Check(cache.TryOpen(large,default)==null && cache.Stats.DiskBytes==baselineBytes,"cold large file goes directly to playback");
    long hits=cache.Stats.Hits, misses=cache.Stats.Misses;
    cache.Preload(paths,0,1);
    void Drain() { if (!SpinWait.SpinUntil(()=>!cache.Warming,10000)) throw new TimeoutException(); }
    Drain();
    Check(cache.Stats.DiskBytes-baselineBytes==9*MiB && cache.Preloaded==1 && cache.Stats.Hits==hits && cache.Stats.Misses==misses,
        "preload reads once without changing demand counters");
    using (var active=cache.TryOpen(large,default)!)
    {
        cache.SetPlan(small);
        Check(cache.Stats.RetiredBytes==9*MiB && active.ReadByte()==0,"replan preserves active reader");
    }
    Check(cache.Stats.RetiredBytes==0,"replan releases after last reader");
    cache.SetPlan(new HashSet<string>(paths));
    for (int i=0;i<20;i++) { cache.Preload(paths,0,3); cache.Clear(); }
    Drain();
    Check(cache.Stats is { ReservedBytes:0, ResidentBytes:0, ActiveLeases:0, Entries:0 },
        "clear invalidates both queued and active preloads");
    avail=100*MiB;
    cache.Preload(paths,0,3);
    Drain();
    Check(cache.Stats.ResidentBytes==0,"preload respects low memory");
    avail=8192*MiB;
    cache.Preload(paths,0,3);
    cache.Configure(false,0);
    Drain();
    Check(cache.Stats.ResidentBytes==0 && cache.Stats.ReservedBytes==0,"disable cancels preload");
    foreach (var (policy, minutes) in new[] {
        (CacheRetention.Automatic,5), (CacheRetention.OneMinute,1), (CacheRetention.FiveMinutes,5),
        (CacheRetention.FifteenMinutes,15), (CacheRetention.ThirtyMinutes,30) })
    {
        var clock = new StopPolicy();
        long due = 990 + minutes * 60000L;
        Check(!clock.Update(true,false,policy,990) && !clock.Update(true,false,policy,due-1) &&
            clock.Update(true,false,policy,due) && !clock.Update(true,true,policy,due+1),
            "one clear at deadline " + policy);
    }
    cache.Configure(true,128);
    cache.SetPlan(new HashSet<string>(paths));
    void Stop(long now, CacheRetention policy = CacheRetention.Automatic, bool hard = false) =>
        cache.UpdatePlayback(true,hard,policy,now);
    void Resume(long now) => cache.UpdatePlayback(false,false,CacheRetention.Automatic,now);
    cache.Preload(paths,0,3);
    Drain();
    var filled = cache.Stats;
    Stop(0);
    Stop(299999);
    Check(filled.Entries==3 && cache.Stats==filled && cache.PlaybackStatus.DueAt==300000,
        "automatic keeps cache through a short stop");
    Resume(299999);
    using (var again=cache.TryOpen(a,default))
        Check(again!=null && cache.Stats.DiskBytes==filled.DiskBytes,"resume hits retained bytes");
    Stop(300001);
    Check(cache.PlaybackStatus.DueAt==600001 && cache.Stats.Entries==3,"resume discards old deadline");
    Stop(360001,CacheRetention.OneMinute);
    Check(cache.Stats.ResidentBytes==0 && cache.PlaybackStatus.Cleared,"shorter policy immediately uses elapsed time");
    cache.Preload(paths,0,3);
    Drain();
    Check(cache.TryOpen(a,default)==null && cache.Stats.ResidentBytes==0 &&
        cache.Stats.DiskBytes==filled.DiskBytes, "stopped cache rejects demand and preload");
    Resume(370000);
    using (var stillOpen=cache.TryOpen(a,default)!)
    {
        cache.UpdatePlayback(false,true,CacheRetention.Immediate,370001);
        Check(cache.Stats.Entries==1 && !cache.PlaybackStatus.Stopped,"one active monitor protects the shared cache");
        Stop(370002,CacheRetention.Keep);
        Stop(99999999,CacheRetention.Keep);
        Check(cache.Stats.Entries==1 && cache.PlaybackStatus.DueAt==null,"keep has no idle deadline");
        Stop(100000000,CacheRetention.Keep,true);
        Check(cache.Stats.Entries==0 && cache.Stats.RetiredBytes==pattern.Length && stillOpen.ReadByte()==pattern[0],
            "hard override during a soft stop defers leased memory");
    }
    Check(cache.Stats.ResidentBytes==0,"hard stop releases on final close");
    Resume(100000010);
    using (cache.TryOpen(b,default)) { }
    Stop(100000011,CacheRetention.Immediate);
    Check(cache.Stats.ResidentBytes==0,"immediate setting has no grace period");
    for (int i=0;i<100;i++)
    {
        Resume(100000020+i*2);
        cache.Preload(paths,0,3);
        Stop(100000021+i*2);
    }
    Drain();
    long stable=cache.Stats.DiskBytes;
    cache.Preload(paths,0,3);
    Drain();
    Check(cache.Stats.DiskBytes==stable && cache.Stats.ReservedBytes==0 && !cache.Warming,
        "100 rapid switches drain pending and active loads");
    Resume(100001000);
    cache.Clear();
    cache.Preload(paths,0,3);
    Drain();
    using(var playing = cache.TryOpen(large,default)!)
    {
        avail=900*MiB;
        Check(cache.TrimForPressure() && cache.PlaybackStatus.UnderPressure &&
            cache.Stats.Entries==1 && playing.ReadByte()==0, "moderate pressure reclaims only idle bytes");
        avail=1100*MiB;
        Check(!cache.TrimForPressure() && cache.TryOpen(b,default)==null,"no refill near threshold");
        avail=400*MiB;
        Stop(100001020,CacheRetention.Keep);
        Check(cache.TrimForPressure() && cache.Stats.RetiredBytes==9*MiB && playing.ReadByte()==0,
            "critical pressure overrides keep without invalidating readers");
    }
    avail=2*1024*MiB;
    cache.TrimForPressure();
    Check(!cache.PlaybackStatus.UnderPressure && cache.Stats.ResidentBytes==0, "pressure recovery never refills a stopped cache");
    Resume(100001030);
    cache.Preload(paths,0,3);
    Drain();
    Check(cache.Stats.Entries==3 && cache.Stats.ActiveLeases==0,"preload works after pressure recovery and resume");
    cache.Clear();
    Console.WriteLine($"{count} checks passed.");
}
finally { Directory.Delete(folder,true); }
