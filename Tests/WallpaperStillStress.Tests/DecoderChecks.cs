using System.Runtime.InteropServices;
using System.Text.Json;
using WallpaperEngine.Services;
using WallpaperEngine.Services.Caching;
using WallpaperEngine.Services.Performance;
using WallpaperEngine.Services.Rendering;

internal static class DecoderChecks
{
    internal static void Run()
    {
        static void Check(bool test) { if(!test) throw new Exception("Decoder check failed"); }
        Check(JsonSerializer.Deserialize<AppSettings>("{}")!.VideoDecoderMode==DecodeMode.Automatic);
        foreach(var mode in Enum.GetValues<DecodeMode>())
        {
            var json=JsonSerializer.Serialize(new AppSettings { VideoDecoderMode=mode });
            Check(JsonSerializer.Deserialize<AppSettings>(json)!.CopyForEditing().VideoDecoderMode==mode);
        }
        Check(VideoDecoder.Option((DecodeMode)42)==":avcodec-hw=any");
        Check(VideoDecoder.Option(DecodeMode.Software)==":avcodec-hw=none");
        Check(VideoDecoder.Option(DecodeMode.Hardware)==":avcodec-hw=d3d11va,dxva2,any");
        VideoDecoder.Record("failed to load d3d11va");
        Check(VideoDecoder.HardwareReports==0);
        VideoDecoder.Record("Using D3D11VA (device) for hardware decoding");
        Check(VideoDecoder.HardwareReports==1 && VideoDecoder.Last=="D3D11VA");
        Check(GpuMeter.Matches("pid_42_luid_0_engtype_VideoDecode","pid_42_",true));
        Check(!GpuMeter.Matches("pid_420_luid_0_engtype_VideoDecode","pid_42_",true));
        Check(!GpuMeter.Matches("pid_42_luid_0_engtype_3D","pid_42_",true));
        var file=Path.GetTempFileName();
        var ptr=Marshal.AllocHGlobal(16);
        var cache=new MediaRamCache(()=>8L*1024*1048576);
        try
        {
            File.WriteAllBytes(file,new byte[]{9,8,7,6});
            cache.Configure(true,128);
            using var lease=cache.TryOpen(file,default) ?? throw new Exception("Missing cache lease");
            using var input=new CacheVideoInput(lease);
            Check(input.Open(out ulong size) && size==4 && !input.Seek(5));
            cache.Clear();
            Check(input.Read(ptr,2)==2 && Marshal.ReadByte(ptr)==9);
            Check(input.Seek(3) && input.Read(ptr,16)==1 && Marshal.ReadByte(ptr)==6);
            Check(input.Read(ptr,16)==0 && !input.Seek(ulong.MaxValue));
            input.Close();
            Check(input.Open(out size) && input.Read(ptr,16)==4 && Marshal.ReadByte(ptr,2)==7);
            Check(input.Read(IntPtr.Zero,1)==-1 && input.Read(IntPtr.Zero,0)==0);
        }
        finally { Marshal.FreeHGlobal(ptr); cache.Clear(); File.Delete(file); }
        Check(cache.Stats.ActiveLeases==0 && cache.Stats.RetiredBytes==0);
        Console.WriteLine("PASS: decoder settings, observations, GPU filters, cached native read, seek, reopen and retirement");
    }
}
