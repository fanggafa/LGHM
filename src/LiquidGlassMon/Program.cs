// Entry point: single instance, then a plain Win32 message loop. No WinForms
// Application.Run, no WPF dispatcher - the loop is 15 lines and starts in ~100ms.
using System.Drawing;
using System.Text;
using System.Threading;

namespace LiquidGlassMon;

internal static class Program
{
    private const int WM_QUIT = 0x0012;

    [STAThread]
    private static void Main(string[] args)
    {
        long startTick = (long)Native.GetTickCount64();

        // --selftest <path>: dump what the sensor layer actually sees. Used by CI
        // and by anyone verifying a trimmed build on a new machine.
        if (args.Length > 0 && args[0] == "--selftest")
        {
            WriteSelfTest(args.Length > 1 ? args[1] : "selftest.txt");
            return;
        }

        // --install-driver [report]: run the embedded PawnIO setup unattended.
        // Present so a fleet can be provisioned from the same single file without
        // waiting for a first interactive launch. Exit code doubles as the result:
        // 0 installed, 3010 installed but a reboot is needed, 1 failed.
        if (args.Length > 0 && args[0] == "--install-driver")
        {
            var result = PawnIoInstaller.Ensure(out string detail);
            string report = args.Length > 1 ? args[1] : "driver-install.txt";
            try
            {
                File.WriteAllText(report,
                    $"result   : {result}\ndetail   : {detail}\n" +
                    // Registry, authoritative: did the package register itself.
                    $"package  : {PawnIoInstaller.IsPackageInstalled()}\n" +
                    // The library's view, which is memoised - false here is
                    // expected inside the process that just installed it.
                    $"lhm_sees : {PawnIoInstaller.IsPresent()}\n" +
                    $"bundled  : {PawnIoInstaller.IsBundled}\n");
            }
            catch { }

            Environment.Exit(result switch
            {
                DriverInstallResult.AlreadyInstalled => 0,
                DriverInstallResult.Installed => 0,
                DriverInstallResult.RebootRequired => 3010,
                _ => 1,
            });
            return;
        }

        // --render <png> [panel|details|processes|settings]: paint one frame
        // straight to a file. Lets the layout be reviewed without the layered
        // window (and without a capture step) while iterating on the look.
        if (args.Length > 0 && args[0] == "--render")
        {
            RenderToPng(args.Length > 1 ? args[1] : "render.png",
                        args.Length > 2 ? args[2] : "panel");
            return;
        }

        using var mutex = new Mutex(initiallyOwned: true, @"Local\LiquidGlassMon.SingleInstance", out bool isNew);
        if (!isNew) return;

        var app = new App();
        if (args.Length > 1 && args[0] == "--sheet") app.OpenSheetOnStart = args[1];
        app.Run(startTick);

        Native.MSG msg;
        while (true)
        {
            int got = Native.GetMessageW(out msg, IntPtr.Zero, 0, 0);
            if (got == 0 || got == -1) break;
            if (msg.message == WM_QUIT) break;
            Native.TranslateMessage(ref msg);
            Native.DispatchMessageW(ref msg);
        }

        app.Quit();
    }

    private static void RenderToPng(string path, string which)
    {
        Theme.InitFontFamily();
        using var sampler = new Sampler();
        // Three passes so CPU load, network rate and per-process CPU have a
        // previous sample, and Ping has had time to answer.
        var snap = sampler.SelfTestStable();
        var inv = Inventory.Shared;

        float scale = 1f;
        string? envScale = Environment.GetEnvironmentVariable("LGM_SCALE");
        if (!string.IsNullOrEmpty(envScale)) scale = float.Parse(envScale, System.Globalization.CultureInfo.InvariantCulture);

        Bitmap bmp;
        switch (which)
        {
            case "details":
                bmp = new DetailsSheet { Scale = scale, Info = inv, Snap = snap }.Render();
                break;
            case "processes":
                bmp = new ProcessSheet { Scale = scale, Snap = snap }.Render();
                break;
            case "settings":
                bmp = new SettingsSheet { Scale = scale, Settings = AppSettings.Load() }.Render();
                break;
            default:
                var view = new PanelView { Scale = scale, Info = inv };
                view.Update(snap);
                bmp = view.Render();
                break;
        }

        bmp.Save(path, System.Drawing.Imaging.ImageFormat.Png);
        Console.WriteLine($"{path} {bmp.Width}x{bmp.Height}");
        bmp.Dispose();
    }

