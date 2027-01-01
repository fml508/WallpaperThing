using System;
using System.Buffers.Binary;
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32.SafeHandles;
using WallpaperEngine.Services.Performance;
using WallpaperEngine.Services.WallpaperSources;

namespace WallpaperEngine.Services.Panels;

internal enum Panel { None, Settings, Browser, Performance, Home, Library, Effects }
internal enum Command { Unknown, Open, Answer, Save, Refresh, Apply, Measure, Clear, Idle, Policy, EndMeasure, Ready }

internal sealed record Packet(Command Kind, Panel Window = Panel.None, long Serial = 0,
    AppSettings? Settings = null, Machine Machine = default, bool FirstRun = false,
    long Limit = 0, bool Details = false, bool? AutoRun = null, string? Path = null, bool Ok = false,
    Metrics? Stats = null, SourceRequestPolicy.Entry[]? Limits = null);

// One reader. Notifications and replies can share a writer but never interleave.
internal sealed class PanelWire(Stream stream) : IDisposable
{
    internal const int Maximum = 256 * 1024;
    private readonly SemaphoreSlim _writer = new(1,1);
    internal async Task Send(Packet packet)
    {
        byte[] body = JsonSerializer.SerializeToUtf8Bytes(packet);
        if (body.Length > Maximum) throw new InvalidDataException("Panel packet too large");
        byte[] header = new byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(header, body.Length);
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        await _writer.WaitAsync(limit.Token).ConfigureAwait(false);
        try
        {
            await stream.WriteAsync(header,limit.Token).ConfigureAwait(false);
            await stream.WriteAsync(body,limit.Token).ConfigureAwait(false);
        }
        finally { _writer.Release(); }
    }
    internal async Task<Packet> Receive()
    {
        byte[] header = new byte[4];
        await stream.ReadExactlyAsync(header).ConfigureAwait(false);
        int size = BinaryPrimitives.ReadInt32LittleEndian(header);
        if (size is <=0 or >Maximum) throw new InvalidDataException("Invalid panel length");
        byte[] body = new byte[size];
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        await stream.ReadExactlyAsync(body,limit.Token).ConfigureAwait(false);
        return JsonSerializer.Deserialize<Packet>(body) ?? throw new InvalidDataException();
    }
    public void Dispose() => stream.Dispose();

    [DllImport("kernel32.dll")] private static extern bool GetNamedPipeClientProcessId(SafePipeHandle pipe,out uint id);
    [DllImport("kernel32.dll")] private static extern bool GetNamedPipeServerProcessId(SafePipeHandle pipe,out uint id);
    internal static void Verify(PipeStream pipe, int expected, bool server)
    {
        if (!OperatingSystem.IsWindows()) return;
        uint actual;
        bool found = server ? GetNamedPipeClientProcessId(pipe.SafePipeHandle,out actual)
                            : GetNamedPipeServerProcessId(pipe.SafePipeHandle,out actual);
        if (!found || actual!=expected) throw new UnauthorizedAccessException("Unexpected panel peer");
    }
}
