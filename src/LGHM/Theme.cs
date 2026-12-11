// Palette, type scale, geometry and formatters. One place so the panel and the
// sheets cannot drift apart.
//
// 0.8.0: two material themes modelled on the iOS control centre. The glass
// there is NOT a bright-to-dark vertical gradient: each control is an evenly
// translucent plate with a hairline rim along the whole rounded outline. A
// horizontal specular streak across a card is the single most recognisable
// "fake glass" artefact, so no primitive in Glass.cs draws one any more.
//
// Dark is deliberately dark: a near-black body with mid-grey glass cards and
// white ink. The first attempt used translucent white cards over a dark body,
// which put white text on a light card and made every small label vanish.
using System.Drawing;
using System.Drawing.Text;

namespace LGHM;

/// <summary>One complete material + ink set. Alpha is part of the colour.</summary>
internal sealed class Palette
{
    public required Color Body;
    /// <summary>Faint inner-edge bloom, drawn as inset outline paths - never a horizontal band.</summary>
    public required Color BodyGlow;
    public required Color BodyShade;
    public required Color Card;
    public required Color CardGlow;
    public required Color RimLight;
    public required Color RimDark;
    public required Color Specular;
    public required Color CardRimLight;
    public required Color CardRimDark;
    public required Color Hairline;
    public required Color Track;
    /// <summary>Faint backing for one metric cell; no rim, so it never reads as another border.</summary>
    public required Color MetricCell;
    /// <summary>Neutral overlays for sheet controls. Dark ink on the light glass,
    /// white on the dark glass - hardcoded white alpha is invisible in light mode.</summary>
    public required Color SubtleFill;
    public required Color SubtleHover;
    public required Color SubtleEdge;
    public required Color HoverFill;
    public required Color HoverEdge;
    public required Color TooltipFill;
    public required Color TooltipEdge;
    public required Color ButtonIdle;

    public required Color TextPrimary;
    public required Color TextSecondary;
    public required Color TextMuted;
    public required Color TextFaint;

    public required Color AccentGreen;
    public required Color AccentCyan;
    public required Color AccentBlue;
    public required Color AccentOrange;
    public required Color AccentYellow;
    public required Color AccentPurple;
    public required Color AccentTeal;
    public required Color AccentRed;
}

internal static class Theme
{
    // ------------------------------------------------------------- palettes
    // Light glass: an evenly translucent near-white body, whiter floating
    // cards, dark ink. Secondary ink is deliberately dark enough to survive
    // the wallpaper showing through - the old 108/142 greys washed out.
    private static readonly Palette Light = new()
    {
        Body = Color.FromArgb(210, 253, 254, 255),
        BodyGlow = Color.FromArgb(28, 255, 255, 255),
        BodyShade = Color.FromArgb(16, 168, 182, 202),
        Card = Color.FromArgb(192, 255, 255, 255),
        CardGlow = Color.FromArgb(12, 255, 255, 255),
        RimLight = Color.FromArgb(235, 255, 255, 255),
        RimDark = Color.FromArgb(40, 92, 108, 128),
        Specular = Color.FromArgb(150, 255, 255, 255),
        CardRimLight = Color.FromArgb(240, 255, 255, 255),
        CardRimDark = Color.FromArgb(28, 96, 112, 134),
        Hairline = Color.FromArgb(26, 64, 80, 98),
        Track = Color.FromArgb(46, 92, 108, 128),
        MetricCell = Color.FromArgb(26, 70, 84, 100),
        SubtleFill = Color.FromArgb(26, 70, 84, 100),
        SubtleHover = Color.FromArgb(46, 70, 84, 100),
        SubtleEdge = Color.FromArgb(74, 70, 84, 100),
        HoverFill = Color.FromArgb(40, 42, 52, 66),
        HoverEdge = Color.FromArgb(90, 60, 74, 92),
        TooltipFill = Color.FromArgb(246, 26, 30, 38),
        TooltipEdge = Color.FromArgb(80, 255, 255, 255),
        ButtonIdle = Color.FromArgb(235, 46, 54, 68),

        TextPrimary = Color.FromArgb(255, 18, 22, 30),
        TextSecondary = Color.FromArgb(255, 44, 52, 64),
        TextMuted = Color.FromArgb(255, 78, 88, 102),
        TextFaint = Color.FromArgb(255, 100, 110, 126),

        AccentGreen = Color.FromArgb(255, 22, 140, 74),
        AccentCyan = Color.FromArgb(255, 8, 126, 158),
        AccentBlue = Color.FromArgb(255, 30, 88, 204),
        AccentOrange = Color.FromArgb(255, 194, 92, 4),
        AccentYellow = Color.FromArgb(255, 156, 118, 0),
        AccentPurple = Color.FromArgb(255, 124, 46, 182),
        AccentTeal = Color.FromArgb(255, 10, 132, 156),
        AccentRed = Color.FromArgb(255, 190, 38, 36),
    };

