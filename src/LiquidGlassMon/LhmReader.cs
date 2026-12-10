// LibreHardwareMonitor, referenced as a library. Temperatures come from the
// SuperIO chip, MSRs and the GPU vendor interfaces, reached through the PawnIO
// kernel driver that 0.9.6 uses in place of the old WinRing0 one.
using LibreHardwareMonitor.Hardware;
using PawnIoLib = LibreHardwareMonitor.PawnIo.PawnIo;

namespace LiquidGlassMon;

internal sealed class LhmReader : IDisposable
{
    private Computer? _computer;
    private readonly List<IHardware> _hardware = new();

    public bool Ready { get; private set; }
    public string? Failure { get; private set; }

    /// <summary>
    /// Whether the PawnIO driver is present on the machine. The sensor layer
    /// silently reports nothing when it is missing, so the app checks first and
    /// can tell the user why temperatures are blank instead of showing "无传感器".
    /// </summary>
    public bool PawnIoInstalled { get; private set; }

    /// <summary>
    /// Opening touches the kernel driver and takes ~3s on a cold start, so the
    /// app calls this on a worker thread and paints the panel with what WMI and
    /// the Windows counters already give it.
    /// </summary>
    public void Open()
    {
        try
        {
            try { PawnIoInstalled = PawnIoLib.IsInstalled; }
            catch { PawnIoInstalled = false; }

            if (!PawnIoInstalled)
                Failure = "PawnIO 驱动未安装，温度与风扇不可用";

            _computer = new Computer
            {
                IsCpuEnabled = true,
                IsGpuEnabled = true,
                IsMotherboardEnabled = true,
                IsMemoryEnabled = true,
                IsStorageEnabled = true,
                IsControllerEnabled = true,
            };
            _computer.Open();

            _hardware.Clear();
            foreach (var hw in _computer.Hardware) _hardware.Add(hw);
            Ready = true;
        }
        catch (Exception ex)
        {
            Failure = ex.GetType().Name + ": " + ex.Message;
            Ready = false;
        }
    }

    public void Read(Snapshot s)
    {
        if (!Ready) return;

        try
        {
            foreach (var hw in _hardware)
            {
                hw.Update();
                foreach (var sub in hw.SubHardware) sub.Update();
            }

            foreach (var hw in _hardware)
            {
                switch (hw.HardwareType)
                {
                    case HardwareType.Cpu:
                        ReadCpu(hw, s);
                        break;
                    case HardwareType.GpuNvidia:
                    case HardwareType.GpuAmd:
                    case HardwareType.GpuIntel:
                        ReadGpu(hw, s);
                        break;
                    case HardwareType.Motherboard:
                        ReadBoard(hw, s);
                        break;
                    case HardwareType.Memory:
                        s.RamTemp ??= Temp(hw, "memory");
                        break;
                    case HardwareType.Storage:
                        s.DiskTemp ??= Temp(hw, "temperature");
                        break;
                }
            }

            s.SensorsReady = true;
        }
        catch
        {
            // A vendor driver can disappear mid-session (laptop GPU switch);
            // losing one tick is fine, losing the app is not.
        }
    }

    private static void ReadCpu(IHardware hw, Snapshot s)
    {
        if (string.IsNullOrEmpty(s.CpuName)) s.CpuName = hw.Name;

        s.CpuTemp = Temp(hw, "package")
                    ?? Temp(hw, "tctl")
                    ?? Temp(hw, "core average")
                    ?? MaxTemp(hw);

        s.CpuPower = Sensor(hw, SensorType.Power, "package")
                     ?? Sensor(hw, SensorType.Power, "cores");

        s.CpuClockMhz = MaxSensor(hw, SensorType.Clock);
        s.CpuLoad ??= Sensor(hw, SensorType.Load, "cpu total");
    }

