using Avalonia;
using SkiaSharp;
using WallpaperEngine.Services.Rendering;
using System.Runtime.InteropServices;

internal static class StillChecks
{
    internal static int Run()
    {
        int n = 0;
        void Check(bool ok, string description)
        {
            if (!ok) throw new Exception(description);
            Console.WriteLine("PASS: " + description);
            n++;
        }
        foreach (var format in new[] { SKEncodedImageFormat.Png, SKEncodedImageFormat.Jpeg, SKEncodedImageFormat.Webp })
        {
            using var portrait = new SKBitmap(360, 640);
            portrait.Erase(SKColors.Red);
            using (var canvas = new SKCanvas(portrait))
            using (var paint = new SKPaint { Color = SKColors.Blue })
                canvas.DrawRect(0, 205, 360, 230, paint);
            using var encoded = portrait.Encode(format,100);
            using var stream = encoded.AsStream();
            using var decoded = StillImageDecoder.Decode(stream, new PixelSize(320,180),default);
            using var fb = decoded.Lock();
            Check(decoded.PixelSize == new PixelSize(320,180) && Marshal.ReadByte(fb.Address,4*160+fb.RowBytes*10)>220 &&
                Marshal.ReadByte(fb.Address,4*160+fb.RowBytes*170)>220 && stream.CanRead,
                format + " centered crop, BGRA order and stream ownership");
        }
        using var small = new SKBitmap(160,90);
        small.Erase(new SKColor(255,0,0,128));
        using var data = small.Encode(SKEncodedImageFormat.Png,100);
        using var input = data.AsStream();
        using var result = StillImageDecoder.Decode(input,new PixelSize(1920,1080),default);
        using var buffer = result.Lock();
        Check(result.PixelSize==new PixelSize(160,90) && Marshal.ReadByte(buffer.Address,3)==128 &&
            Marshal.ReadByte(buffer.Address,2)==128, "no upscale, premultiplied alpha retained");
        using var broken = new MemoryStream(new byte[]{1,2,3,4,5});
        try { using var image = StillImageDecoder.Decode(broken,new PixelSize(32,32),default); throw new Exception("Bad header accepted"); }
        catch(InvalidDataException) { Check(broken.CanRead, "corrupt image leaves stream ownership intact"); }
        input.Position=0;
        try { using var image = StillImageDecoder.Decode(input,new PixelSize(32,32),new CancellationToken(true)); throw new Exception("Ignored cancellation"); }
        catch(OperationCanceledException) { Check(input.Position==0, "pre-cancelled decode reads no data"); }
        using var unavailable = new BrokenDrive(data.ToArray());
        try { using var image = StillImageDecoder.Decode(unavailable,new PixelSize(32,32),default); throw new Exception("Ignored read error"); }
        catch(IOException ex) { Check(ex.InnerException is IOException, "drive failure returns safely through the codec"); }
        return n;
    }

    private sealed class BrokenDrive(byte[] data) : MemoryStream(data)
    {
        public override int Read(byte[] buffer, int offset, int count) => throw new IOException("Disconnected");
    }
}
