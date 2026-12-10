// PawnIO installer, embedded in the single file.
//
// The sensor stack needs the PawnIO kernel driver - that is what replaced
// WinRing0 in LibreHardwareMonitor 0.9.6, because WinRing0 is on Microsoft's
// vulnerable-driver blocklist and refuses to load on any machine with memory
// integrity enabled. Making users hunt down a driver installer before the panel
// shows a single temperature is a bad first run, so the official setup binary is
// embedded and run unattended the first time the app finds the driver missing.
//
// The binary is taken verbatim from the publisher (signed by namazso, hash
// pinned in build.ps1) and is never modified: we only extract it to a temp file
// and call it with the vendor's documented silent switches.
using System.Diagnostics;
using System.IO;
using System.Reflection;

namespace LiquidGlassMon;

internal enum DriverInstallResult
{
    /// <summary>No install was attempted, so the value says nothing about the driver.</summary>
    NotAttempted,
    AlreadyInstalled,
    Installed,
    RebootRequired,
    NotBundled,
    NotElevated,
    Failed,
}

internal static class PawnIoInstaller
{
    private const string ResourceName = "PawnIO_setup.exe";
    private const int RebootRequiredCode = 3010;

    /// <summary>How long to wait for the uninstall entry to appear after exit 0.</summary>
    private const int PresenceTimeoutMs = 30_000;

    /// <summary>True when the installer actually made it into the build.</summary>
    public static bool IsBundled => Find() is not null;

    /// <summary>
    /// Whether the driver is installed, without opening the sensor layer.
    /// LibreHardwareMonitor decides this by looking for the installer's
    /// Programs-and-Features entry, which is exactly the right question: the
    /// driver ships as part of that package, not on its own.
    /// </summary>
    public static bool IsPresent()
    {
        try { return LibreHardwareMonitor.PawnIo.PawnIo.IsInstalled; }
        catch { return false; }
    }

    /// <summary>
    /// Whether the installer's package is registered, checked directly instead
    /// of through the sensor library. The library memoises its answer at type
    /// initialisation, so a query made before installing keeps returning false
    /// for the rest of the process - useless for deciding whether our own
    /// install just worked.
    /// </summary>
    public static bool IsPackageInstalled()
    {
        try
        {
            using var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(
                @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\PawnIO");
            return key is not null;
        }
        catch { return false; }
    }

    /// <summary>
    /// Installs the driver when it is missing. Blocking: the installer needs a
    /// few seconds, and callers run this on the sampling thread before the sensor
    /// layer is opened, so there is no half-open driver to race with.
    /// </summary>
    public static DriverInstallResult Ensure(out string message)
    {
        message = "";

        if (IsPresent()) return DriverInstallResult.AlreadyInstalled;

        // The package is on disk but the kernel service is not: Windows will
        // finish the install on reboot. Reinstalling would not speed that up, so
        // say what is actually pending.
        if (IsPackageInstalled())
        {
            message = "驱动已安装，重启后生效";
            return DriverInstallResult.RebootRequired;
        }

        if (!IsElevated())
        {
            message = "需要管理员权限才能安装驱动";
            return DriverInstallResult.NotElevated;
        }

        var resource = Find();
        if (resource is null)
        {
            message = "构建未内嵌驱动安装包";
            return DriverInstallResult.NotBundled;
        }

        string setup;
        try
        {
            setup = Extract(resource);
        }
        catch (Exception ex)
        {
            message = "解包安装程序失败：" + ex.Message;
            return DriverInstallResult.Failed;
        }

        try
        {
            var psi = new ProcessStartInfo(setup)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                WorkingDirectory = Path.GetDirectoryName(setup)!,
                // The installer is usually silent on a success path, but when it
                // refuses (wrong OS SKU, pending reboot, blocked by policy) the
                // only explanation it gives is on the console. Capture it, so a
                // failure report says why instead of just naming an exit code.
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };
            psi.ArgumentList.Add("-install");
            psi.ArgumentList.Add("-silent");

            using var proc = Process.Start(psi);
            if (proc is null)
            {
                message = "无法启动安装程序";
                return DriverInstallResult.Failed;
            }

            // Read both pipes asynchronously: a pipe that fills up blocks the
            // child, and a synchronous ReadToEnd would swallow the timeout below.
            var stdoutTask = proc.StandardOutput.ReadToEndAsync();
            var stderrTask = proc.StandardError.ReadToEndAsync();

            // Two minutes is generous for a signed driver install; anything
            // longer means it is stuck on a modal prompt we cannot answer.
            if (!proc.WaitForExit(120_000))
            {
                try { proc.Kill(entireProcessTree: true); } catch { }
                message = "安装程序超时未返回";
                return DriverInstallResult.Failed;
            }

            string stdout = Drain(stdoutTask);
            string stderr = Drain(stderrTask);

            int code = proc.ExitCode;
            if (code == 0)
            {
                // Exit code 0 does not guarantee the entry exists yet: the setup
                // is a bootstrapper that can return while a helper still does the
                // work. Give it a few seconds before calling the install a no-op
                // - otherwise a slow machine gets told the install failed and the
                // driver gets installed twice.
                for (int waited = 0; waited < PresenceTimeoutMs; waited += 500)
                {
                    if (IsPresent())
                    {
                        message = "驱动安装完成";
                        return DriverInstallResult.Installed;
                    }
                    Thread.Sleep(500);
                }

                // The package can land without the driver being registered: the
                // kernel service only appears once Windows finishes the install on
                // reboot. That is not a failure, and telling the user so is more
                // useful than a generic "install failed" they cannot act on.
                if (IsPackageInstalled())
                {
                    message = "驱动已安装，重启后生效";
                    return DriverInstallResult.RebootRequired;
                }

                message = "安装程序返回 0，但既没有 PawnIO 条目也没有驱动文件";
                return DriverInstallResult.Failed;
            }
            if (code == RebootRequiredCode)
            {
                message = "驱动已安装，重启后生效";
                return DriverInstallResult.RebootRequired;
            }

            message = $"安装程序返回 {code}（0x{code:X}）" + Tail(stdout, stderr);
            return DriverInstallResult.Failed;
        }
        catch (Exception ex)
        {
            message = "安装失败：" + ex.Message;
            return DriverInstallResult.Failed;
        }
    }

