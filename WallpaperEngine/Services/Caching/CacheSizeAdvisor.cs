using System;
using System.IO;
using System.Threading;
using System.Linq;
using System.Runtime.InteropServices;

namespace WallpaperEngine.Services.Caching;

public enum SnapshotMode { Memory, Compatibility, Disabled }
public readonly record struct CacheAdvice(int MediaCount, long MediaBytes, int RecommendedMiB, long AvailableBytes);

public static class CacheSizeAdvisor
{
    public const long MiB = 1024L * 1024;
    public static int ClampLimit(int value) => Math.Clamp(value, 128, 8192);
    public static int Recommend(long mediaBytes, long availableBytes)
    {
        if (mediaBytes <= 0 || availableBytes < 512 * MiB) return 0;
        // Never recommend more than 25% of currently available RAM and cap at 8 GiB.
        long budget = Math.Min(8192, availableBytes / (4 * MiB));
        var tiers = new[] { 128, 256, 512, 1024, 2048, 4096, 8192 };
        int max = tiers.LastOrDefault(x => x <= budget);
        if (max == 0) return 0;
        double target = mediaBytes / (double)MiB * 1.10;
        // Preserve the usual tier when possible. Between tiers, avoid evicting
        // a few files on every loop when the complete folder fits the budget.
        if (mediaBytes > max * MiB && mediaBytes <= budget * MiB)
            return (int)Math.Min(budget, Math.Ceiling(target / 64) * 64);
        return tiers.FirstOrDefault(x => x >= target && x <= max, max);
    }
    public static CacheAdvice Scan(string folder, Func<string, bool> isMedia, CancellationToken token = default)
    {
        int count = 0; long bytes = 0;
        token.ThrowIfCancellationRequested();
        // EnumerateFiles populates FileInfo.Length from the directory listing on Windows.
        foreach (var file in new DirectoryInfo(folder).EnumerateFiles())
        {
            token.ThrowIfCancellationRequested();
            if (!isMedia(file.FullName)) continue;
            try { bytes = checked(bytes + file.Length); count++; }
            catch (FileNotFoundException) { }
        }
        long available = AvailableBytes();
        return new(count, bytes, Recommend(bytes, available), available);
    }
    public static long AvailableBytes()
    {
        if (OperatingSystem.IsWindows())
        {
            var state = new MemoryStatus { Length = (uint)Marshal.SizeOf<MemoryStatus>() };
            if (GlobalMemoryStatusEx(ref state)) return (long)Math.Min(state.AvailablePhysical, (ulong)long.MaxValue);
        }
        var gc = GC.GetGCMemoryInfo();
        return Math.Max(0, gc.TotalAvailableMemoryBytes - gc.MemoryLoadBytes);
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryStatus
    {
        public uint Length, MemoryLoad;
        public ulong TotalPhysical, AvailablePhysical, TotalPageFile, AvailablePageFile,
            TotalVirtual, AvailableVirtual, AvailableExtendedVirtual;
    }
    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GlobalMemoryStatusEx(ref MemoryStatus status);
}
