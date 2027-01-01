using System;
using System.IO;
using LibVLCSharp.Shared;

namespace WallpaperEngine.Services.Rendering;

// One cursor per lease. The caller retains the stream until the player stops.
// Read directly into VLC's buffer, avoiding a managed staging array per callback.
internal sealed class CacheVideoInput : MediaInput
{
    private readonly Stream _stream;
    internal CacheVideoInput(Stream stream)
    {
        _stream = stream;
        CanSeek = true;
    }
    public override bool Open(out ulong size)
    {
        size = 0;
        try { _stream.Position = 0; size = checked((ulong)_stream.Length); return true; }
        catch { return false; }
    }
    public override unsafe int Read(IntPtr buffer, uint length)
    {
        if (length == 0) return 0;
        if (buffer == IntPtr.Zero) return -1;
        try
        {
            int count = (int)Math.Min(length, 1024u * 1024u);
            return _stream.Read(new Span<byte>(buffer.ToPointer(), count));
        }
        catch { return -1; }
    }
    public override bool Seek(ulong offset)
    {
        try
        {
            if (offset > (ulong)_stream.Length) return false;
            _stream.Position = (long)offset;
            return true;
        }
        catch { return false; }
    }
    public override void Close() { } // libvlc may reopen a looping input
}
