using System;
using System.IO;
using System.Threading;
using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using SkiaSharp;

namespace WallpaperEngine.Services.Rendering;

// Match the centered UniformToFill viewport. Do not retain off-screen pixels
// (especially for portrait images), or expand low-resolution images in RAM.
internal static class StillImageDecoder
{
    internal static WriteableBitmap Decode(Stream source, PixelSize viewport, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (viewport.Width <= 0 || viewport.Height <= 0) throw new ArgumentOutOfRangeException(nameof(viewport));
        // SKCodec owns the adapter. The caller owns the file/cache lease.
        using var input = new DecoderInput(source, token);
        using var codec = SKCodec.Create(new SKManagedStream(input, false), out var status);
        input.Check();
        if (codec == null) throw new InvalidDataException($"Image header: {status}");
        var info = codec.Info;
        if (info.Width <= 0 || info.Height <= 0) throw new InvalidDataException("Invalid image dimensions.");
        double cover = Math.Max((double)viewport.Width / info.Width, (double)viewport.Height / info.Height);
        double scale = Math.Min(1, cover);
        int width = Math.Max(1, (int)Math.Round(viewport.Width / Math.Max(1, cover)));
        int height = Math.Max(1, (int)Math.Round(viewport.Height / Math.Max(1, cover)));
        var size = codec.GetScaledDimensions((float)scale);
        // Reject inputs that would need a single oversized CPU decode surface.
        if (size.Width <= 0 || size.Height <= 0 || (long)size.Width * size.Height > 96_000_000 ||
            (long)width * height > 96_000_000) throw new InvalidDataException("Image decode size exceeds limit.");
        token.ThrowIfCancellationRequested();
        var result = new WriteableBitmap(new PixelSize(width, height), new Vector(96, 96),
            PixelFormat.Bgra8888, AlphaFormat.Premul);
        try
        {
            using var pixels = result.Lock();
            if (pixels.Format != PixelFormat.Bgra8888 || pixels.RowBytes < width * 4)
                throw new InvalidOperationException("Unsupported image buffer.");
            var format = new SKImageInfo(size.Width, size.Height, SKColorType.Bgra8888, SKAlphaType.Premul);
            if (width == size.Width && height == size.Height)
            {
                ReadPixels(pixels.Address, pixels.RowBytes);
            }
            else
            {
                using var decoded = new SKBitmap(format);
                ReadPixels(decoded.GetPixels(), decoded.RowBytes);
                token.ThrowIfCancellationRequested();
                var target = new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Premul);
                using var surface = SKSurface.Create(target, pixels.Address, pixels.RowBytes)
                    ?? throw new InvalidOperationException("Could not open image buffer.");
                float ratio = Math.Max((float)width / size.Width, (float)height / size.Height);
                float left = (width - size.Width * ratio) / 2f, top = (height - size.Height * ratio) / 2f;
                using var paint = new SKPaint { FilterQuality = SKFilterQuality.Medium, BlendMode = SKBlendMode.Src };
                surface.Canvas.DrawBitmap(decoded, new SKRect(left, top, width - left, height - top), paint);
                surface.Canvas.Flush();
            }
            token.ThrowIfCancellationRequested();
            return result;

            void ReadPixels(IntPtr address, int stride)
            {
                if (address == IntPtr.Zero) throw new OutOfMemoryException();
                var code = codec.GetPixels(format, address, stride, SKCodecOptions.Default);
                input.Check();
                if (code != SKCodecResult.Success) throw new InvalidDataException($"Image decode: {code}");
            }
        }
        catch { result.Dispose(); throw; }
    }

    // A disconnected network drive must not throw across a reverse native
    // callback. Report a short read to Skia and surface the error back in C#.
    private sealed class DecoderInput : Stream
    {
        private readonly Stream _source;
        private readonly CancellationToken _token;
        private Exception? _error;
        private long _position;
        public DecoderInput(Stream source, CancellationToken token)
        {
            _source = source;
            _token = token;
            Length = source.Length;
            _position = source.Position;
        }
        public void Check()
        {
            _token.ThrowIfCancellationRequested();
            if (_error != null) throw new IOException("Image stream unavailable.", _error);
        }
        public override long Length { get; }
        public override bool CanSeek => true;
        public override bool CanRead => true;
        public override bool CanWrite => false;
        public override long Position
        {
            get => _position;
            set => Seek(value, SeekOrigin.Begin);
        }
        public override long Seek(long offset, SeekOrigin origin)
        {
            if (_error != null || _token.IsCancellationRequested) return _position;
            try { return _position = _source.Seek(offset, origin); }
            catch (Exception ex) { _error = ex; return _position; }
        }
        public override int Read(byte[] buffer, int offset, int count)
        {
            if (_error != null || _token.IsCancellationRequested) return 0;
            try
            {
                int read = _source.Read(buffer,offset,count);
                _position += read;
                return read;
            }
            catch (Exception ex) { _error = ex; return 0; }
        }
        public override void Flush() { }
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer,int offset,int count) => throw new NotSupportedException();
    }
}
