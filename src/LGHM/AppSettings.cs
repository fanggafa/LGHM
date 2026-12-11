// Settings live in %APPDATA% rather than next to the executable: an app
// installed under Program Files cannot write to its own directory, which is a
// latent bug in the Python build's settings.py.
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Win32;

namespace LGHM;

internal sealed class AppSettings
{
    public int OpacityPercent { get; set; } = 88;
    /// <summary>"light" or "dark"; drives Theme.SetMode on startup.</summary>
    public string ThemeMode { get; set; } = "light";
    public double Interval { get; set; } = 1.0;
    public bool Autostart { get; set; }
    public string TrayField { get; set; } = "cpu_load";

    [JsonIgnore]
    public string TrayFieldLabel => TrayField switch
    {
        "cpu_temp" => "CPU 温度",
        "gpu_load" => "GPU 负载",
        _ => "CPU 负载",
    };

    private static string Path => System.IO.Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "LGHM", "settings.json");

    // 0.7.0 renamed the product from LiquidGlassMon to LGHM. Settings written by
    // an older build are still sitting in the old folder, and an autostart entry
    // still points at the old executable: without this the upgrade silently looks
    // like a fresh install with autostart turned off.
    private static string LegacyPath => System.IO.Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "LiquidGlassMon", "settings.json");

    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string RunName = "LGHM";
    private const string LegacyRunName = "LiquidGlassMon";

    public static AppSettings Load()
    {
        MigrateLegacy();
        try
        {
            if (File.Exists(Path))
            {
                string json = File.ReadAllText(Path);
                var loaded = JsonSerializer.Deserialize(json, SettingsJsonContext.Default.AppSettings);
                if (loaded is not null) return loaded;
            }
        }
        catch { }
        return new AppSettings();
    }

    /// <summary>
    /// Copies the pre-0.7.0 settings file across and re-points an existing
    /// autostart entry at the current executable. The old folder is left alone:
    /// moving it would be an irreversible change made on the user's behalf by a
    /// version they did not ask to run.
    /// </summary>
    private static void MigrateLegacy()
    {
        try
        {
            if (!File.Exists(Path) && File.Exists(LegacyPath))
            {
                Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path)!);
                File.Copy(LegacyPath, Path);
            }
        }
        catch { }

        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: true);
            if (key is null) return;
            if (key.GetValue(LegacyRunName) is null) return;

            // The old value names the old exe, which may already be gone after an
            // installer upgrade. Rewrite it against whatever is running now, then
            // drop the duplicate so the machine does not boot two copies.
            if (Environment.ProcessPath is string exe && key.GetValue(RunName) is null)
                key.SetValue(RunName, $"\"{exe}\"");
            key.DeleteValue(LegacyRunName, throwOnMissingValue: false);
        }
        catch { }
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path)!);
            File.WriteAllText(Path,
                JsonSerializer.Serialize(this, SettingsJsonContext.Default.AppSettings));
        }
        catch { }
    }

    // ------------------------------------------------------------ autostart

    public static void ApplyAutostart(bool enabled, string exePath)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: true);
            if (key is null) return;
            if (enabled) key.SetValue(RunName, $"\"{exePath}\"");
            else if (key.GetValue(RunName) is not null) key.DeleteValue(RunName, throwOnMissingValue: false);
        }
        catch { }
    }
}

[JsonSerializable(typeof(AppSettings))]
internal partial class SettingsJsonContext : JsonSerializerContext
{
}
