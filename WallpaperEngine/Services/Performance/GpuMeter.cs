using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace WallpaperEngine.Services.Performance;

internal readonly record struct GpuSample(double Decode, double Dedicated, double Shared)
{
    internal static GpuSample Missing => new(-1,-1,-1);
    public override string ToString()
    {
        static string Show(double x,string unit) => x < 0 ? "—" : $"{x:N1} {unit}";
        return $"GPU videódekódolás (legaktívabb motor): {Show(Decode,"%")}\n" +
            $"Saját GPU-memória: {Show(Dedicated,"MiB")} • Megosztott: {Show(Shared,"MiB")}";
    }
}

// One query per diagnostics session. English counter names also work on localized Windows.
// Sampling every GPU engine can take time, so never block the playback or UI thread.
internal sealed class GpuMeter : IDisposable
{
    private IntPtr _query, _engine, _dedicated, _shared, _buffer;
    private uint _size;
    private bool _initialized;
    private int _busy, _closed;
    private readonly string _prefix = $"pid_{Environment.ProcessId}_";
    private readonly object _gate = new();
    private GpuSample _latest = GpuSample.Missing;
    [StructLayout(LayoutKind.Explicit, Size=24)]
    private struct Item
    {
        [FieldOffset(0)] public IntPtr Name;
        [FieldOffset(8)] public uint Status;
        [FieldOffset(16)] public double Value;
    }
    [DllImport("pdh.dll")] private static extern uint PdhOpenQueryW(IntPtr source, UIntPtr user, out IntPtr query);
    [DllImport("pdh.dll", CharSet=CharSet.Unicode, ExactSpelling=true)]
    private static extern uint PdhAddEnglishCounterW(IntPtr query,string path,UIntPtr user,out IntPtr counter);
    [DllImport("pdh.dll")] private static extern uint PdhCollectQueryData(IntPtr query);
    [DllImport("pdh.dll")] private static extern uint PdhCloseQuery(IntPtr query);
    [DllImport("pdh.dll")] private static extern uint PdhGetFormattedCounterArrayW(IntPtr counter,uint format,ref uint bytes,out uint count,IntPtr data);

    private IntPtr Add(string path) => PdhAddEnglishCounterW(_query,path,UIntPtr.Zero,out var c)==0 ? c : IntPtr.Zero;
    internal static bool Matches(string? name,string prefix,bool engine) =>
        name != null && name.StartsWith(prefix,StringComparison.OrdinalIgnoreCase) &&
        (!engine || name.Contains("engtype_VideoDecode",StringComparison.OrdinalIgnoreCase));
    private double Read(IntPtr counter,bool engine)
    {
        if (counter==IntPtr.Zero) return -1;
        const uint format=0x200;
        for(int attempt=0;attempt<3;attempt++)
        {
            uint bytes=_size;
            uint result=PdhGetFormattedCounterArrayW(counter,format,ref bytes,out uint count,_buffer);
            if(result==0x800007D2) // PDH_MORE_DATA
            {
                if(bytes<=_size || bytes>8388608) return -1;
                var next=Marshal.AllocHGlobal((int)bytes);
                Marshal.FreeHGlobal(_buffer);
                _buffer=next;
                _size=bytes;
                continue;
            }
            if(result!=0 || count>_size/24) return -1;
            double total=-1;
            for(int i=0;i<count;i++)
            {
                var item=Marshal.PtrToStructure<Item>(_buffer+i*24);
                if(item.Status>1 || !double.IsFinite(item.Value) || item.Value<0 ||
                    !Matches(Marshal.PtrToStringUni(item.Name),_prefix,engine)) continue;
                total=engine ? Math.Max(total,item.Value) : Math.Max(0,total)+item.Value/1048576d;
            }
            return total;
        }
        return -1;
    }
    private GpuSample Sample()
    {
        if(!_initialized)
        {
            _initialized=true;
            if(PdhOpenQueryW(IntPtr.Zero,UIntPtr.Zero,out _query)!=0) { _query=IntPtr.Zero; return GpuSample.Missing; }
            _engine=Add(@"\GPU Engine(*)\Utilization Percentage");
            _dedicated=Add(@"\GPU Process Memory(*)\Dedicated Usage");
            _shared=Add(@"\GPU Process Memory(*)\Shared Usage");
        }
        if(_query==IntPtr.Zero || PdhCollectQueryData(_query)!=0) return GpuSample.Missing;
        return new(Read(_engine,true),Read(_dedicated,false),Read(_shared,false));
    }
    internal GpuSample Poll()
    {
        if (!OperatingSystem.IsWindows() || IntPtr.Size!=8 || Volatile.Read(ref _closed)!=0) return GpuSample.Missing;
        if(Interlocked.CompareExchange(ref _busy,1,0)==0)
            _=Task.Run(() =>
            {
                try
                {
                    var value=Sample();
                    lock(_gate) _latest=value;
                }
                catch(Exception) { lock(_gate) _latest=GpuSample.Missing; }
                finally
                {
                    Volatile.Write(ref _busy,0);
                    if(Volatile.Read(ref _closed)!=0) Release();
                }
            });
        lock(_gate) return _latest;
    }
    private void Release()
    {
        if(Interlocked.CompareExchange(ref _busy,1,0)!=0) return;
        if(_query!=IntPtr.Zero) PdhCloseQuery(_query);
        Marshal.FreeHGlobal(_buffer);
    }
    public void Dispose()
    {
        Volatile.Write(ref _closed,1);
        Release();
    }
}