    // ---------------------------------------------------------------- helpers

    /// <summary>
    /// The child's console text, best effort: a killed process can leave the
    /// reader hanging on a half-closed pipe, and the diagnosis is not worth a
    /// hung installer.
    /// </summary>
    private static string Drain(System.Threading.Tasks.Task<string> task)
    {
        try { return task.Wait(3_000) ? task.Result : ""; }
        catch { return ""; }
    }

    /// <summary>Last non-empty lines of the installer's output, for the report.</summary>
    private static string Tail(string stdout, string stderr)
    {
        string text = (stdout + "\n" + stderr).Trim();
        if (text.Length == 0) return "";
        string[] lines = text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        string tail = string.Join(" | ", lines.TakeLast(3));
        if (tail.Length > 400) tail = tail[^400..];
        return "：" + tail;
    }

    /// <summary>
    /// The installer needs its own elevation check rather than borrowing the
    /// sampler's: this class has to stay usable from a plain console harness.
    /// </summary>
    private static bool IsElevated()
    {
        try
        {
            using var id = System.Security.Principal.WindowsIdentity.GetCurrent();
            return new System.Security.Principal.WindowsPrincipal(id)
                .IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);
        }
        catch { return false; }
    }

    private static Stream? Find()
    {
        try { return Assembly.GetExecutingAssembly().GetManifestResourceStream(ResourceName); }
        catch { return null; }
    }

    /// <summary>
    /// Writes the installer to a temp file and returns its path. Reuses an
    /// existing extraction of the same length so a second run does not rewrite
    /// 3 MB, but never trusts the file blindly: a truncated copy is re-extracted.
    /// </summary>
    private static string Extract(Stream resource)
    {
        string dir = Path.Combine(Path.GetTempPath(), "LiquidGlassMon");
        Directory.CreateDirectory(dir);
        string path = Path.Combine(dir, ResourceName);

        long expected = resource.Length;
        if (File.Exists(path) && new FileInfo(path).Length == expected) return path;

        using (var file = File.Create(path))
            resource.CopyTo(file);

        return path;
    }
}
