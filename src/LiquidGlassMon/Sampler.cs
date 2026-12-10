// The sampling thread. Everything here is either a Windows counter or the LHM
// library - no child processes, no PowerShell, no WMI round-trip on the hot path
// (the Python build shelled out to powershell.exe for GPU load and thermal zones
// on every tick, which is where most of its latency and CPU came from).
using System.Diagnostics;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Principal;
using Microsoft.Win32;

namespace LiquidGlassMon;

internal sealed class Sampler : IDisposable
{
    private readonly LhmReader _lhm = new();
    private Thread? _thread;
    private volatile bool _stop;

    private long _prevIdle, _prevTotal;
    private readonly Dictionary<int, TimeSpan> _prevProcCpu = new();
    private DateTime _prevProcAt = DateTime.MinValue;
    private NetworkInterface? _nic;
    private long _prevRecv, _prevSent;
    private DateTime _prevNetAt = DateTime.MinValue;
    private int? _pingMs;
    private DateTime _pingAt = DateTime.MinValue;
    private volatile bool _pinging;

    private int _cores = Math.Max(1, Environment.ProcessorCount);
    private int _tick;

    public double Interval { get; set; } = 1.0;
    public Snapshot Current { get; private set; } = new();
    public event Action<Snapshot>? Sampled;

    public bool LhmReady => _lhm.Ready;
    public string? LhmFailure => _lhm.Failure;

    /// <summary>Whether the PawnIO kernel driver is present, for --selftest.</summary>
    public bool PawnIoInstalled => _lhm.PawnIoInstalled;

    /// <summary>Whether the build carries the embedded driver installer.</summary>
    public bool PawnIoBundled => PawnIoInstaller.IsBundled;

    /// <summary>Outcome of the last install attempt, for --selftest.</summary>
    public DriverInstallResult DriverResult { get; private set; } = DriverInstallResult.NotAttempted;

    /// <summary>Human-readable reason when an install attempt failed.</summary>
    public string DriverMessage => _driverMessage;

    private volatile bool _driverInstalling;
    private volatile bool _probed;
    private string _driverMessage = "";

