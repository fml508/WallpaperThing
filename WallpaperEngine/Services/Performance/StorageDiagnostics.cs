using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

namespace WallpaperEngine.Services.Performance;

public readonly record struct IoTotals(ulong Read, ulong Written);
public static class StorageDiagnostics
{
    private static long _pngBytes, _pngCount, _memoryFrames, _failedFrames;
    public static long SnapshotBytes => Interlocked.Read(ref _pngBytes);
    public static long SnapshotCount => Interlocked.Read(ref _pngCount);
    public static long MemoryFrames => Interlocked.Read(ref _memoryFrames);
    public static long FailedFrames => Interlocked.Read(ref _failedFrames);
    public static void Png(long bytes) { Interlocked.Add(ref _pngBytes,bytes); Interlocked.Increment(ref _pngCount); }
    public static void MemoryFrame() => Interlocked.Increment(ref _memoryFrames);
    public static void FailedFrame() => Interlocked.Increment(ref _failedFrames);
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
