// Self-update: ask GitHub for the newest release, download its asset, verify the
// published hash, swap the running executable and restart into the new build.
//
// The swap is possible while the old build is still running because Windows lets
// the image be *renamed* (the loader holds it with FILE_SHARE_DELETE) even
// though it can never be deleted or overwritten in place. So: the download is
// staged next to the executable, the running exe becomes "<exe>.old", and the
// staged copy takes its name. The restart hands over through --resume-after,
// which makes the new process wait for this pid to disappear before it grabs the
// single-instance mutex - otherwise it would see the old instance and exit.
using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text.Json;

namespace LGHM;

internal enum UpdateState
{
    Idle,
    Checking,
    UpToDate,
    Available,
    Downloading,
    Applying,
    Failed,
}

internal sealed class Updater
{
    private const string Feed = "https://api.github.com/repos/fanggafa/liquid-glass/releases/latest";

    // 0.7.0 renamed the product. A 0.6.0 build still asks for the old asset name,
    // so the release carries the same binary under both names for one cycle and
    // each generation finds the file it expects.
    private const string AssetName = "LGHM.exe";
    private const string LegacyAssetName = "LiquidGlassMon.exe";
    private const string SumsName = "SHA256SUMS.txt";

    private static readonly HttpClient Http = CreateClient();

    private readonly object _gate = new();
    private string _assetUrl = "";
    private string _assetName = AssetName;
    private string _sumsUrl = "";
    private string _digest = "";

    /// <summary>Version of the running build; static so CLI paths need no instance.</summary>
    public static string RunningVersion => Text(Trim(typeof(Updater).Assembly.GetName().Version));

    /// <summary>Major.minor.patch of the running build, revision dropped on purpose.</summary>
    public Version Current { get; } = Trim(typeof(Updater).Assembly.GetName().Version);

    public string CurrentText => Text(Current);

    public UpdateState State { get; private set; } = UpdateState.Idle;
    public string Latest { get; private set; } = "";
    public string Message { get; private set; } = "";
    public int Progress { get; private set; }

    /// <summary>Raised from whichever thread made the change; the UI marshals it home.</summary>
    public event Action? Changed;

    /// <summary>Raised from the worker once the new build is in place and running.</summary>
    public event Action? RestartRequested;

    public bool Busy => State is UpdateState.Checking or UpdateState.Downloading or UpdateState.Applying;

    // ------------------------------------------------------------------ check

    public void Check()
    {
        lock (_gate)
        {
            if (Busy) return;
            State = UpdateState.Checking;
            Message = "";
        }
        Raise();
        Task.Run(() =>
        {
            try { CheckCore(); }
            catch (Exception ex) { Fail(ex); }
        });
    }

    /// <summary>Blocking variant for --check-update, which has no message loop.</summary>
    public void CheckNow()
    {
        lock (_gate)
        {
            State = UpdateState.Checking;
            Message = "";
        }
        try { CheckCore(); }
        catch (Exception ex) { Fail(ex); }
    }

    private void CheckCore()
    {
        string json;
        using (var res = Http.SendAsync(new HttpRequestMessage(HttpMethod.Get, Feed)).GetAwaiter().GetResult())
        {
            if (res.StatusCode == HttpStatusCode.Forbidden)
                throw new InvalidOperationException("更新检查被限流，请稍后再试");
            res.EnsureSuccessStatusCode();
            using var reader = new StreamReader(res.Content.ReadAsStream());
            json = reader.ReadToEnd();
        }

        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        string tag = root.TryGetProperty("tag_name", out var t) ? t.GetString() ?? "" : "";
        string asset = "", assetName = AssetName, sums = "", digest = "";
        if (root.TryGetProperty("assets", out var assets) && assets.ValueKind == JsonValueKind.Array)
        {
            foreach (var a in assets.EnumerateArray())
            {
                string name = a.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "";
                string url = a.TryGetProperty("browser_download_url", out var u) ? u.GetString() ?? "" : "";
                // New name first; the old one only fills in when the new asset is
                // absent, so a transitional release cannot pick the stale copy.
                bool wanted = name == AssetName || (name == LegacyAssetName && asset.Length == 0);
                if (wanted)
                {
                    asset = url;
                    assetName = name;
                    // GitHub publishes the asset's own hash; it saves a second
                    // request and cannot drift from the file being served.
                    digest = a.TryGetProperty("digest", out var d) ? d.GetString() ?? "" : "";
                }
                else if (name == SumsName) sums = url;
            }
        }

        Version? latest = ParseVersion(tag);
        lock (_gate)
        {
            Latest = tag;
            _assetUrl = asset;
            _assetName = assetName;
            _sumsUrl = sums;
            _digest = digest;

            if (latest is null || asset.Length == 0)
            {
                State = UpdateState.Failed;
                Message = "发布信息不完整";
            }
            else if (latest > Current)
            {
                State = UpdateState.Available;
                Message = "";
            }
            else
            {
                State = UpdateState.UpToDate;
                Message = "";
            }
        }
        Raise();
    }