    public static bool IsAdmin
    {
        get
        {
            try
            {
                using var id = WindowsIdentity.GetCurrent();
                return new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator);
            }
            catch { return false; }
        }
    }

    private readonly string _cpuName = RegistryText(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0", "ProcessorNameString");
    private readonly string _boardName = BoardFromRegistry();
    private readonly string _osName = OsLabel();

    public void Start()
    {
        if (_thread is not null) return;
        _thread = new Thread(Loop) { IsBackground = true, Name = "sampler", Priority = ThreadPriority.BelowNormal };
        _thread.Start();
    }

    private void Loop()
    {
        // First frame from Windows counters and WMI only: the panel is on screen
        // by now and should never sit blank while the driver work below happens.
        Current = SampleOnce();
        Sampled?.Invoke(Current);

        // A first run on a clean machine has no PawnIO driver, and without it the
        // whole temperature half of the panel reads as "--". The official setup
        // binary is embedded, so install it here, before the sensor layer opens -
        // one download, no separate driver step for the user.
        InstallDriverIfMissing();

        // The driver probe is slow (~3s); the panel simply shows "--" for
        // temperatures until this returns.
        _lhm.Open();

        while (!_stop)
        {
            try
            {
                var snap = SampleOnce();
                Current = snap;
                Sampled?.Invoke(snap);
            }
            catch { }

            int wait = (int)Math.Clamp(Interval * 1000, 300, 5000);
            for (int slept = 0; slept < wait && !_stop; slept += 50) Thread.Sleep(50);
        }
    }

    /// <summary>Blocking one-shot used by --selftest; opens the driver synchronously.</summary>
    public Snapshot SelfTest()
    {
        // Diagnostics report, they do not repair: installing a kernel driver as a
        // side effect of "--selftest" would be a surprise. Just record that the
        // probe ran so the report describes a known state.
        _probed = true;
        _lhm.Open();
        return SampleOnce();
    }

    /// <summary>
    /// Runs the embedded PawnIO installer when the driver is absent, publishing a
    /// frame before and after so the panel can say what it is waiting for.
    /// </summary>
    private void InstallDriverIfMissing()
    {
        try
        {
            // Deliberately the registry check rather than the sensor library's
            // flag: that flag is memoised on first use, so touching it here would
            // make the run that installed the driver report it missing until the
            // next launch.
            if (PawnIoInstaller.IsPackageInstalled() || !PawnIoInstaller.IsBundled)
            {
                DriverResult = PawnIoInstaller.IsPackageInstalled()
                    ? DriverInstallResult.AlreadyInstalled
                    : DriverInstallResult.NotBundled;
                return;
            }

            _driverInstalling = true;
            try
            {
                Current = SampleOnce();
                Sampled?.Invoke(Current);

                DriverResult = PawnIoInstaller.Ensure(out _driverMessage);
            }
            finally
            {
                _driverInstalling = false;
            }
        }
        finally
        {
            _probed = true;
        }
    }

    /// <summary>
    /// Like <see cref="SelfTest"/>, but keeps sampling for a couple of intervals.
    /// Delta-based metrics (CPU load, network rate, per-process CPU) are zero on
    /// the very first pass because there is nothing to compare against, and Ping
    /// resolves asynchronously - exported frames would otherwise show 0.0 KB/s
    /// and "Ping --".
    /// </summary>
    public Snapshot SelfTestStable(int passes = 3, int intervalMs = 900)
    {
        _probed = true;
        _lhm.Open();
        var snap = SampleOnce();
        for (int i = 1; i < passes; i++)
        {
            Thread.Sleep(intervalMs);
            snap = SampleOnce();
        }
        return snap;
    }

    /// <summary>Duration of the last sampling pass, in ms (diagnostics only).</summary>
    public double LastSampleMs { get; private set; }

    private Snapshot SampleOnce()
    {
        var clock = Stopwatch.StartNew();
        try { return SampleOnceCore(); }
        finally { LastSampleMs = clock.Elapsed.TotalMilliseconds; }
    }

    private Snapshot SampleOnceCore()
    {
        var s = new Snapshot
        {
            Time = DateTime.Now,
            CpuName = _cpuName,
            BoardName = _boardName,
            OsName = _osName,
            Elevated = IsAdmin,
            CpuThreads = _cores,
            CpuCores = _cores / 2,

            // Until the probe has actually run, "missing driver" is a guess, and
            // guessing makes the first frame accuse the machine of a fault it
            // does not have.
            Driver = !_probed ? DriverState.Unknown
                   : _driverInstalling ? DriverState.Installing
                   : _lhm.PawnIoInstalled ? DriverState.Ready
                   : DriverResult == DriverInstallResult.RebootRequired ? DriverState.NeedsReboot
                   : DriverState.Missing,
        };

        ReadCpuLoad(s);
        ReadMemory(s);
        ReadDisk(s);
        ReadNetwork(s);
        ReadLhm(s);

        // Enumerating ~300 processes is the single most expensive step of a
        // tick; every other tick is plenty for a "top memory" list and halves
        // the idle CPU cost.
        if (_tick++ % 2 == 0) ReadProcesses(s);
        else s.Processes = Current.Processes;

        MaybePing();

        s.PingMs = _pingMs;
        s.UptimeHours = Native.GetTickCount64() / 3_600_000.0;
        return s;
    }

    private void ReadCpuLoad(Snapshot s)
    {
        try
        {
            if (Native.GetSystemTimes(out long idle, out long kernel, out long user))
            {
                long total = kernel + user; // kernel time already includes idle
                if (_prevTotal != 0)
                {
                    long dIdle = idle - _prevIdle;
                    long dTotal = total - _prevTotal;
                    if (dTotal > 0)
                        s.CpuLoad = Math.Clamp(100.0 * (1 - (double)dIdle / dTotal), 0, 100);
                }
                _prevIdle = idle;
                _prevTotal = total;
            }

            int mhz = Native.CpuMhz(_cores);
            if (mhz > 0) s.CpuClockMhz = mhz;
        }
        catch { }
    }

    private static void ReadMemory(Snapshot s)
    {
        try
        {
            var ms = new Native.MEMORYSTATUSEX { dwLength = (uint)System.Runtime.InteropServices.Marshal.SizeOf<Native.MEMORYSTATUSEX>() };
            if (!Native.GlobalMemoryStatusEx(ref ms)) return;
            s.RamLoad = ms.dwMemoryLoad;
            s.RamTotalGb = ms.ullTotalPhys / 1073741824.0;
            s.RamUsedGb = (ms.ullTotalPhys - ms.ullAvailPhys) / 1073741824.0;
        }
        catch { }
    }

    private static void ReadDisk(Snapshot s)
    {
        try
        {
            string root = (Environment.GetEnvironmentVariable("SystemDrive") ?? "C:") + "\\";
            var drive = new DriveInfo(root);
            s.DiskName = drive.Name.TrimEnd('\\');
            s.DiskTotalGb = drive.TotalSize / 1073741824.0;
            s.DiskFreeGb = drive.AvailableFreeSpace / 1073741824.0;
        }
        catch { }
    }

    private void ReadNetwork(Snapshot s)
    {
        try
        {
            _nic ??= PickNic();
            if (_nic is null || _nic.OperationalStatus != OperationalStatus.Up) { _nic = PickNic(); }
            if (_nic is null) return;

            s.NetName = _nic.Name;
            var stats = _nic.GetIPv4Statistics();
            long recv = stats.BytesReceived, sent = stats.BytesSent;
            var now = DateTime.UtcNow;

            if (_prevNetAt != DateTime.MinValue)
            {
                double dt = Math.Max(0.2, (now - _prevNetAt).TotalSeconds);
                s.NetDownBps = Math.Max(0, (recv - _prevRecv) / dt);
                s.NetUpBps = Math.Max(0, (sent - _prevSent) / dt);
            }
            _prevRecv = recv; _prevSent = sent; _prevNetAt = now;
        }
        catch { }
    }

    private static NetworkInterface? PickNic()
    {
        try
        {
            NetworkInterface? best = null;
            long bestTraffic = -1;
            foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (nic.OperationalStatus != OperationalStatus.Up) continue;
                if (nic.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel) continue;

                string low = nic.Name.ToLowerInvariant() + " " + nic.Description.ToLowerInvariant();
                if (new[] { "virtual", "vmware", "loopback", "tap-", "wsl", "hyper-v",
                            "vethernet", "bluetooth", "vpn", "oray" }
                    .Any(k => low.Contains(k))) continue;

                var st = nic.GetIPv4Statistics();
                long traffic = st.BytesReceived + st.BytesSent;
                if (traffic > bestTraffic) { bestTraffic = traffic; best = nic; }
            }
            return best;
        }
        catch { return null; }
    }

    private void ReadLhm(Snapshot s)
    {
        _lhm.Read(s);
        if (s.CpuClockMhz is null)
        {
            int mhz = Native.CpuMhz(_cores);
            if (mhz > 0) s.CpuClockMhz = mhz;
        }
    }

    private void ReadProcesses(Snapshot s)
    {
        var now = DateTime.UtcNow;
        double elapsed = _prevProcAt == DateTime.MinValue ? 0 : (now - _prevProcAt).TotalSeconds;
        _prevProcAt = now;

        var groups = new Dictionary<string, ProcessAgg>(StringComparer.OrdinalIgnoreCase);
        var next = new Dictionary<int, TimeSpan>();

        foreach (var p in Process.GetProcesses())
        {
            try
            {
                string name = p.ProcessName;
                int pid = p.Id;
                long mem = p.WorkingSet64;
                TimeSpan cpu = p.TotalProcessorTime;

                if (!groups.TryGetValue(name, out var agg))
                    groups[name] = agg = new ProcessAgg();

                agg.MemMb += mem / 1048576.0;
                agg.Pid = pid;

                next[pid] = cpu;
                if (elapsed > 0.2 && _prevProcCpu.TryGetValue(pid, out var prev))
                {
                    double pct = (cpu - prev).TotalSeconds / elapsed / _cores * 100.0;
                    if (pct > 0) agg.Cpu += pct;
                }
            }
            catch { /* access denied on system processes is expected */ }
            finally { p.Dispose(); }
        }

        _prevProcCpu.Clear();
        foreach (var kv in next) _prevProcCpu[kv.Key] = kv.Value;

        s.Processes = groups
            .Select(kv => new ProcessRow { Name = kv.Key, Pid = kv.Value.Pid, MemMb = kv.Value.MemMb, Cpu = kv.Value.Cpu })
            .OrderByDescending(r => r.MemMb)
            .Take(24)
            .ToList();
    }

    private void MaybePing()
    {
        if (_pinging) return;
        if ((DateTime.UtcNow - _pingAt).TotalSeconds < 5) return;
        _pingAt = DateTime.UtcNow;
        _pinging = true;

        _ = Task.Run(async () =>
        {
            try
            {
                using var ping = new Ping();
                var reply = await ping.SendPingAsync("223.5.5.5", 1200).ConfigureAwait(false);
                _pingMs = reply.Status == IPStatus.Success ? (int)reply.RoundtripTime : null;
            }
            catch { _pingMs = null; }
            finally { _pinging = false; }
        });
    }

    // ---------------------------------------------------------------- identity

    private static string RegistryText(string path, string name)
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(path);
            return (key?.GetValue(name) as string)?.Trim() ?? "";
        }
        catch { return ""; }
    }

    private static string BoardFromRegistry()
    {
        string product = RegistryText(@"HARDWARE\DESCRIPTION\System\BIOS", "BaseBoardProduct");
        string maker = RegistryText(@"HARDWARE\DESCRIPTION\System\BIOS", "BaseBoardManufacturer");
        if (string.IsNullOrEmpty(product)) return "";
        return $"{Inventory.BrandOf(maker)} {product}".Trim();
    }

    private static string OsLabel()
    {
        try
        {
            string product = RegistryText(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion", "ProductName");
            string display = RegistryText(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion", "DisplayVersion");
            string arch = Environment.Is64BitProcess ? "64位" : "32位";
            if (string.IsNullOrEmpty(product)) product = "Windows";
            if (!string.IsNullOrEmpty(display)) product = $"{product} {display}";
            return $"{product} {arch}".Replace("Windows 10 ", "Windows 10 ");
        }
        catch { return "Windows"; }
    }

    private sealed class ProcessAgg
    {
        public double MemMb;
        public double Cpu;
        public int Pid;
    }

    public void Dispose()
    {
        _stop = true;
        _lhm.Dispose();
    }
}