    private static void ReadGpu(IHardware hw, Snapshot s)
    {
        if (string.IsNullOrEmpty(s.GpuName)) s.GpuName = hw.Name;

        s.GpuTemp = Temp(hw, "gpu core");
        s.GpuHotspot = Temp(hw, "hot spot");
        s.GpuLoad ??= Sensor(hw, SensorType.Load, "gpu core");
        s.GpuClockMhz = Sensor(hw, SensorType.Clock, "gpu core");
        s.GpuMemClockMhz = Sensor(hw, SensorType.Clock, "gpu memory");
        s.GpuPower = Sensor(hw, SensorType.Power, "gpu package")
                     ?? Sensor(hw, SensorType.Power, "gpu power");

        var used = Sensor(hw, SensorType.SmallData, "gpu memory used")
                   ?? Sensor(hw, SensorType.SmallData, "d3d dedicated memory used");
        var total = Sensor(hw, SensorType.SmallData, "gpu memory total")
                    ?? Sensor(hw, SensorType.SmallData, "d3d dedicated memory total");
        if (used is not null) s.GpuMemUsedMb = used;
        if (total is not null) s.GpuMemTotalMb = total;

        s.FanGpu = Sensor(hw, SensorType.Fan, "gpu");
    }

    private static void ReadBoard(IHardware hw, Snapshot s)
    {
        if (string.IsNullOrEmpty(s.BoardName)) s.BoardName = hw.Name;

        s.BoardTemp = Temp(hw, "system")
                      ?? Temp(hw, "motherboard")
                      ?? Temp(hw, "temperature");

        // Fans usually live on the SuperIO sub-hardware.
        foreach (var sub in hw.SubHardware)
        {
            s.BoardTemp ??= Temp(sub, "system")
                            ?? Temp(sub, "temperature")
                            ?? Temp(sub, "motherboard");

            s.FanCpu ??= FanNamed(sub, "cpu");
            s.FanCpu ??= FanNamed(sub, "fan #2");
        }
        s.FanCpu ??= FanNamed(hw, "cpu");
    }

    // ---------------------------------------------------------------- helpers

    /// <summary>
    /// A temperature reading, treated as absent when it is zero or negative.
    /// Without the kernel driver the library still lists the sensor but reports
    /// 0 for it, and painting "0°" is worse than painting "--": it reads as a
    /// real measurement on a machine that is merely missing a driver.
    /// Sensors that legitimately sit near zero (an idle NVMe) still report
    /// positives once the driver is loaded.
    /// </summary>
    private static double? Temp(IHardware hw, string contains)
        => Positive(Sensor(hw, SensorType.Temperature, contains));

    private static double? MaxTemp(IHardware hw) => Positive(MaxSensor(hw, SensorType.Temperature));

    private static double? Positive(double? value)
        => value is double v && v > 0 ? v : null;

    private static double? Sensor(IHardware hw, SensorType type, string contains)
    {
        foreach (var s in hw.Sensors)
        {
            if (s.SensorType != type || s.Value is null) continue;
            if (s.Name.Contains(contains, StringComparison.OrdinalIgnoreCase)) return s.Value;
        }
        return null;
    }

    private static double? MaxSensor(IHardware hw, SensorType type)
    {
        double best = double.MinValue;
        foreach (var s in hw.Sensors)
            if (s.SensorType == type && s.Value is float v && v > best) best = v;
        return best > double.MinValue ? best : null;
    }

    private static double? FanNamed(IHardware hw, string contains)
    {
        foreach (var s in hw.Sensors)
        {
            if (s.SensorType != SensorType.Fan || s.Value is not float v || v <= 0) continue;
            if (s.Name.Contains(contains, StringComparison.OrdinalIgnoreCase)) return v;
        }
        return null;
    }

    public void Dispose()
    {
        // Close() releases the PawnIO handle owned by the session, and the
        // library unloads the driver once the last handle is gone. Leaving it
        // open keeps a handle on the install directory and blocks moving or
        // deleting the folder the exe lives in.
        try { _computer?.Close(); } catch { }
        _computer = null;
        Ready = false;
    }
}
