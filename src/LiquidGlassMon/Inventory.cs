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

    // Structured copies of the same facts, for the inventory grid. The strings
    // above are pre-formatted for the panel strip; these are what a card can
    // split into "title" and "detail" without guessing at separators.
    public string OsText { get; set; } = "";       // Windows 11 专业版 23H2
    public string OsBuild { get; set; } = "";      // 22631.6199
    public string OsBits { get; set; } = "";       // 64 位
    public string ChassisKind { get; set; } = "";  // 台式电脑 / 笔记本
    public string BoardProduct { get; set; } = "";
    public string BoardVendor { get; set; } = "";
    public string Chipset { get; set; } = "";      // Intel B660
    public string BiosVersion { get; set; } = "";
    public string BiosDate { get; set; } = "";
    public string CpuTopology { get; set; } = "";  // 10 核 (6P+4E) · 16 线程 (12P+4E)
    public double RamTotalGb { get; set; }
    public int RamCount { get; set; }
    public int RamSpeedMt { get; set; }
    public string RamChannels { get; set; } = "";  // 双通道
    public string RamPart { get; set; } = "";
    public List<string> RamModules { get; set; } = new();
    public List<DiskInfo> DiskItems { get; set; } = new();
    public string DisplayMode { get; set; } = "";   // 1920 × 1080 · 165 Hz
    public string DisplaySize { get; set; } = "";   // 24.5 英寸

    public sealed record DiskInfo(string Model, double SizeGb, bool Ssd);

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
            CollectChipset(info);
            CollectMemory(info);
            CollectGpus(info);
            CollectDisplays(info);
            CollectDisks(info);
            CollectSound(info);
            CollectNet(info);
            info.OsSummary = OsSummaryText(info);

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
        info.CpuTopology = TopologyText(info.CpuCores, info.CpuThreads);
    }

    /// <summary>
    /// "10 核 (6P+4E) · 16 线程 (12P+4E)" on a hybrid CPU. WMI only knows
    /// totals, so the split comes from the CPU sets Windows maintains: the
    /// class with two threads per core is the P-core class.
    /// </summary>
    private static string TopologyText(int cores, int threads)
    {
        string plain = cores > 0 ? $"{cores} 核 · {threads} 线程" : "";

        var sets = CpuSets();
        if (sets.Count == 0) return plain;

        var classes = sets.GroupBy(s => s.Efficiency).ToList();
        if (classes.Count != 2) return plain;

        var stats = classes.Select(g => new
        {
            Class = g.Key,
            Cores = g.Select(s => (s.Group, s.Core)).Distinct().Count(),
            Threads = g.Count(),
        }).ToList();

        var p = stats.OrderByDescending(s => (double)s.Threads / Math.Max(1, s.Cores)).First();
        var e = stats.First(s => s.Class != p.Class);
        if (p.Threads <= p.Cores) return plain; // no SMT: not a hybrid split we can trust

        return $"{cores} 核 ({p.Cores}P+{e.Cores}E) · {threads} 线程 ({p.Threads}P+{e.Threads}E)";
    }

    private sealed record CpuSet(byte Efficiency, byte Core, short Group);

    private static List<CpuSet> CpuSets()
    {
        var list = new List<CpuSet>();
        try
        {
            Native.GetSystemCpuSetInformation(IntPtr.Zero, 0, out int length, IntPtr.Zero, 0);
            if (length <= 0) length = 8192;

            IntPtr buf = System.Runtime.InteropServices.Marshal.AllocHGlobal(length);
            try
            {
                if (!Native.GetSystemCpuSetInformation(buf, length, out length, IntPtr.Zero, 0)) return list;

                int off = 0;
                while (off + 24 <= length)
                {
                    int size = System.Runtime.InteropServices.Marshal.ReadInt32(buf, off);
                    if (size < 24) break;
                    int type = System.Runtime.InteropServices.Marshal.ReadInt32(buf, off + 4);
                    if (type == 0)
                    {
                        short group = System.Runtime.InteropServices.Marshal.ReadInt16(buf, off + 12);
                        byte core = System.Runtime.InteropServices.Marshal.ReadByte(buf, off + 15);
                        byte eff = System.Runtime.InteropServices.Marshal.ReadByte(buf, off + 18);
                        list.Add(new CpuSet(eff, core, group));
                    }
                    off += size;
                }
            }
            finally { System.Runtime.InteropServices.Marshal.FreeHGlobal(buf); }
        }
        catch { }
        return list;
    }

    /// <summary>
    /// The chipset name only exists as a marketing string, so it is resolved
    /// from the LPC/eSPI bridge's PCI device id. Unknown ids yield "" - better
    /// an absent line than a wrong chipset.
    /// </summary>
    private static void CollectChipset(Inventory info)
    {
        try
        {
            using var root = Microsoft.Win32.Registry.LocalMachine
                .OpenSubKey(@"SYSTEM\CurrentControlSet\Enum\PCI");
            if (root is null) return;

            foreach (var instance in root.GetSubKeyNames())
            {
                if (!instance.StartsWith("VEN_", StringComparison.OrdinalIgnoreCase)) continue;

                int at = instance.IndexOf("DEV_", StringComparison.OrdinalIgnoreCase);
                if (at < 0 || at + 8 > instance.Length) continue;

                using var devKey = root.OpenSubKey(instance);
                if (devKey is null) continue;

                // CompatibleIDs sits on the instance keys ("3&11583659&0&F8"), not
                // on the VEN_/DEV_ key above them.
                foreach (var child in devKey.GetSubKeyNames())
                {
                    using var inst = devKey.OpenSubKey(child);
                    if (inst?.GetValue("CompatibleIDs") is not string[] ids) continue;
                    if (!ids.Any(id => id.IndexOf("CC_0601", StringComparison.OrdinalIgnoreCase) >= 0)) continue;

                    info.Chipset = PchName(instance.Substring(at + 4, 4));
                    return;
                }
            }
        }
        catch { }
    }

    /// <summary>PCH ids per pci.ids; Intel 600/700-series only.</summary>
    private static string PchName(string device) => device.ToUpperInvariant() switch
    {
        "7A84" => "Intel Z690",
        "7A85" => "Intel H670",
        "7A86" => "Intel B660",
        "7A87" => "Intel H610",
        "7A04" => "Intel Z790",
        "7A06" => "Intel B760",
        _ => "",
    };

    private static void CollectBoardAndModel(Inventory info)
    {
        string prod = Reg(@"HARDWARE\DESCRIPTION\System\BIOS", "BaseBoardProduct");
        string maker = Reg(@"HARDWARE\DESCRIPTION\System\BIOS", "BaseBoardManufacturer");
        if (!string.IsNullOrEmpty(prod)) info.Board = $"{BrandOf(maker)} {prod}".Trim();
        info.BoardProduct = prod;
        info.BoardVendor = maker;
        info.BiosVersion = Reg(@"HARDWARE\DESCRIPTION\System\BIOS", "BIOSVersion");
        info.BiosDate = Reg(@"HARDWARE\DESCRIPTION\System\BIOS", "BIOSReleaseDate");

        string sysProd = Reg(@"HARDWARE\DESCRIPTION\System\BIOS", "SystemProductName");
        string sysMaker = Reg(@"HARDWARE\DESCRIPTION\System\BIOS", "SystemManufacturer");
        string kind = "台式电脑";
        foreach (var row in Query("SELECT PCSystemType FROM Win32_ComputerSystem"))
        {
            if ((int)Num(row, "PCSystemType") == 2) kind = "笔记本";
            break;
        }
        info.ChassisKind = kind;
        if (!string.IsNullOrEmpty(sysProd)) info.Model = $"{BrandOf(sysMaker)} {sysProd} {kind}".Trim();
    }

    private static void CollectMemory(Inventory info)
    {
        var sizes = new List<long>();
        var speeds = new List<int>();
        var types = new List<string>();
        var brands = new List<string>();
        var parts = new List<string>();
        var slots = new List<string>();
        var modules = new List<(string Brand, string Type, int Speed, long Size)>();

        foreach (var row in Query("SELECT Capacity, ConfiguredClockSpeed, Speed, SMBIOSMemoryType, Manufacturer, PartNumber, DeviceLocator FROM Win32_PhysicalMemory"))
        {
            long cap = (long)Num(row, "Capacity");
            if (cap <= 0) continue;
            sizes.Add(cap);

            int speed = (int)Num(row, "ConfiguredClockSpeed");
            if (speed <= 0) speed = (int)Num(row, "Speed");
            speeds.Add(speed);

            string type = SmbiosMemoryType((int)Num(row, "SMBIOSMemoryType"));
            types.Add(type);
            string mfg = Str(row, "Manufacturer");
            string brand = string.IsNullOrEmpty(mfg) ? "" : NormalizeBrand(mfg);
            if (!string.IsNullOrEmpty(brand)) brands.Add(brand);

            string part = Str(row, "PartNumber").Trim();
            if (part.Length > 0) parts.Add(part);
            string slot = Str(row, "DeviceLocator");
            if (slot.Length > 0) slots.Add(slot);

            modules.Add((brand, type, speed, cap));
        }

        if (sizes.Count == 0) return;

        double total = sizes.Sum() / 1073741824.0;
        int commonSpeed = speeds.Where(s => s > 0).GroupBy(s => s).OrderByDescending(g => g.Count())
                                .Select(g => g.Key).DefaultIfEmpty(0).First();
        string type2 = types.Where(t => !string.IsNullOrEmpty(t)).GroupBy(t => t).OrderByDescending(g => g.Count())
                           .Select(g => g.Key).DefaultIfEmpty("").First();
        string brand2 = brands.GroupBy(b => b).OrderByDescending(g => g.Count()).Select(g => g.Key).DefaultIfEmpty("").First();

        info.RamType = type2;
        info.RamSpeed = commonSpeed > 0 ? $"{commonSpeed}" : "";
        info.RamBrand = brand2;
        info.RamTotalGb = total;
        info.RamCount = sizes.Count;
        info.RamSpeedMt = commonSpeed;
        info.RamPart = parts.GroupBy(p => p).OrderByDescending(g => g.Count())
                            .Select(g => g.Key).FirstOrDefault() ?? "";

        // "Controller0-ChannelA-DIMM0" on Intel: one controller per channel, so
        // the distinct controller index is the channel count. AMD names slots
        // A1/B1 instead, and there this stays empty on purpose.
        int channels = slots.Select(ControllerIndex).Where(i => i >= 0).Distinct().Count();
        info.RamChannels = channels >= 2 ? "双通道" : channels == 1 ? "单通道" : "";

        string detail = sizes.Count > 1 && sizes.Distinct().Count() == 1
            ? $"（{sizes[0] / 1073741824.0:0}GB × {sizes.Count}）"
            : $"（{sizes.Count} 条）";

        string spec = string.Join(" ", new[]
        {
            $"{total:0}GB",
            type2,
            commonSpeed > 0 ? $"{commonSpeed}MHz" : "",
        }.Where(x => !string.IsNullOrWhiteSpace(x)));

        info.Memory = (string.IsNullOrEmpty(brand2) ? "" : brand2 + " ") + spec + detail;

        // One line per distinct module specification, capacity included: a
        // mixed kit should not read as "4 条 16GB" when it is 2×16 + 2×8.
        foreach (var group in modules
                     .GroupBy(m => (m.Brand, m.Type, m.Speed, m.Size))
                     .OrderByDescending(g => g.Key.Size))
        {
            string one = string.Join(" ", new[]
            {
                group.Key.Brand,
                string.IsNullOrEmpty(group.Key.Type) ? "" : group.Key.Type +
                    (group.Key.Speed > 0 ? $"-{group.Key.Speed}" : ""),
            }.Where(s => !string.IsNullOrWhiteSpace(s)));
            string cap = $"{group.Key.Size / 1073741824.0:0} GB";
            info.RamModules.Add($"{one} · {cap}" + (group.Count() > 1 ? $" × {group.Count()}" : ""));
        }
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
            var (model, wcm, hcm) = MonitorEdid(vendor);
            info.Displays.Add(model ?? vendor);
            if (string.IsNullOrEmpty(info.DisplaySize) && wcm > 0 && hcm > 0)
            {
                double inches = Math.Sqrt((double)wcm * wcm + (double)hcm * hcm) / 2.54;
                info.DisplaySize = $"{inches:0.#} 英寸";
            }
        }

        if (info.Displays.Count == 0)
            info.Displays.AddRange(Dedupe(fallbackNames));

        if (info.Displays.Count == 0 && width > 0) info.Displays.Add("主显示器");

        // Current mode comes from the adapter: EnumDisplaySettings would need a
        // DEVMODE marshalled per monitor for the same two numbers.
        foreach (var row in Query("SELECT CurrentHorizontalResolution, CurrentVerticalResolution, CurrentRefreshRate FROM Win32_VideoController"))
        {
            int rw = (int)Num(row, "CurrentHorizontalResolution");
            int rh = (int)Num(row, "CurrentVerticalResolution");
            int hz = (int)Num(row, "CurrentRefreshRate");
            if (rw <= 0 || rh <= 0) continue;
            info.DisplayMode = $"{rw} × {rh}" + (hz > 0 ? $" · {hz} Hz" : "");
            break;
        }

        if (string.IsNullOrEmpty(info.DisplayMode) && width > 0)
            info.DisplayMode = $"{width} × {height}";
    }

    /// <summary>Scans the registry for a vendor code and returns its EDID name and size.</summary>
    private static (string? Name, int WidthCm, int HeightCm) MonitorEdid(string vendor)
    {
        try
        {
            using var vendorKey = Microsoft.Win32.Registry.LocalMachine
                .OpenSubKey($@"SYSTEM\CurrentControlSet\Enum\DISPLAY\{vendor}");
            if (vendorKey is null) return (null, 0, 0);
            foreach (var instance in vendorKey.GetSubKeyNames())
            {
                var edid = EdidFor(vendor, instance);
                if (edid is not null) return edid.Value;
            }
        }
        catch { }
        return (null, 0, 0);
    }

    /// <summary>Reads tag 0xFC (monitor name) and the physical size out of the stored EDID block.</summary>
    private static (string? Name, int WidthCm, int HeightCm)? EdidFor(string vendor, string instance)
    {
        try
        {
            using var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(
                $@"SYSTEM\CurrentControlSet\Enum\DISPLAY\{vendor}\{instance}\Device Parameters");
            if (key?.GetValue("EDID") is not byte[] edid || edid.Length < 128) return null;

            // bytes 21/22: horizontal / vertical size in centimetres; 0 means
            // the panel did not report a physical size (common on laptops).
            int widthCm = edid[21], heightCm = edid[22];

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
                return (name.Length > 1 ? name : null, widthCm, heightCm);
            }
            return (null, widthCm, heightCm);
        }
        catch { }
        return null;
    }

    private static void CollectDisks(Inventory info)
    {
        // Win32_DiskDrive answers "Fixed hard disk media" for an NVMe drive, so
        // the media type has to come from the Storage namespace instead.
        var ssdSizes = SsdSizes();

        foreach (var row in Query("SELECT Model, Size, InterfaceType, MediaType FROM Win32_DiskDrive"))
        {
            string model = Str(row, "Model").Trim();
            if (string.IsNullOrEmpty(model) || model.ToLowerInvariant().Contains("virtual")) continue;
            long size = (long)Num(row, "Size");
            string gb = size > 0 ? $"（{size / 1073741824.0:0}GB）" : "";
            bool ssd = Str(row, "MediaType").Contains("SSD", StringComparison.OrdinalIgnoreCase)
                       || ssdSizes.Any(bytes => size > 0 && Math.Abs(bytes - size) <= size * 0.02);
            string type = ssd ? " · SSD" : "";
            info.Disks.Add(model + gb + type);
            info.DiskItems.Add(new DiskInfo(model, size > 0 ? size / 1073741824.0 : 0, ssd));
        }
    }

    /// <summary>Sizes of the drives the storage stack reports as solid state.</summary>
    private static List<long> SsdSizes()
    {
        var sizes = new List<long>();
        try
        {
            var scope = new ManagementScope(@"\\.\ROOT\Microsoft\Windows\Storage");
            using var searcher = new ManagementObjectSearcher(
                scope, new ObjectQuery("SELECT MediaType, Size FROM MSFT_PhysicalDisk"));
            foreach (ManagementObject row in searcher.Get())
            {
                if ((int)Num(row, "MediaType") == 4) sizes.Add((long)Num(row, "Size"));
                row.Dispose();
            }
        }
        catch { }
        return sizes;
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

    /// <summary>"Controller1-ChannelA-DIMM0" -> 1; anything else -> -1.</summary>
    private static int ControllerIndex(string slot)
    {
        int at = slot.IndexOf("Controller", StringComparison.OrdinalIgnoreCase);
        if (at < 0 || at + 11 > slot.Length) return -1;
        char c = slot[at + 10];
        return char.IsDigit(c) ? c - '0' : -1;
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

    private static string OsSummaryText(Inventory info)
    {
        try
        {
            string product = Reg(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion", "ProductName");
            string display = Reg(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion", "DisplayVersion");
            string build = Reg(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion", "CurrentBuild");
            int ubr = RegDword(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion", "UBR");
            string arch = Environment.Is64BitProcess ? "64位" : "32位";
            // Win11 keeps ProductName = "Windows 10 Pro"; the build number is
            // the only reliable way to tell them apart.
            if (int.TryParse(build, out int buildNo) && buildNo >= 22000)
                product = product.Replace("Windows 10", "Windows 11");

            // "22631" alone hides the patch level; GitHub's own issue text and
            // every support forum quote "22631.6199", so expose the UBR too.
            info.OsText = $"{product} {display}".Trim();
            info.OsBuild = string.IsNullOrEmpty(build)
                ? ""
                : ubr > 0 ? $"{build}.{ubr}" : build;
            info.OsBits = Environment.Is64BitProcess ? "64 位" : "32 位";

            string text = product;
            if (!string.IsNullOrEmpty(display)) text += " " + display;
            if (!string.IsNullOrEmpty(build)) text += " · Build " + build;
            return $"{text} {arch}".Trim();
        }
        catch
        {
            info.OsText = "Windows";
            return "Windows";
        }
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

    private static int RegDword(string path, string name)
    {
        try
        {
            using var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(path);
            return key?.GetValue(name) is int value ? value : 0;
        }
        catch { return 0; }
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