    // Dark glass: near-black body, mid-grey translucent cards, white ink.
    // Mirrors the control centre: the controls are *lighter* than the blurred
    // backdrop, so white text always has something dark behind it.
    private static readonly Palette Dark = new()
    {
        Body = Color.FromArgb(214, 22, 24, 30),
        BodyGlow = Color.FromArgb(16, 255, 255, 255),
        BodyShade = Color.FromArgb(30, 0, 0, 0),
        Card = Color.FromArgb(146, 106, 112, 128),
        CardGlow = Color.FromArgb(10, 255, 255, 255),
        RimLight = Color.FromArgb(84, 255, 255, 255),
        RimDark = Color.FromArgb(120, 0, 0, 0),
        Specular = Color.FromArgb(48, 255, 255, 255),
        CardRimLight = Color.FromArgb(66, 255, 255, 255),
        CardRimDark = Color.FromArgb(84, 0, 0, 0),
        Hairline = Color.FromArgb(20, 255, 255, 255),
        Track = Color.FromArgb(34, 255, 255, 255),
        MetricCell = Color.FromArgb(26, 255, 255, 255),
        SubtleFill = Color.FromArgb(26, 255, 255, 255),
        SubtleHover = Color.FromArgb(46, 255, 255, 255),
        SubtleEdge = Color.FromArgb(74, 255, 255, 255),
        HoverFill = Color.FromArgb(28, 255, 255, 255),
        HoverEdge = Color.FromArgb(80, 255, 255, 255),
        TooltipFill = Color.FromArgb(246, 14, 16, 22),
        TooltipEdge = Color.FromArgb(46, 255, 255, 255),
        ButtonIdle = Color.FromArgb(240, 230, 238, 248),

        TextPrimary = Color.FromArgb(255, 255, 255, 255),
        TextSecondary = Color.FromArgb(255, 240, 244, 250),
        TextMuted = Color.FromArgb(255, 208, 218, 232),
        TextFaint = Color.FromArgb(255, 182, 194, 210),

        AccentGreen = Color.FromArgb(255, 72, 226, 140),
        AccentCyan = Color.FromArgb(255, 74, 210, 232),
        AccentBlue = Color.FromArgb(255, 108, 152, 255),
        AccentOrange = Color.FromArgb(255, 255, 168, 36),
        AccentYellow = Color.FromArgb(255, 255, 220, 40),
        AccentPurple = Color.FromArgb(255, 198, 108, 246),
        AccentTeal = Color.FromArgb(255, 78, 212, 232),
        AccentRed = Color.FromArgb(255, 255, 88, 76),
    };

    private static Palette _p = Light;

    public static bool IsDark { get; private set; }
    public static string Mode { get; private set; } = "light";

    public static void SetMode(string mode)
    {
        IsDark = string.Equals(mode, "dark", StringComparison.OrdinalIgnoreCase);
        Mode = IsDark ? "dark" : "light";
        _p = IsDark ? Dark : Light;
    }

    // ------------------------------------------------------------- material
    public static Color Body => _p.Body;
    public static Color BodyGlow => _p.BodyGlow;
    public static Color BodyShade => _p.BodyShade;
    public static Color CardFillSolid => _p.Card;
    public static Color CardGlow => _p.CardGlow;
    public static Color RimLight => _p.RimLight;
    public static Color RimDark => _p.RimDark;
    public static Color Specular => _p.Specular;
    public static Color CardRimLight => _p.CardRimLight;
    public static Color CardRimDark => _p.CardRimDark;
    public static Color CardEdge => _p.CardRimDark;
    public static Color CardFill => _p.Card;
    public static Color Hairline => _p.Hairline;
    public static Color Track => _p.Track;
    public static Color MetricCell => _p.MetricCell;
    public static Color SubtleFill => _p.SubtleFill;
    public static Color SubtleHover => _p.SubtleHover;
    public static Color SubtleEdge => _p.SubtleEdge;
    public static Color HoverFill => _p.HoverFill;
    public static Color HoverEdge => _p.HoverEdge;
    public static Color TooltipFill => _p.TooltipFill;
    public static Color TooltipEdge => _p.TooltipEdge;
    public static Color ButtonIdle => _p.ButtonIdle;

    // ------------------------------------------------------------- ink
    public static Color TextPrimary => _p.TextPrimary;
    public static Color TextSecondary => _p.TextSecondary;
    public static Color TextMuted => _p.TextMuted;
    public static Color TextFaint => _p.TextFaint;

    // ------------------------------------------------------------- accents
    public static Color AccentGreen => _p.AccentGreen;
    public static Color AccentCyan => _p.AccentCyan;
    public static Color AccentBlue => _p.AccentBlue;
    public static Color AccentOrange => _p.AccentOrange;
    public static Color AccentYellow => _p.AccentYellow;
    public static Color AccentPurple => _p.AccentPurple;
    public static Color AccentTeal => _p.AccentTeal;
    public static Color AccentRed => _p.AccentRed;

    // ------------------------------------------------------------- geometry
    public const int DesignWidth = 460;
    public const int Pad = 22;
    public const int Gap = 14;
    public const int ShadowMargin = 30;
    public const int RadiusOuter = 30;
    public const int RadiusCard = 20;

    /// <summary>
    /// One dial for type size. Raised again in 0.8.0: on a per-pixel-alpha
    /// window ClearType is unavailable and GDI+ falls back to greyscale AA,
    /// which makes 10 px CJK strokes look out of focus. Bigger, heavier glyphs
    /// are the reliable fix, not a different hinting mode.
    /// </summary>
    public const float TypeScale = 1.28f;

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
        return mb < 1024 ? $"{mb:0.0} MB/s" : $"{mb / 1024.0:0.00} GB/s";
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
