// Static inventory for the details sheet. The Python version launched
// powershell.exe once per CIM class (~8 processes, several seconds); WMI through
// System.Management answers all of it in-process in well under a second.
using System.Management;

namespace LiquidGlassMon;

internal sealed class Inventory
{
    public string Model { get; set; } = "";
    public string OsSummary { get; set; } = "";
    public string Cpu { get; set; } = "";
    public string Board { get; set; } = "";
    public string Memory { get; set; } = "";
    public string RamType { get; set; } = "";
    public string RamSpeed { get; set; } = "";
    public string RamBrand { get; set; } = "";
    public List<string> Gpus { get; set; } = new();
    public List<string> Displays { get; set; } = new();
    public List<string> Disks { get; set; } = new();
    public List<string> Sound { get; set; } = new();
    public List<string> Net { get; set; } = new();

    public string GpuDriver { get; set; } = "";
    public string GpuVram { get; set; } = "";
    public int CpuCores { get; set; }
    public int CpuThreads { get; set; }
    public string CpuClock { get; set; } = "";

    public bool IsEmpty => string.IsNullOrEmpty(Cpu) && string.IsNullOrEmpty(Board);

    private static readonly Lazy<Inventory> Lazy = new(Collect, isThreadSafe: true);
    public static Inventory Shared => Lazy.Value;

    /// <summary>
    /// Runs off the UI thread: the first WMI query costs ~300ms, which would
    /// otherwise be visible as a frozen first frame.
    /// </summary>
    public static void WarmUp(Action<Inventory>? ready = null)
        => _ = Task.Run(() => ready?.Invoke(Shared));

    // ------------------------------------------------------------------ build

    private static Inventory Collect()
    {
        var info = new Inventory();
        try
        {
            CollectCpu(info);
            CollectBoardAndModel(info);
            CollectMemory(info);
            CollectGpus(info);
            CollectDisplays(info);
            CollectDisks(info);
            CollectSound(info);
            CollectNet(info);
            info.OsSummary = OsSummaryText();

            info.Gpus = Dedupe(info.Gpus);
            info.Disks = Dedupe(info.Disks);
            info.Sound = Dedupe(info.Sound);
            info.Net = Dedupe(info.Net);
            if (string.IsNullOrEmpty(info.Model)) info.Model = "本机";
        }
        catch { }
        return info;
    }

