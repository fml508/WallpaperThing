using System.Diagnostics;
using WallpaperEngine.Services.Caching;

// Isolated workload, no forced collections or working set trimming.
const long MiB=1048576;
using var proc=Process.GetCurrentProcess();
var cache=new MediaRamCache(()=>8L*1024*MiB);
cache.Configure(true,1024);
var folder=Directory.CreateTempSubdirectory("WallpaperThing-retention-");
void Report(string label)
{
    proc.Refresh();
    Console.WriteLine($"{label}: managed={GC.GetTotalMemory(false)/(double)MiB:F1}, RSS={proc.WorkingSet64/(double)MiB:F1}, private={proc.PrivateMemorySize64/(double)MiB:F1}, cache={cache.Stats.ResidentBytes/MiB} MiB");
}
try
{
    var files=new List<string>();
    for(int i=0;i<23;i++)
    {
        string path=Path.Combine(folder.FullName,i+".bin");
        using var f=File.Create(path);
        f.SetLength((i==22 ? 37 : 22)*MiB);
        files.Add(path);
    }
    Report("before");
    for(int cycle=1;cycle<=3;cycle++)
    {
        long allocated = GC.GetAllocatedBytesForCurrentThread();
        foreach(string file in files)
        {
            using var reader=cache.TryOpen(file, default) ?? throw new Exception("Cache bypass");
            reader.Seek(-1,SeekOrigin.End);
            if(reader.ReadByte()!=0 || reader.ReadByte()!=-1) throw new Exception("Incorrect stream");
        }
        if(cache.Stats.ResidentBytes!=521*MiB) throw new Exception("Wrong cache size");
        long delta = GC.GetAllocatedBytesForCurrentThread()-allocated;
        if(delta>8*MiB) throw new Exception($"Large managed cache allocation: {delta} bytes");
        Report($"cycle {cycle} full");
        long beforeClear = proc.PrivateMemorySize64;
        cache.Clear();
        if(cache.Stats.ResidentBytes!=0 || cache.Stats.ActiveLeases!=0) throw new Exception("Cache not empty");
        Report($"cycle {cycle} cleared");
        if (OperatingSystem.IsWindows() && beforeClear - proc.PrivateMemorySize64 < 457 * MiB)
            throw new Exception("Private commit did not drop by at least 457 MiB after releasing 521 MiB.");
    }
}
finally { cache.Clear(); folder.Delete(true); }

// Equal-length playback loops, with completed lookahead between steps.
// Measures cache fills only. Direct decoder reads depend on actual media.
var cycleFolder = Directory.CreateTempSubdirectory("WallpaperThing-loop-");
try
{
    int[] lengths = {5102464,3267591,645981,250037,3168919,11578173,67000979,
        28000497,26665392,40243130,3607822,28920684,4722697,5449918,69297955,
        5408532,60787014,96217210,26987199,9337696,19034093,25742760};
    string[] paths = lengths.Select((n,i) =>
    {
        string path=Path.Combine(cycleFolder.FullName,i+".bin");
        using var output=File.Create(path);
        output.SetLength(n);
        return path;
    }).ToArray();
    foreach (var (planned,limit) in new[]{(false,256),(true,256),(true,576)})
    {
        var test=new MediaRamCache(()=>8L*1024*MiB);
        test.Configure(true,limit);
        if(planned) test.SetPlan(MediaRamCache.Plan(paths.Select(x=>new FileInfo(x)),limit*MiB,default));
        long first=0;
        for(int pass=0;pass<5;pass++)
        {
            for(int i=0;i<paths.Length;i++)
            {
                using var reader=test.TryOpen(paths[i],default);
                if (reader!=null && reader.Length!=lengths[i]) throw new Exception("Size mismatch");
                if (planned)
                {
                    test.Preload(paths,i+1,1);
                    if(!SpinWait.SpinUntil(()=>!test.Warming,30000)) throw new TimeoutException();
                }
            }
            if(pass==0) first=test.Stats.DiskBytes;
        }
        var totals=test.Stats;
        Console.WriteLine($"planned={planned}, limit={limit}, first={first/(double)MiB:F2} MiB, five loops={totals.DiskBytes/(double)MiB:F2} MiB, entries={totals.Entries}, bypasses={totals.Bypasses}");
        test.Clear();
        if (planned && (totals.DiskBytes!=first || totals.ResidentBytes>limit*MiB ||
            totals.Entries==0 || (limit==576 && totals.Entries!=paths.Length)))
            throw new Exception("Unexpected cache churn");
    }
}
finally { cycleFolder.Delete(true); }
