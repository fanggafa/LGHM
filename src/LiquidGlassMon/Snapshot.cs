// One sampling tick. Nullable everywhere: "this machine cannot answer" is a
// normal state (no RAM SPD sensor, no GPU fan, VM without vendor driver).
namespace LiquidGlassMon;

internal sealed class Snapshot
{
    public DateTime Time { get; set; } = DateTime.Now;

    // CPU
    public string CpuName { get; set; } = "";
    public double? CpuLoad { get; set; }
    public double? CpuTemp { get; set; }
    public double? CpuClockMhz { get; set; }
    public double? CpuPower { get; set; }
    public int CpuCores { get; set; }
    public int CpuThreads { get; set; }

    // GPU
    public string GpuName { get; set; } = "";
    public double? GpuLoad { get; set; }
    public double? GpuTemp { get; set; }
    public double? GpuHotspot { get; set; }
    public double? GpuMemUsedMb { get; set; }
    public double? GpuMemTotalMb { get; set; }
    public double? GpuClockMhz { get; set; }
    public double? GpuMemClockMhz { get; set; }
    public double? GpuPower { get; set; }

    // Board / thermal
    public string BoardName { get; set; } = "";
    public double? BoardTemp { get; set; }

    // Memory
    public double? RamLoad { get; set; }
    public double? RamUsedGb { get; set; }
    public double? RamTotalGb { get; set; }
    public double? RamTemp { get; set; }

    // Storage
    public string DiskName { get; set; } = "C:";
    public double? DiskFreeGb { get; set; }
    public double? DiskTotalGb { get; set; }
    public double? DiskTemp { get; set; }

    // Network
    public string NetName { get; set; } = "";
    public double NetDownBps { get; set; }
    public double NetUpBps { get; set; }
    public int? PingMs { get; set; }

    // Fans
    public double? FanCpu { get; set; }
    public double? FanGpu { get; set; }

    // System
    public string OsName { get; set; } = "";
    public double UptimeHours { get; set; }
    public bool Elevated { get; set; }
    public bool SensorsReady { get; set; }

    /// <summary>
    /// State of the PawnIO kernel driver. Temperatures and fans read as blank
    /// without it, so the panel names the reason instead of showing "无传感器".
    /// </summary>
    public DriverState Driver { get; set; } = DriverState.Unknown;

    public List<ProcessRow> Processes { get; set; } = new();
}

internal sealed class ProcessRow
{
    public string Name { get; set; } = "";
    public int Pid { get; set; }
    public double MemMb { get; set; }
    public double Cpu { get; set; }
}

internal enum DriverState
{
    Unknown,
    Ready,
    Installing,
    Missing,
    NeedsReboot,
}
