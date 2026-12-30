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
