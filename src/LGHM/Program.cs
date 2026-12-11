// Entry point: single instance, then a plain Win32 message loop. No WinForms
// Application.Run, no WPF dispatcher - the loop is 15 lines and starts in ~100ms.
using System.Drawing;
using System.Text;
using System.Threading;

namespace LGHM;

internal static class Program
{
    private const int WM_QUIT = 0x0012;

    [STAThread]
    private static void Main(string[] args)
    {
        long startTick = (long)Native.GetTickCount64();

        // --resume-after <pid>: the updater's hand-off. The old process still owns
        // the file we just replaced and still holds the single-instance mutex, so
        // nothing may happen until it is gone. Consumed here so the rest of the
        // command line (--selftest and friends) still works behind it.
        if (args.Length > 1 && args[0] == "--resume-after")
        {
            WaitForExit(args[1]);
            args = args[2..];
        }

        // --check-update [report]: the same code path the settings row uses, with
        // no message loop, so a release can be verified from a console.
        if (args.Length > 0 && args[0] == "--check-update")
        {
            var updater = new Updater();
            updater.CheckNow();
            string report = args.Length > 1 ? args[1] : "update-check.txt";
            try
            {
                File.WriteAllText(report,
                    $"current : {updater.CurrentText}\n" +
                    $"latest  : {updater.Latest}\n" +
                    $"state   : {updater.State}\n" +
                    $"detail  : {updater.Message}\n");
            }
            catch { }

            // 0 up to date, 10 an update exists (by design not a failure), 1 failed.
            Environment.Exit(updater.State switch
            {
                UpdateState.UpToDate => 0,
                UpdateState.Available => 10,
                _ => 1,
            });
            return;
        }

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

        // --update-now [report]: upgrade this file in place without a UI. Exit
        // code 0 when a newer build was installed and started, 1 otherwise, so a
        // scheduled task can tell "already current" from "the download broke".
        if (args.Length > 0 && args[0] == "--update-now")
        {
            var updater = new Updater();
            bool installed = updater.InstallNow();
            string report = args.Length > 1 ? args[1] : "update.txt";
            try
            {
                File.WriteAllText(report,
                    $"current : {updater.CurrentText}\n" +
                    $"latest  : {updater.Latest}\n" +
                    $"result  : {updater.State}\n" +
                    $"detail  : {updater.Message}\n");
            }
            catch { }
            Environment.Exit(installed ? 0 : 1);
            return;
        }

        // --make-icon <ico>: regenerate the application icon from the same mark
        // the panel draws. The .ico is committed and feeds both the apphost and
        // the installer, so it is built here rather than exported by hand.
        if (args.Length > 0 && args[0] == "--make-icon")
        {
            Theme.InitFontFamily();
            string iconPath = args.Length > 1 ? args[1] : "lghm.ico";
            Brand.SaveIco(iconPath);
            Console.WriteLine($"icon written: {iconPath}");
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

        // A previous update left the old build beside the exe as "<exe>.old"; it
        // is unlocked now, so this is the first and only chance to remove it.
        Updater.CleanupBackup();

        using var mutex = new Mutex(initiallyOwned: true, @"Local\LGHM.SingleInstance", out bool isNew);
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

    private static void WaitForExit(string pidText)
    {
        if (!int.TryParse(pidText, out int pid)) return;
        try
        {
            using var previous = System.Diagnostics.Process.GetProcessById(pid);
            previous.WaitForExit(20_000);
        }
        catch { } // already gone, which is exactly what we are waiting for
    }

    private static void RenderToPng(string path, string which)
    {
        Theme.InitFontFamily();
        // Design preview: LGHM_THEME=light|dark renders either material without
        // a running app. The in-app switch reads AppSettings.ThemeMode.
        Theme.SetMode(Environment.GetEnvironmentVariable("LGHM_THEME") ?? "light");
        using var sampler = new Sampler();
        // Three passes so CPU load, network rate and per-process CPU have a
        // previous sample, and Ping has had time to answer.
        var snap = sampler.SelfTestStable();
        var inv = Inventory.Shared;

        // --render runs non-elevated (CI, dev boxes), so the panel would paint
        // the "未以管理员运行" banner and permission text instead of the layout
        // users actually see. LGHM_ELEVATED=1 hides the permission path only;
        // sensor values still come from the real sampler.
        if (Environment.GetEnvironmentVariable("LGHM_ELEVATED") == "1") snap.Elevated = true;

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
                var loaded = AppSettings.Load();
                loaded.ThemeMode = Theme.Mode;
                var settings = new SettingsSheet { Scale = scale, Settings = loaded };
                ApplyFakeUpdate(settings);
                bmp = settings.Render();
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

    /// <summary>
    /// LGM_UPDATE_STATE=checking|uptodate|available|downloading|applying|failed
    /// (plus LGM_UPDATE_LATEST / LGM_UPDATE_PROGRESS / LGM_UPDATE_MESSAGE) lets
    /// the settings sheet be reviewed in every state without cutting a release.
    /// Honoured by --render only; the running app never reads these.
    /// </summary>
    private static void ApplyFakeUpdate(SettingsSheet sheet)
    {
        sheet.CurrentVersion = Updater.RunningVersion;
        string state = Environment.GetEnvironmentVariable("LGM_UPDATE_STATE") ?? "";
        switch (state)
        {
            case "checking": sheet.UpdateState = UpdateState.Checking; break;
            case "uptodate": sheet.UpdateState = UpdateState.UpToDate; break;
            case "available":
                sheet.UpdateState = UpdateState.Available;
                sheet.UpdateLatest = Environment.GetEnvironmentVariable("LGM_UPDATE_LATEST") ?? "v0.4.1";
                break;
            case "downloading":
                sheet.UpdateState = UpdateState.Downloading;
                sheet.UpdateProgress = int.TryParse(Environment.GetEnvironmentVariable("LGM_UPDATE_PROGRESS"), out int pct)
                    ? pct : 62;
                break;
            case "applying": sheet.UpdateState = UpdateState.Applying; break;
            case "failed":
                sheet.UpdateState = UpdateState.Failed;
                sheet.UpdateMessage = Environment.GetEnvironmentVariable("LGM_UPDATE_MESSAGE")
                                      ?? "无法连接更新服务器，请检查网络或代理";
                break;
        }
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
            sb.AppendLine($"cpu          : {inv.Cpu} | {inv.CpuCores}C/{inv.CpuThreads}T {inv.CpuClock} | {inv.CpuTopology}");
            sb.AppendLine($"board        : {inv.Board} | chipset={inv.Chipset} | bios={inv.BiosVersion}");
            sb.AppendLine($"memory       : {inv.Memory} | {inv.RamChannels} | part={inv.RamPart}");
            sb.AppendLine($"gpus         : {string.Join(" | ", inv.Gpus)}");
            sb.AppendLine($"displays     : {string.Join(" | ", inv.Displays)} | {inv.DisplayMode} {inv.DisplaySize}");
            sb.AppendLine($"disks        : {string.Join(" | ", inv.DiskItems.Select(d => $"{d.Model} {d.SizeGb:0.#}GB {(d.Ssd ? "SSD" : "HDD")}"))}");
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
