using System;
using System.Runtime.InteropServices;
using WallpaperEngine.Services.Caching;

namespace WallpaperEngine.Services.Performance;

internal sealed class LoadMonitor : IDisposable
{
    [DllImport("kernel32.dll")]
    private static extern bool GetSystemTimes(out long idle, out long kernel, out long user);
    private long _total, _idle, _due;
    private GpuMeter? _gpu;
    internal AdaptivePolicy Policy { get; } = new();
    internal string Status { get; private set; } = "";
    internal void Sample(long now, bool stopped)
    {
        if (now < _due) return;
        _due = now + (stopped ? 10000 : 2500);
        double cpu = -1;
        if (GetSystemTimes(out long idle, out long kernel, out long user))
        {
            long total = kernel+user;
            if (_total > 0 && total > _total)
                cpu = Math.Clamp(100d*(1d-(idle-_idle)/(double)(total-_total)),0,100);
            _total = total;
            _idle = idle;
        }
        if (stopped) Dispose();
        var gpu = stopped ? GpuSample.Missing : (_gpu ??= new GpuMeter()).Poll();
        var machine = Machine.Read(0,0);
        Policy.Update(now, machine.FreeMiB, cpu, gpu.Decode, machine.Battery);
        string load = cpu < 0 ? "—" : $"{cpu:F0}%";
        Status = $"{Policy.Reason} • Szabad RAM: {machine.FreeMiB} MiB • Rendszer CPU: {load}\n{gpu}";
    }
    public void Dispose() { _gpu?.Dispose(); _gpu=null; }
}