    // ---------------------------------------------------------------- install

    public void Install()
    {
        lock (_gate)
        {
            if (State != UpdateState.Available) return;
            State = UpdateState.Downloading;
            Progress = 0;
        }
        Raise();

        Task.Run(() =>
        {
            string? downloaded = null;
            try
            {
                downloaded = DownloadAndVerify();
                SwapAndRestart(downloaded);
            }
            catch (Exception ex) { Fail(ex); }
            finally { TryDelete(downloaded); }
        });
    }

    /// <summary>
    /// Blocking variant for --update-now (fleet upgrades, and the only way to
    /// exercise the real download path without a UI). True when the build was
    /// replaced and its successor started.
    /// </summary>
    public bool InstallNow()
    {
        CheckNow();
        if (State != UpdateState.Available) return false;

        lock (_gate)
        {
            State = UpdateState.Downloading;
            Progress = 0;
        }
        Raise();

        string? downloaded = null;
        try
        {
            downloaded = DownloadAndVerify();
            SwapAndRestart(downloaded);
            // The swap tracks its own outcome: a failed hand-off leaves the state
            // at Failed, and "installed" would then be a lie.
            return State == UpdateState.Applying;
        }
        catch (Exception ex)
        {
            Fail(ex);
            return false;
        }
        finally { TryDelete(downloaded); }
    }

    private string DownloadAndVerify()
    {
        string url, sumsUrl, digest, assetName;
        lock (_gate)
        {
            url = _assetUrl;
            sumsUrl = _sumsUrl;
            digest = _digest;
            assetName = _assetName;
        }

        string dir = Path.Combine(Path.GetTempPath(), "LGHM-update");
        Directory.CreateDirectory(dir);
        string path = Path.Combine(dir, AssetName);

        using (var res = Http.SendAsync(new HttpRequestMessage(HttpMethod.Get, url),
                     HttpCompletionOption.ResponseHeadersRead).GetAwaiter().GetResult())
        {
            res.EnsureSuccessStatusCode();
            long total = res.Content.Headers.ContentLength ?? 0;
            using var src = res.Content.ReadAsStream();
            using var dst = File.Create(path);

            var buffer = new byte[81920];
            long done = 0;
            int reported = -1;
            int read;
            while ((read = src.Read(buffer, 0, buffer.Length)) > 0)
            {
                dst.Write(buffer, 0, read);
                done += read;
                if (total <= 0) continue;
                int pct = (int)(done * 100 / total);
                if (pct == reported) continue;
                reported = pct;
                lock (_gate) Progress = pct;
                Raise();
            }
        }

        string expected = digest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase)
            ? digest[7..]
            : digest;
        if (expected.Length == 0) expected = FetchSumsHash(sumsUrl, assetName);
        if (expected.Length == 0)
            throw new InvalidOperationException("发布页没有提供校验和，已放弃更新");

        string actual;
        using (var fs = File.OpenRead(path))
            actual = Convert.ToHexString(SHA256.HashData(fs));

        if (!string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("下载的文件校验和不匹配，已放弃更新");

        return path;
    }

    private string FetchSumsHash(string sumsUrl, string assetName)
    {
        if (sumsUrl.Length == 0) return "";
        using var res = Http.SendAsync(new HttpRequestMessage(HttpMethod.Get, sumsUrl)).GetAwaiter().GetResult();
        if (!res.IsSuccessStatusCode) return "";
        using var reader = new StreamReader(res.Content.ReadAsStream());
        string text = reader.ReadToEnd();

        foreach (string line in text.Split('\n'))
        {
            string trimmed = line.Trim('\r', ' ');
            if (!trimmed.EndsWith(assetName, StringComparison.Ordinal)) continue;
            int cut = trimmed.IndexOf(' ');
            if (cut > 0) return trimmed[..cut];
        }
        return "";
    }

