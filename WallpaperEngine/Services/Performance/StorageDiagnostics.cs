using System;
using System.Diagnostics;
using WallpaperEngine.Services.Rendering;
using System.Runtime.InteropServices;
using System.Threading;

namespace WallpaperEngine.Services.Performance;

public readonly record struct IoTotals(ulong Read, ulong Written);
public static class StorageDiagnostics
{
    private static long _prepared, _prepareMiss;
    public static long Prepared => Interlocked.Read(ref _prepared);
    public static long PrepareMiss => Interlocked.Read(ref _prepareMiss);
    public static void IncomingPrepared(bool ok)
    {
        if (ok) Interlocked.Increment(ref _prepared);
        else Interlocked.Increment(ref _prepareMiss);
    }
    private static long _pngBytes, _pngCount, _memoryFrames, _failedFrames;
    public static long SnapshotBytes => Interlocked.Read(ref _pngBytes);
    public static long SnapshotCount => Interlocked.Read(ref _pngCount);
    public static long MemoryFrames => Interlocked.Read(ref _memoryFrames);
    public static long FailedFrames => Interlocked.Read(ref _failedFrames);
    public static void Png(long bytes) { Interlocked.Add(ref _pngBytes,bytes); Interlocked.Increment(ref _pngCount); }
    public static void MemoryFrame() => Interlocked.Increment(ref _memoryFrames);
    private static readonly long[] Failures = new long[Enum.GetValues<FrameFailure>().Length];
    private static long _retried, _recovered, _cancelled;
    private static string _lastFailure = "—";
    public static string LastFailure => Volatile.Read(ref _lastFailure);
    public static long Retried => Interlocked.Read(ref _retried);
    public static long Recovered => Interlocked.Read(ref _recovered);
    public static long Cancelled => Interlocked.Read(ref _cancelled);
    public static void CancelFrame() => Interlocked.Increment(ref _cancelled);
    public static void Retry(bool recovered)
    {
        Interlocked.Increment(ref _retried);
        if (recovered) Interlocked.Increment(ref _recovered);
    }
    public static long Count(FrameFailure reason) => Interlocked.Read(ref Failures[(int)reason]);
    public static void FailedFrame(FrameFailure reason, string details)
    {
        Interlocked.Increment(ref Failures[(int)reason]);
        Interlocked.Increment(ref _failedFrames);
        Volatile.Write(ref _lastFailure, $"{DateTime.Now:HH:mm:ss} · {reason} · {details}");
    }

    // PROCESS_MEMORY_COUNTERS_EX2. Older kernels may reject the size or return
    // only the previous layout, so do not substitute commit for resident bytes.
    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryCounters
    {
        public uint Size, PageFaultCount;
        public nuint PeakWorkingSet, WorkingSet, PeakPaged, Paged, PeakNonPaged, NonPaged;
        public nuint PageFile, PeakPageFile, PrivateUsage, PrivateWorkingSet;
        public ulong SharedCommit;
    }
    [DllImport("kernel32.dll", ExactSpelling=true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool K32GetProcessMemoryInfo(IntPtr process, ref MemoryCounters counters, uint size);

    public static (long WorkingSet, long PrivateCommit, long? PrivateWorkingSet) Memory(Process process)
    {
        if (OperatingSystem.IsWindowsVersionAtLeast(10,0,19045))
        {
            var c = new MemoryCounters { Size = (uint)Marshal.SizeOf<MemoryCounters>(), PrivateWorkingSet = nuint.MaxValue };
            if (K32GetProcessMemoryInfo(process.Handle, ref c, c.Size) &&
                c.Size == Marshal.SizeOf<MemoryCounters>() && c.WorkingSet > 0 && c.PrivateUsage > 0)
                return ((long)c.WorkingSet, (long)c.PrivateUsage,
                    c.PrivateWorkingSet > 0 && c.PrivateWorkingSet <= c.WorkingSet ? (long)c.PrivateWorkingSet : null);
        }
        return (process.WorkingSet64, process.PrivateMemorySize64, null);
    }
    public static IoTotals? ProcessIo(Process process)
    {
        if (!OperatingSystem.IsWindows()) return null;
        return GetProcessIoCounters(process.Handle,out var c) ? new(c.ReadTransferCount,c.WriteTransferCount) : null;
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct IoCounters
    {
        public ulong ReadOperationCount,WriteOperationCount,OtherOperationCount,ReadTransferCount,WriteTransferCount,OtherTransferCount;
    }
    [DllImport("kernel32.dll",SetLastError=true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetProcessIoCounters(IntPtr process,out IoCounters counters);
}