    private static void WriteSelfTest(string path)
    {
        var sb = new StringBuilder();
        try
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var inv = Inventory.Shared;
            sw.Stop();
            sb.AppendLine($"inventory_ms : {sw.ElapsedMilliseconds}");
            sb.AppendLine($"model        : {inv.Model}");
            sb.AppendLine($"os           : {inv.OsSummary}");
            sb.AppendLine($"cpu          : {inv.Cpu} | {inv.CpuCores}C/{inv.CpuThreads}T {inv.CpuClock}");
            sb.AppendLine($"board        : {inv.Board}");
            sb.AppendLine($"memory       : {inv.Memory}");
            sb.AppendLine($"gpus         : {string.Join(" | ", inv.Gpus)}");
            sb.AppendLine($"displays     : {string.Join(" | ", inv.Displays)}");
            sb.AppendLine($"disks        : {string.Join(" | ", inv.Disks)}");
            sb.AppendLine($"net          : {string.Join(" | ", inv.Net)}");
            if (Inventory.LastError is not null) sb.AppendLine($"wmi_error    : {Inventory.LastError}");

            var sampler = new Sampler();
            sw.Restart();
            var snap = sampler.SelfTest();
            sw.Stop();
            sb.AppendLine($"sensors_ms   : {sw.ElapsedMilliseconds}");
            sb.AppendLine($"admin        : {snap.Elevated}");
            sb.AppendLine($"sensors_ok   : {snap.SensorsReady}");
            sb.AppendLine($"sensors_note : {sampler.LhmFailure ?? "no error"}");
            sb.AppendLine($"pawnio       : {sampler.PawnIoInstalled}");
            sb.AppendLine($"driver_bundle: {sampler.PawnIoBundled}");
            sb.AppendLine($"driver       : {snap.Driver} ({sampler.DriverResult})");
            sb.AppendLine($"cpu_load     : {Theme.Pct(snap.CpuLoad, 1)}");
            sb.AppendLine($"cpu_temp     : {Theme.Temp(snap.CpuTemp)}");
            sb.AppendLine($"cpu_clock    : {(snap.CpuClockMhz is double c ? $"{c:0} MHz" : "--")}");
            sb.AppendLine($"gpu_name     : {snap.GpuName}");
            sb.AppendLine($"gpu_load     : {Theme.Pct(snap.GpuLoad, 1)}");
            sb.AppendLine($"gpu_temp     : {Theme.Temp(snap.GpuTemp)}");
            sb.AppendLine($"gpu_vram     : {snap.GpuMemUsedMb:0} / {snap.GpuMemTotalMb:0} MB");
            sb.AppendLine($"gpu_fan      : {(snap.FanGpu is double f ? $"{f:0} RPM" : "--")}");
            sb.AppendLine($"cpu_fan      : {(snap.FanCpu is double f2 ? $"{f2:0} RPM" : "--")}");
            sb.AppendLine($"board_temp   : {Theme.Temp(snap.BoardTemp)}");
            sb.AppendLine($"ram_load     : {Theme.Pct(snap.RamLoad, 1)}");
            sb.AppendLine($"disk         : {snap.DiskName} free {snap.DiskFreeGb:0.0} / {snap.DiskTotalGb:0.0} GB");
            sb.AppendLine($"net          : {snap.NetName} down {Theme.Rate(snap.NetDownBps)} up {Theme.Rate(snap.NetUpBps)}");
            sb.AppendLine($"ping         : {(snap.PingMs is int p ? p + " ms" : "--")}");
            sb.AppendLine($"processes    : {string.Join(", ", snap.Processes.Take(3).Select(x => $"{x.Name} {x.MemMb:0}MB"))}");
            sampler.Dispose();
        }
        catch (Exception ex)
        {
            sb.AppendLine("FAILED: " + ex);
        }

        try { File.WriteAllText(path, sb.ToString()); } catch { }
    }
}
