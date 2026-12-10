// Settings live in %APPDATA% rather than next to the executable: an app
// installed under Program Files cannot write to its own directory, which is a
// latent bug in the Python build's settings.py.
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Win32;

namespace LiquidGlassMon;

internal sealed class AppSettings
{
    public int OpacityPercent { get; set; } = 96;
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
        "LiquidGlassMon", "settings.json");

    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string RunName = "LiquidGlassMon";

    public static AppSettings Load()
    {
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