    private void SwapAndRestart(string downloaded)
    {
        lock (_gate)
        {
            State = UpdateState.Applying;
            Progress = 100;
            Message = "正在替换文件…";
        }
        Raise();

        string target = Environment.ProcessPath
                        ?? throw new InvalidOperationException("无法确定当前程序路径");
        string dir = Path.GetDirectoryName(target)
                     ?? throw new InvalidOperationException("无法确定程序所在目录");

        // Stage beside the target first: a copy across volumes can fail with a
        // sharing violation at the worst possible moment, a same-directory move
        // cannot.
        string staged = Path.Combine(dir, "LGHM.update.exe");
        string backup = target + ".old";

        File.Copy(downloaded, staged, overwrite: true);
        TryDelete(backup);
        File.Move(target, backup);
        try
        {
            File.Move(staged, target);
        }
        catch
        {
            File.Move(backup, target); // untouched old build, nothing to apologise for
            throw;
        }

        var psi = new ProcessStartInfo(target) { UseShellExecute = false, WorkingDirectory = dir };
        psi.ArgumentList.Add("--resume-after");
        psi.ArgumentList.Add(Environment.ProcessId.ToString(CultureInfo.InvariantCulture));
        try
        {
            using var started = Process.Start(psi);
            if (started is null) throw new InvalidOperationException("新版本未能启动");
        }
        catch (Exception ex)
        {
            // The files are already swapped; the truth is "restart manually", and
            // the old process keeps running from memory until the user does.
            lock (_gate)
            {
                State = UpdateState.Failed;
                Message = "已替换为新版本，退出后重新打开即可生效（自动重启失败：" + ex.Message + "）";
            }
            Raise();
            return;
        }

        lock (_gate) Message = "正在重启到 " + Latest;
        Raise();
        RestartRequested?.Invoke();
    }

    // ---------------------------------------------------------------- helpers

    private void Fail(Exception ex)
    {
        string message = ex switch
        {
            HttpRequestException => "无法连接更新服务器，请检查网络或代理",
            TaskCanceledException => "更新检查超时",
            UnauthorizedAccessException => "程序所在目录不可写，无法自动替换，请手动下载新版本",
            _ => ex.Message,
        };
        lock (_gate)
        {
            State = UpdateState.Failed;
            Message = message;
        }
        Raise();
    }

    private void Raise()
    {
        try { Changed?.Invoke(); } catch { }
    }

    private static void TryDelete(string? path)
    {
        if (string.IsNullOrEmpty(path)) return;
        try { if (File.Exists(path)) File.Delete(path); } catch { }
    }

    /// <summary>Removes the previous build left behind by an update.</summary>
    public static void CleanupBackup()
    {
        string? exe = Environment.ProcessPath;
        if (string.IsNullOrEmpty(exe)) return;
        TryDelete(exe + ".old");
        string dir = Path.GetDirectoryName(exe) ?? "";
        TryDelete(Path.Combine(dir, "LGHM.update.exe"));
        // A 0.6.0 build staged under the old name; it is unlocked now, so this is
        // the only chance to take it out.
        TryDelete(Path.Combine(dir, "LiquidGlassMon.update.exe"));
    }

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(60) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd(
            "LGHM/" + Text(Trim(typeof(Updater).Assembly.GetName().Version)));
        client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return client;
    }

    /// <summary>Version.ToString() would print a trailing ".0" nobody wants to read.</summary>
    public static string Text(Version v) => $"{v.Major}.{v.Minor}.{v.Build}";

    private static Version Trim(Version? v)
    {
        v ??= new Version(0, 0, 0);
        return new Version(v.Major, v.Minor, Math.Max(v.Build, 0));
    }

    /// <summary>"v0.4.0", "0.4.0-beta.1" and "0.4.0+sha" all have to parse.</summary>
    private static Version? ParseVersion(string tag)
    {
        string s = tag.Trim().TrimStart('v', 'V');
        int cut = s.IndexOfAny(new[] { '-', '+' });
        if (cut > 0) s = s[..cut];
        return Version.TryParse(s, out var v) ? Trim(v) : null;
    }
}
