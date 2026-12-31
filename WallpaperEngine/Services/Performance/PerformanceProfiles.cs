using System;
using System.Runtime.InteropServices;
using WallpaperEngine.Services.Caching;

namespace WallpaperEngine.Services.Performance;

// Stable persisted values. Old settings have no profile and remain manual.
public enum PerformanceProfile { Custom = 0, Automatic = 1, Eco = 2, Balanced = 3, Fast = 4, Quality = 5 }

public readonly record struct Machine(long TotalMiB, long FreeMiB, int Threads, int Height, int Displays, bool Battery)
{
    [StructLayout(LayoutKind.Sequential)]
    private struct Power
    {
        public byte AC, Flags, Percent, Saver;
        public uint Remaining, Full;
    }
    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetSystemPowerStatus(out Power power);

    public static Machine Read(int height, int displays)
    {
        var ram = CacheSizeAdvisor.PhysicalMemory();
        bool battery = OperatingSystem.IsWindows() && GetSystemPowerStatus(out var p) &&
            (p.AC == 0 || p.Saver == 1);
        return new(ram.Total / CacheSizeAdvisor.MiB, ram.Free / CacheSizeAdvisor.MiB,
            Environment.ProcessorCount, height, displays, battery);
    }

    public (PerformanceProfile Profile, string Reason) Suggest()
    {
        if (Battery) return (PerformanceProfile.Eco, "A gép akkumulátorról működik vagy energiát takarít meg.");
        if (FreeMiB < 1536 || TotalMiB < 6000)
            return (PerformanceProfile.Eco, "Kevés a használható memória. Több hely marad a többi programnak.");
        if (Threads < 4) return (PerformanceProfile.Eco, "Kevés processzorszál érhető el. A videók azonnal váltanak.");
        if (Displays == 1 && Height >= 1440 && TotalMiB >= 15000 && FreeMiB >= 6144 && Threads >= 8)
            return (PerformanceProfile.Quality, "A kijelző felbontása és a szabad memória részletesebb áttűnést tesz lehetővé.");
        if (Displays > 1 && Threads >= 8 && FreeMiB >= 4096)
            return (PerformanceProfile.Fast, "Több kijelzőn a kisebb átmeneti képkockák kevesebb munkát igényelnek.");
        return (PerformanceProfile.Balanced, "Általános használathoz a mérsékelt felbontású áttűnést javasoljuk.");
    }

    public static string Label(PerformanceProfile profile) => profile switch
    {
        PerformanceProfile.Automatic => "Automatikus",
        PerformanceProfile.Eco => "Energiatakarékos",
        PerformanceProfile.Balanced => "Kiegyensúlyozott",
        PerformanceProfile.Fast => "Teljesítmény",
        PerformanceProfile.Quality => "Maximális képminőség",
        _ => "Egyéni"
    };

    public PerformanceProfile Resolve(PerformanceProfile choice) =>
        choice == PerformanceProfile.Automatic ? Suggest().Profile : choice;

    public void Apply(AppSettings settings, PerformanceProfile choice)
    {
        settings.Profile = Enum.IsDefined(choice) ? choice : PerformanceProfile.Custom;
        var active = Resolve(settings.Profile);
        if (active == PerformanceProfile.Custom) return;
        settings.MediaCacheAuto = true;
        settings.MediaCacheEnabled = active != PerformanceProfile.Eco;
        settings.VideoSnapshotMode = active == PerformanceProfile.Eco ? SnapshotMode.Disabled : SnapshotMode.Memory;
        settings.SnapshotMaxHeight = active switch
        {
            PerformanceProfile.Eco or PerformanceProfile.Fast => 720,
            PerformanceProfile.Quality when choice == PerformanceProfile.Automatic && Height < 2160 => 1440,
            PerformanceProfile.Quality => 2160,
            _ => 1080
        };
    }
}
