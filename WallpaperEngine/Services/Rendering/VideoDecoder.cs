using System;

using System.Threading;
using LibVLCSharp.Shared;

namespace WallpaperEngine.Services.Rendering;

internal static class VideoDecoder
{
    // Do not set MediaPlayer.EnableHardwareDecoding as well. Play() would
    // append another avcodec-hw option from MediaConfiguration on Windows.
    internal static string Option(DecodeMode mode) => mode switch
    {
        DecodeMode.Hardware => ":avcodec-hw=d3d11va,dxva2,any",
        DecodeMode.Software => ":avcodec-hw=none",
        _ => ":avcodec-hw=any"
    };

    internal static string Label(DecodeMode mode) => mode switch
    {
        DecodeMode.Hardware => "GPU előnyben",
        DecodeMode.Software => "Szoftveres",
        _ => "Automatikus"
    };

    internal static volatile DecodeMode Requested;
    private static long _retries;
    internal static long SoftwareRetries => Interlocked.Read(ref _retries);
    internal static void Retrying() => Interlocked.Increment(ref _retries);
    private static long _hardware, _cached, _direct;
    private static string _last = "Még nincs visszajelzés";
    internal static long HardwareReports => Interlocked.Read(ref _hardware);
    internal static long CachedStarts => Interlocked.Read(ref _cached);
    internal static long DirectStarts => Interlocked.Read(ref _direct);
    internal static string Last => Volatile.Read(ref _last);
    internal static void Started(bool cached)
    {
        if (cached) Interlocked.Increment(ref _cached);
        else Interlocked.Increment(ref _direct);
    }

    // Global VLC callback. Never save paths, raw messages, or call VLC here.
    internal static void Observe(object? sender, LogEventArgs e)
    {
        if (e.Message is string text) Record(text);
    }
    internal static void Record(string text)
    {
        if (!text.Contains(" for hardware decoding", StringComparison.OrdinalIgnoreCase)
            || !text.StartsWith("Using ", StringComparison.OrdinalIgnoreCase)) return;
        string backend = text.Contains("D3D11", StringComparison.OrdinalIgnoreCase)
            || text.Contains("Direct3D11", StringComparison.OrdinalIgnoreCase) ? "D3D11VA"
            : text.Contains("DXVA2", StringComparison.OrdinalIgnoreCase) ? "DXVA2" : "GPU";
        Volatile.Write(ref _last, backend);
        Interlocked.Increment(ref _hardware);
    }
}