    private static void CollectCpu(Inventory info)
    {
        string raw = Reg(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0", "ProcessorNameString");
        int cores = 0, threads = 0, maxMhz = 0;

        foreach (var row in Query("SELECT Name, NumberOfCores, NumberOfLogicalProcessors, MaxClockSpeed FROM Win32_Processor"))
        {
            if (string.IsNullOrEmpty(raw)) raw = Str(row, "Name");
            cores = (int)Num(row, "NumberOfCores");
            threads = (int)Num(row, "NumberOfLogicalProcessors");
            maxMhz = (int)Num(row, "MaxClockSpeed");
            break;
        }

        info.CpuCores = cores > 0 ? cores : Math.Max(1, Environment.ProcessorCount / 2);
        info.CpuThreads = threads > 0 ? threads : Environment.ProcessorCount;
        info.CpuClock = maxMhz > 0 ? $"{maxMhz / 1000.0:0.0} GHz" : "";
        info.Cpu = FriendlyCpu(raw, info.CpuCores);
    }

    private static void CollectBoardAndModel(Inventory info)
    {
        string prod = Reg(@"HARDWARE\DESCRIPTION\System\BIOS", "BaseBoardProduct");
        string maker = Reg(@"HARDWARE\DESCRIPTION\System\BIOS", "BaseBoardManufacturer");
        if (!string.IsNullOrEmpty(prod)) info.Board = $"{BrandOf(maker)} {prod}".Trim();

        string sysProd = Reg(@"HARDWARE\DESCRIPTION\System\BIOS", "SystemProductName");
        string sysMaker = Reg(@"HARDWARE\DESCRIPTION\System\BIOS", "SystemManufacturer");
        string kind = "台式电脑";
        foreach (var row in Query("SELECT PCSystemType FROM Win32_ComputerSystem"))
        {
            if ((int)Num(row, "PCSystemType") == 2) kind = "笔记本";
            break;
        }
        if (!string.IsNullOrEmpty(sysProd)) info.Model = $"{BrandOf(sysMaker)} {sysProd} {kind}".Trim();
    }

    private static void CollectMemory(Inventory info)
    {
        var sizes = new List<long>();
        var speeds = new List<int>();
        var types = new List<string>();
        var brands = new List<string>();

        foreach (var row in Query("SELECT Capacity, ConfiguredClockSpeed, Speed, SMBIOSMemoryType, Manufacturer FROM Win32_PhysicalMemory"))
        {
            long cap = (long)Num(row, "Capacity");
            if (cap <= 0) continue;
            sizes.Add(cap);

            int speed = (int)Num(row, "ConfiguredClockSpeed");
            if (speed <= 0) speed = (int)Num(row, "Speed");
            speeds.Add(speed);

            types.Add(SmbiosMemoryType((int)Num(row, "SMBIOSMemoryType")));
            string mfg = Str(row, "Manufacturer");
            if (!string.IsNullOrEmpty(mfg)) brands.Add(NormalizeBrand(mfg));
        }

        if (sizes.Count == 0) return;

        double total = sizes.Sum() / 1073741824.0;
        int commonSpeed = speeds.Where(s => s > 0).GroupBy(s => s).OrderByDescending(g => g.Count())
                                .Select(g => g.Key).DefaultIfEmpty(0).First();
        string type = types.Where(t => !string.IsNullOrEmpty(t)).GroupBy(t => t).OrderByDescending(g => g.Count())
                           .Select(g => g.Key).DefaultIfEmpty("").First();
        string brand = brands.GroupBy(b => b).OrderByDescending(g => g.Count()).Select(g => g.Key).DefaultIfEmpty("").First();

        info.RamType = type;
        info.RamSpeed = commonSpeed > 0 ? $"{commonSpeed}" : "";
        info.RamBrand = brand;

        string detail = sizes.Count > 1 && sizes.Distinct().Count() == 1
            ? $"（{sizes[0] / 1073741824.0:0}GB × {sizes.Count}）"
            : $"（{sizes.Count} 条）";

        string spec = string.Join(" ", new[]
        {
            $"{total:0}GB",
            type,
            commonSpeed > 0 ? $"{commonSpeed}MHz" : "",
        }.Where(x => !string.IsNullOrWhiteSpace(x)));

        info.Memory = (string.IsNullOrEmpty(brand) ? "" : brand + " ") + spec + detail;
    }

    private static void CollectGpus(Inventory info)
    {
        foreach (var row in Query("SELECT Name, DriverVersion, AdapterRAM FROM Win32_VideoController"))
        {
            string name = Str(row, "Name");
            if (string.IsNullOrEmpty(name)) continue;
            string low = name.ToLowerInvariant();
            if (low.Contains("virtual") || low.Contains("基本显示") || low.Contains("basic display")
                || low.Contains("remote") || low.Contains("orayidd")) continue;

            info.Gpus.Add(name);
            if (string.IsNullOrEmpty(info.GpuDriver))
            {
                info.GpuDriver = Str(row, "DriverVersion");
                info.GpuVram = GpuVramBytes(name) is long bytes && bytes > 0
                    ? $"{bytes / 1073741824.0:0.#} GB"
                    : "";
            }
        }
    }

    /// <summary>
    /// WMI's AdapterRAM is a uint32, so anything above 4 GB wraps and an 8 GB
    /// card reads as 4 GB. The display class registry key carries the real QWORD.
    /// </summary>
    private static long? GpuVramBytes(string adapterName)
    {
        try
        {
            const string classKey = @"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}";
            using var root = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(classKey);
            if (root is null) return null;

            foreach (var sub in root.GetSubKeyNames())
            {
                if (sub.Length != 4 || !sub.All(char.IsDigit)) continue;
                using var key = root.OpenSubKey(sub);
                if (key is null) continue;
                string desc = (key.GetValue("DriverDesc") as string)?.Trim() ?? "";
                if (!string.Equals(desc, adapterName, StringComparison.OrdinalIgnoreCase)) continue;

                object? qword = key.GetValue("HardwareInformation.qwMemorySize");
                if (qword is long l && l > 0) return l;
                if (qword is byte[] b && b.Length == 8) return BitConverter.ToInt64(b, 0);
                if (qword is int i && i > 0) return i;
            }
        }
        catch { }
        return null;
    }

    private static void CollectDisplays(Inventory info)
    {
        int width = Native.GetSystemMetrics(0), height = Native.GetSystemMetrics(1);
        string mode = width > 0 ? $"（{width}×{height}）" : "";
        const int EDD_GET_DEVICE_INTERFACE_NAME = 0x1;

        // Walk the displays that are attached right now, then resolve each
        // vendor code (SAC2553, DEL4071...) against the stored EDID block, which
        // is the only place the real model name lives ("N50PRO IV").
        var vendors = new List<string>();
        var fallbackNames = new List<string>();

        for (int adapter = 0; ; adapter++)
        {
            var device = new Native.DISPLAY_DEVICE
            { cb = System.Runtime.InteropServices.Marshal.SizeOf<Native.DISPLAY_DEVICE>() };
            if (!Native.EnumDisplayDevicesW(null, adapter, ref device, 0)) break;
            if ((device.StateFlags & 0x1) == 0) continue; // not attached to the desktop

            for (int monitor = 0; ; monitor++)
            {
                var md = new Native.DISPLAY_DEVICE
                { cb = System.Runtime.InteropServices.Marshal.SizeOf<Native.DISPLAY_DEVICE>() };
                if (!Native.EnumDisplayDevicesW(device.DeviceName, monitor, ref md, EDD_GET_DEVICE_INTERFACE_NAME)) break;

                string name = md.DeviceString?.Trim() ?? "";
                if (!string.IsNullOrEmpty(name)) fallbackNames.Add(name);

                // "\?\DISPLAY#SAC2553#5&...#{guid}" -> "SAC2553"
                string id = md.DeviceID ?? "";
                int hash = id.IndexOf("DISPLAY#", StringComparison.OrdinalIgnoreCase);
                if (hash >= 0)
                {
                    int from = hash + 8;
                    int to = id.IndexOf('#', from);
                    if (to > from) vendors.Add(id[from..to]);
                }
            }
        }

        foreach (var vendor in Dedupe(vendors))
        {
            string? model = MonitorNameForVendor(vendor);
            info.Displays.Add((model ?? vendor) + mode);
        }

        if (info.Displays.Count == 0)
            foreach (var name in Dedupe(fallbackNames))
                info.Displays.Add(name + mode);

        if (info.Displays.Count == 0 && width > 0) info.Displays.Add($"主显示器{mode}");
    }

    /// <summary>Scans the registry for a vendor code and returns its EDID model name.</summary>
    private static string? MonitorNameForVendor(string vendor)
    {
        try
        {
            using var vendorKey = Microsoft.Win32.Registry.LocalMachine
                .OpenSubKey($@"SYSTEM\CurrentControlSet\Enum\DISPLAY\{vendor}");
            if (vendorKey is null) return null;
            foreach (var instance in vendorKey.GetSubKeyNames())
            {
                string? name = MonitorNameFromEdid(vendor, instance);
                if (!string.IsNullOrEmpty(name)) return name;
            }
        }
        catch { }
        return null;
    }

    /// <summary>Reads tag 0xFC (monitor name) out of the stored EDID block.</summary>
    private static string? MonitorNameFromEdid(string vendor, string instance)
    {
        try
        {
            using var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(
                $@"SYSTEM\CurrentControlSet\Enum\DISPLAY\{vendor}\{instance}\Device Parameters");
            if (key?.GetValue("EDID") is not byte[] edid || edid.Length < 128) return null;

            for (int off = 54; off + 18 <= 128; off += 18)
            {
                if (edid[off] != 0 || edid[off + 1] != 0 || edid[off + 2] != 0 || edid[off + 3] != 0xFC)
                    continue;

                var sb = new System.Text.StringBuilder();
                for (int i = 5; i < 18; i++)
                {
                    byte b = edid[off + i];
                    if (b == 0x0A || b == 0x00) break;
                    if (b >= 0x20) sb.Append((char)b);
                }
                string name = sb.ToString().Trim();
                if (name.Length > 1) return name;
            }
        }
        catch { }
        return null;
    }

    private static void CollectDisks(Inventory info)
    {
        foreach (var row in Query("SELECT Model, Size, InterfaceType, MediaType FROM Win32_DiskDrive"))
        {
            string model = Str(row, "Model").Trim();
            if (string.IsNullOrEmpty(model) || model.ToLowerInvariant().Contains("virtual")) continue;
            long size = (long)Num(row, "Size");
            string gb = size > 0 ? $"（{size / 1073741824.0:0}GB）" : "";
            string type = Str(row, "MediaType").Contains("SSD", StringComparison.OrdinalIgnoreCase) ? " · SSD" : "";
            info.Disks.Add(model + gb + type);
        }
    }

    private static void CollectSound(Inventory info)
    {
        foreach (var row in Query("SELECT Name FROM Win32_SoundDevice"))
        {
            string name = Str(row, "Name").Trim();
            if (string.IsNullOrEmpty(name)) continue;
            if (name.Contains("Virtual", StringComparison.OrdinalIgnoreCase)
                || name.Contains("VB-Audio", StringComparison.OrdinalIgnoreCase)
                || name.Contains("Steam Streaming", StringComparison.OrdinalIgnoreCase)) continue;
            info.Sound.Add(name);
        }
    }

    private static void CollectNet(Inventory info)
    {
        foreach (var row in Query("SELECT Name, PNPDeviceID FROM Win32_NetworkAdapter"))
        {
            string name = Str(row, "Name").Trim();
            string pnp = Str(row, "PNPDeviceID");
            if (string.IsNullOrEmpty(name)) continue;
            if (pnp.StartsWith("ROOT\\", StringComparison.OrdinalIgnoreCase)) continue;

            string low = name.ToLowerInvariant();
            if (new[] { "wan miniport", "virtual", "vmware", "bluetooth", "tap-", "loopback",
                        "kernel debug", "wsl", "vethernet" }.Any(k => low.Contains(k))) continue;

            info.Net.Add(name);
        }
    }

    // ------------------------------------------------------------------ text

    private static readonly string[] CnDigits = { "零", "一", "二", "三", "四", "五", "六", "七", "八", "九" };

    public static string CnNum(int n)
    {
        if (n <= 0) return n.ToString();
        if (n < 10) return CnDigits[n];
        if (n == 10) return "十";
        if (n < 20) return "十" + CnDigits[n % 10];
        if (n % 10 == 0) return CnDigits[n / 10] + "十";
        return CnDigits[n / 10] + "十" + CnDigits[n % 10];
    }

    public static string FriendlyCpu(string raw, int cores)
    {
        if (string.IsNullOrEmpty(raw)) return "";
        string name = raw.Replace("(R)", "").Replace("(TM)", "").Replace("  ", " ").Trim();
        string low = name.ToLowerInvariant();

        if (low.Contains("intel"))
        {
            name = name.Replace("Intel Core ", "").Replace("Intel ", "");
            int gen = 0;
            int idx = name.ToLowerInvariant().IndexOf("th gen", StringComparison.Ordinal);
            if (idx > 0 && int.TryParse(name[..idx].Trim(), out int g))
            {
                gen = g;
                name = name[(idx + 6)..].Trim();
            }
            // No core count in the product name: the sheet shows "10 核 16 线程"
            // on its own line, and "十核" next to it read as a duplicate.
            string genText = gen > 0 ? $"{CnNum(gen)}代" : "";
            return $"英特尔 {genText}酷睿 {name}".Replace("  ", " ").Trim();
        }

        if (low.Contains("amd") || low.Contains("ryzen"))
        {
            return $"AMD {name.Replace("AMD ", "")}".Trim();
        }

        return name;
    }

    public static string BrandOf(string mfg)
    {
        string low = (mfg ?? "").ToLowerInvariant();
        if (low.Contains("asustek") || low.Contains("asus")) return "华硕";
        if (low.Contains("gigabyte")) return "技嘉";
        if (low.Contains("micro-star") || low.Contains("msi")) return "微星";
        if (low.Contains("asrock")) return "华擎";
        return mfg ?? "";
    }

    private static string NormalizeBrand(string mfg)
    {
        string low = mfg.ToLowerInvariant();
        if (low.Contains("kingston")) return "金士顿";
        if (low.Contains("samsung")) return "三星";
        if (low.Contains("micron") || low.Contains("crucial")) return "美光";
        if (low.Contains("hynix")) return "海力士";
        if (low.Contains("corsair")) return "海盗船";
        if (low.Contains("g.skill") || low.Contains("gskill")) return "芝奇";
        if (low.Contains("adata")) return "威刚";
        return mfg.Trim();
    }

    private static string SmbiosMemoryType(int type) => type switch
    {
        20 => "DDR",
        21 => "DDR2",
        24 => "DDR3",
        26 => "DDR4",
        34 => "DDR5",
        35 => "LPDDR5",
        _ => "",
    };

    private static string OsSummaryText()
    {
        try
        {
            string product = Reg(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion", "ProductName");
            string display = Reg(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion", "DisplayVersion");
            string build = Reg(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion", "CurrentBuild");
            string arch = Environment.Is64BitProcess ? "64位" : "32位";
            // Win11 keeps ProductName = "Windows 10 Pro"; the build number is
            // the only reliable way to tell them apart.
            if (int.TryParse(build, out int buildNo) && buildNo >= 22000)
                product = product.Replace("Windows 10", "Windows 11");

            string text = product;
            if (!string.IsNullOrEmpty(display)) text += " " + display;
            if (!string.IsNullOrEmpty(build)) text += " · Build " + build;
            return $"{text} {arch}".Trim();
        }
        catch { return "Windows"; }
    }

    // ------------------------------------------------------------------ wmi

    /// <summary>Last WMI failure, surfaced by --selftest instead of being swallowed.</summary>
    public static string? LastError { get; private set; }

    private static IEnumerable<ManagementObject> Query(string wql)
    {
        ManagementObjectCollection? results = null;
        try { results = new ManagementObjectSearcher(wql).Get(); }
        catch (Exception ex)
        {
            var inner = ex.InnerException;
            LastError = ex.GetType().Name + ": " + ex.Message +
                        (inner is null ? "" : " << " + inner.GetType().Name + ": " + inner.Message);
            yield break;
        }

        foreach (ManagementObject mo in results)
        {
            yield return mo;
            mo.Dispose();
        }
    }

    private static string Str(ManagementObject row, string prop)
    {
        try { return row[prop]?.ToString() ?? ""; } catch { return ""; }
    }

    private static double Num(ManagementObject row, string prop)
    {
        try
        {
            object? v = row[prop];
            return v is null ? 0 : Convert.ToDouble(v);
        }
        catch { return 0; }
    }

    private static string Reg(string path, string name)
    {
        try
        {
            using var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(path);
            return (key?.GetValue(name) as string)?.Trim() ?? "";
        }
        catch { return ""; }
    }

    private static List<string> Dedupe(List<string> input)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var output = new List<string>();
        foreach (var s in input)
            if (!string.IsNullOrWhiteSpace(s) && seen.Add(s.Trim())) output.Add(s.Trim());
        return output;
    }
}
