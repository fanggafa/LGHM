// Palette, type scale, geometry and formatters. One place so the panel and the
// sheets cannot drift apart.
using System.Drawing;
using System.Drawing.Text;

namespace LiquidGlassMon;

internal static class Theme
{
    // ------------------------------------------------------------- palette
    // Charcoal glass with an iOS-ish accent set; alpha values matter because the
    // whole surface is per-pixel transparent.
    public static readonly Color PanelTint = Color.FromArgb(9, 10, 13);
    public static readonly Color CardFill = Color.FromArgb(34, 32, 38, 46);
    public static readonly Color CardEdge = Color.FromArgb(88, 255, 255, 255);
    public static readonly Color Hairline = Color.FromArgb(26, 255, 255, 255);

    public static readonly Color TextPrimary = Color.FromArgb(255, 255, 255, 255);
    public static readonly Color TextSecondary = Color.FromArgb(242, 232, 238, 246);
    public static readonly Color TextMuted = Color.FromArgb(230, 183, 191, 203);
    public static readonly Color TextFaint = Color.FromArgb(216, 154, 162, 175);

    public static readonly Color AccentGreen = Color.FromArgb(255, 61, 220, 132);
    public static readonly Color AccentCyan = Color.FromArgb(255, 52, 199, 222);
    // Softer periwinkle instead of saturated #0A84FF: the pure blue read as a
    // harsh patch against the graphite glass.
    public static readonly Color AccentBlue = Color.FromArgb(255, 94, 140, 255);
    public static readonly Color AccentOrange = Color.FromArgb(255, 255, 159, 10);
    public static readonly Color AccentYellow = Color.FromArgb(255, 255, 214, 10);
    public static readonly Color AccentPurple = Color.FromArgb(255, 191, 90, 242);
    public static readonly Color AccentTeal = Color.FromArgb(255, 64, 200, 224);
    public static readonly Color AccentRed = Color.FromArgb(255, 255, 69, 58);

    // ------------------------------------------------------------- geometry
    public const int DesignWidth = 444;
    public const int Pad = 16;
    public const int Gap = 10;
    public const int ShadowMargin = 28;
    public const int RadiusOuter = 26;
    public const int RadiusCard = 16;

    /// <summary>
    /// One dial for type size. Call sites keep the original sizes (design was
    /// tuned at 428 px wide) and this lifts everything together so the panel
    /// stays optically consistent when the whole card grows.
    /// </summary>
    public const float TypeScale = 1.09f;

    // ------------------------------------------------------------- fonts
    private static string _family = "Microsoft YaHei UI";
    private static readonly Dictionary<(float, FontStyle), Font> Fonts = new();

    public static void InitFontFamily()
    {
        string[] candidates = { "Microsoft YaHei UI", "Microsoft YaHei", "Segoe UI" };
        using var probe = new FontFamily("Segoe UI");
        var installed = new InstalledFontCollection();
        var names = installed.Families.Select(f => f.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var c in candidates)
            if (names.Contains(c)) { _family = c; break; }
    }

    public static Font Font(float size, FontStyle style = FontStyle.Regular)
    {
        size *= TypeScale;
        if (Fonts.TryGetValue((size, style), out var f)) return f;
        f = new Font(_family, size, style, GraphicsUnit.Pixel);
        Fonts[(size, style)] = f;
        return f;
    }

    // ------------------------------------------------------------- formatters
    public static string Pct(double? v, int digits = 0) => v is null ? "--" : $"{v.Value.ToString($"F{digits}")}%";

    public static string Temp(double? v) => v is null ? "--" : $"{v.Value:0}°";

    public static string Rate(double bytesPerSecond)
    {
        double kb = Math.Max(0, bytesPerSecond) / 1024.0;
        if (kb < 1024) return $"{kb:0.0} KB/s";
        double mb = kb / 1024.0;
        return mb < 1024 ? $"{mb:0.0} MB/s" : $"{mb / 1024:0.00} GB/s";
    }

    public static string Uptime(double hours)
    {
        int h = (int)Math.Max(0, hours);
        int d = h / 24;
        if (d > 0) return $"{d}天{h % 24}小时";
        if (h > 0) return $"{h}小时";
        return $"{Math.Max(1, (int)(hours * 60))}分钟";
    }

    public static string Bytes(double gb) => $"{gb:0.#} GB";

    public static Color TempColor(double? celsius)
    {
        if (celsius is null) return TextMuted;
        double c = celsius.Value;
        if (c < 55) return AccentGreen;
        if (c < 70) return AccentYellow;
        if (c < 82) return AccentOrange;
        return AccentRed;
    }

    public static string LoadWord(double? pct)
    {
        if (pct is null) return "未知";
        double p = pct.Value;
        if (p < 15) return "空闲";
        if (p < 45) return "轻载";
        if (p < 75) return "中载";
        return "重载";
    }

    public static Color WithAlpha(Color c, int a) => Color.FromArgb(a, c.R, c.G, c.B);

    /// <summary>Truncates with an ellipsis so long hardware names never collide.</summary>
    public static string Fit(Graphics g, string text, Font font, float maxWidth)
    {
        if (string.IsNullOrEmpty(text)) return "";
        if (g.MeasureString(text, font, int.MaxValue, StringFormat.GenericDefault).Width <= maxWidth)
            return text;
        for (int cut = text.Length - 1; cut > 0; cut--)
        {
            var candidate = text[..cut] + "…";
            if (g.MeasureString(candidate, font, int.MaxValue, StringFormat.GenericDefault).Width <= maxWidth)
                return candidate;
        }
        return "…";
    }
}

/// <summary>Rolling window of nullable samples, same idea as the Python ring buffer.</summary>
internal sealed class History
{
    private readonly double?[] _buf;
    private int _head, _count;

    public History(int capacity) => _buf = new double?[capacity];

    public void Push(double? value)
    {
        _buf[_head] = value;
        _head = (_head + 1) % _buf.Length;
        if (_count < _buf.Length) _count++;
    }

    /// <summary>Oldest-first values, nulls kept so gaps stay gaps.</summary>
    public IReadOnlyList<double?> Values()
    {
        var outv = new double?[_count];
        int start = (_head - _count + _buf.Length) % _buf.Length;
        for (int i = 0; i < _count; i++) outv[i] = _buf[(start + i) % _buf.Length];
        return outv;
    }
}
