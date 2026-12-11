// Glass primitives drawn with GDI+. The Python build composited layers in
// Pillow and blurred with a Gaussian filter; here the same material is built
// from gradients and alpha strokes, which is both faster and resolution
// independent (no bitmap re-filtering on every DPI step).
//
// 0.8.0 material rewrite: the old Body() was a 96%-opaque near-black gradient,
// so the desktop never showed through and "glass" was a single white outline.
// The new body is a genuinely translucent solid fill with flat light/shade
// bands and a double rim. Solid fills only - a large low-alpha gradient on GDI+
// dithers into visible horizontal bands (the "smeared glass" of the first pass).
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;

namespace LGHM;

internal static class Glass
{
    public static GraphicsPath RoundRect(RectangleF r, float radius)
    {
        float d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
        var path = new GraphicsPath();
        if (d <= 1) { path.AddRectangle(r); return path; }
        path.AddArc(r.X, r.Y, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    public static void Prepare(Graphics g)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        // A per-pixel-alpha layered window has no opaque backdrop, so ClearType
        // is unavailable and GDI+ falls back to greyscale antialiasing. GridFit
        // keeps the hinting grid; a higher TextContrast thickens the AA stem,
        // which is what stops 11 px CJK glyphs reading as blurred.
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        // 7 made the greyscale AA stems overlap on small CJK glyphs - the
        // "blurred" look. Back to a light gamma so stems stay thin and crisp.
        g.TextContrast = Theme.IsDark ? 5 : 1;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.CompositingQuality = CompositingQuality.HighQuality;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
    }

    /// <summary>Stacked translucent rounded rects stand in for a Gaussian drop shadow.</summary>
    public static void OuterShadow(Graphics g, RectangleF body, float radius, int margin, int strength = 90)
    {
        int steps = 9;
        for (int i = steps; i >= 1; i--)
        {
            float grow = margin * i / (float)steps;
            int alpha = (int)(strength * (1 - i / (float)steps) * 0.55);
            if (alpha <= 1) continue;
            var r = RectangleF.Inflate(body, grow, grow);
            r.Y += margin * 0.22f;
            using var p = RoundRect(r, radius + grow);
            using var b = new SolidBrush(Color.FromArgb(alpha, 0, 0, 0));
            g.FillPath(b, p);
        }
    }

    /// <summary>
    /// The see-through body. The alpha in the palette is what lets the real
    /// desktop show through the layered window - no backdrop capture, so nothing
    /// goes stale while dragging or when the wallpaper animates.
    /// </summary>
    public static void Body(Graphics g, RectangleF body, float radius, int opacityPercent)
    {
        float k = Math.Clamp(opacityPercent, 40, 100) / 100f;
        using var p = RoundRect(body, radius);
        using (var fill = new SolidBrush(Theme.WithAlpha(Theme.Body, (int)(Theme.Body.A * k))))
            g.FillPath(fill, p);

        // One even fill, no concentric inset outlines. Stacking several rim
        // rings on top of the cards' own rims made the panel look like a nest
        // of overlapping borders instead of a single sheet of glass.
    }

    /// <summary>
    /// A single bright contour. The old double rim plus the cards' own rims
    /// read as overlapping borders, and the two horizontal specular lines were
    /// the "white thin stripe across the dark background". Real glass catches
    /// light along its rounded outline, not in a straight line at y+1.
    /// </summary>
    public static void SpecularRim(Graphics g, RectangleF body, float radius, int alpha = 0)
    {
        using var p = RoundRect(body, radius);
        using var outer = new Pen(Theme.RimLight, 1.2f);
        g.DrawPath(outer, p);
    }

    /// <summary>Interpolate two colours; kept for callers that blend accents.</summary>
    public static Color Blend(Color a, Color b, float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        return Color.FromArgb(
            (int)(a.A + (b.A - a.A) * t),
            (int)(a.R + (b.R - a.R) * t),
            (int)(a.G + (b.G - a.G) * t),
            (int)(a.B + (b.B - a.B) * t));
    }

    /// <summary>
    /// An evenly translucent floating plate, like an iOS control-centre tile:
    /// one solid fill, a whisper of accent across the whole plate, a bright
    /// rim along the rounded contour and a dark inner contour for thickness.
    /// The upper-half tint, the top white band and the specular top line are
    /// gone - each of them left a horizontal seam across the card.
    /// <paramref name="fillAlpha"/> stays for source compatibility; the alpha
    /// comes from the active palette.
    /// </summary>
    public static void Card(Graphics g, RectangleF r, float radius, Color accent, int fillAlpha = 228)
    {
        using var p = RoundRect(r, radius);
        using (var fill = new SolidBrush(Theme.CardFillSolid)) g.FillPath(fill, p);

        var state = g.Save();
        g.SetClip(p, CombineMode.Intersect);
        using (var tint = new SolidBrush(Theme.WithAlpha(accent, Theme.IsDark ? 10 : 8)))
            g.FillPath(tint, p);
        g.Restore(state);

        using (var rim = new Pen(Theme.CardRimLight, 1.1f)) g.DrawPath(rim, p);
    }

    public static void Hairline(Graphics g, float x1, float y, float x2)
    {
        using var pen = new Pen(Theme.Hairline, 1f);
        g.DrawLine(pen, x1, y, x2, y);
    }

    // ---------------------------------------------------------------- text

    // GenericDefault metrics (not Typographic): typographic layout drops the
    // hinting grid fit and renders small UI text visibly soft.
    public static readonly StringFormat Left = new()
    { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Near, FormatFlags = StringFormatFlags.NoWrap };

    public static readonly StringFormat Right = new()
    { Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Near, FormatFlags = StringFormatFlags.NoWrap };

    public static readonly StringFormat Center = new()
    { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Near, FormatFlags = StringFormatFlags.NoWrap };

    public static float Width(Graphics g, string text, Font f)
        => g.MeasureString(text, f, int.MaxValue, StringFormat.GenericDefault).Width;

    public static void Text(Graphics g, string text, Font f, Color color, float x, float y,
                            StringFormat? fmt = null)
    {
        if (string.IsNullOrEmpty(text)) return;
        // Half-pixel origins are the main cause of fuzzy text on a per-pixel
        // alpha bitmap: GDI+ smears one glyph across two pixel rows/columns.
        // Snap every string to the integer grid before drawing.
        x = MathF.Round(x);
        y = MathF.Round(y);
        using var brush = new SolidBrush(color);
        g.DrawString(text, f, brush, x, y, fmt ?? Left);
    }

    /// <summary>Big number with a soft shadow, used for the headline values.</summary>
    public static void TextShadowed(Graphics g, string text, Font f, Color color, float x, float y,
                                    StringFormat? fmt = null)
    {
        Text(g, text, f, Color.FromArgb(Math.Min(140, (int)color.A), 0, 0, 0), x + 1.2f, y + 1.2f, fmt);
        Text(g, text, f, color, x, y, fmt);
    }

    // ---------------------------------------------------------------- charts

    /// <summary>Line + soft area fill, the same sparkline the Python panel drew.</summary>
    public static void Sparkline(Graphics g, RectangleF r, IReadOnlyList<double?> values, Color accent,
                                 double min, double max, bool fill = true)
    {
        var pts = new List<PointF>();
        double span = Math.Max(1e-6, max - min);
        for (int i = 0; i < values.Count; i++)
        {
            if (values[i] is not double v) continue;
            float x = r.X + r.Width * i / Math.Max(1, values.Count - 1);
            double norm = Math.Clamp((v - min) / span, 0, 1);
            float y = r.Bottom - (float)(norm * r.Height);
            pts.Add(new PointF(x, y));
        }
        if (pts.Count < 2) return;

        if (fill)
        {
            var poly = new List<PointF>(pts) { new(r.Right, r.Bottom), new(r.X, r.Bottom) };
            using var area = new SolidBrush(Theme.WithAlpha(accent, 46));
            g.FillPolygon(area, poly.ToArray());
        }

        using (var pen = new Pen(Theme.WithAlpha(accent, 230), 1.4f) { LineJoin = LineJoin.Round })
            g.DrawLines(pen, pts.ToArray());

        var last = pts[^1];
        using var dot = new SolidBrush(accent);
        g.FillEllipse(dot, last.X - 2f, last.Y - 2f, 4f, 4f);
    }

    public static void Bar(Graphics g, RectangleF r, double fraction, Color accent)
    {
        float radius = r.Height / 2f;
        using (var track = new SolidBrush(Theme.Track))
        using (var tp = RoundRect(r, radius))
            g.FillPath(track, tp);

        double f = Math.Clamp(fraction, 0, 1);
        if (f <= 0.002) return;
        var fillRect = new RectangleF(r.X, r.Y, Math.Max(r.Height, (float)(r.Width * f)), r.Height);
        using var fb = new LinearGradientBrush(fillRect, accent, Theme.WithAlpha(accent, 190), 0f);
        using var fp = RoundRect(fillRect, radius);
        g.FillPath(fb, fp);
    }

    /// <summary>Ring gauge with tick marks, matching the reference sensor sheet.</summary>
    public static void Donut(Graphics g, PointF center, float radius, float thickness,
                             double fraction, Color accent, string value)
    {
        var rect = new RectangleF(center.X - radius, center.Y - radius, radius * 2, radius * 2);

        using (var track = new Pen(Theme.Track, thickness))
            g.DrawEllipse(track, rect);

        // ticks around the ring
        using (var tick = new Pen(Theme.WithAlpha(Theme.TextMuted, 105), 1.1f))
        {
            for (int i = 0; i < 36; i++)
            {
                double rad = (-90 + i * 10) * Math.PI / 180;
                float r1 = radius + thickness * 0.9f;
                float r2 = radius + thickness * 1.35f;
                g.DrawLine(tick,
                    center.X + (float)(Math.Cos(rad) * r1), center.Y + (float)(Math.Sin(rad) * r1),
                    center.X + (float)(Math.Cos(rad) * r2), center.Y + (float)(Math.Sin(rad) * r2));
            }
        }

        double f = Math.Clamp(fraction, 0, 1);
        if (f > 0.004)
        {
            using var arc = new Pen(accent, thickness) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            g.DrawArc(arc, rect, -90f, (float)(360 * f));
        }

        // The old 0.56*radius font made "1.1%" wider than the inner ring
        // (34px) and dwarfed the thin tick circle. Scale the number to the
        // hole so ring and type read as one unit.
        var big = Theme.Font(Math.Max(9f, radius * 0.42f), FontStyle.Bold);
        float w = Width(g, value, big);
        Text(g, value, big, Theme.TextPrimary, center.X - w / 2f, center.Y - radius * 0.30f, Left);
    }

    // ---------------------------------------------------------------- icons

    public static void Icon(Graphics g, RectangleF r, string kind, Color color)
    {
        using var pen = new Pen(Theme.WithAlpha(color, 220), 1.3f);
        float x = r.X, y = r.Y, s = Math.Min(r.Width, r.Height);
        switch (kind)
        {
            case "cpu":
                using (var p = RoundRect(new RectangleF(x + 0.5f, y + 0.5f, s - 1, s - 1), 3))
                    g.DrawPath(pen, p);
                using (var p2 = RoundRect(new RectangleF(x + 3.5f, y + 3.5f, s - 7, s - 7), 2))
                    g.DrawPath(pen, p2);
                break;
            case "gpu":
                using (var p = RoundRect(new RectangleF(x, y + 2, s - 1.5f, s - 3), 3))
                    g.DrawPath(pen, p);
                g.DrawEllipse(pen, x + s / 2f - 2.4f, y + s / 2f - 1.6f, 4.8f, 4.8f);
                break;
            case "ram":
                using (var p = RoundRect(new RectangleF(x, y + 2.5f, s, s - 5), 2))
                    g.DrawPath(pen, p);
                g.DrawLine(pen, x + 3, y + 5.5f, x + 3, y + s - 5.5f);
                g.DrawLine(pen, x + s - 3, y + 5.5f, x + s - 3, y + s - 5.5f);
                break;
            case "disk":
                using (var p = RoundRect(new RectangleF(x, y + 1, s, s - 2), 3))
                    g.DrawPath(pen, p);
                g.DrawLine(pen, x, y + s * 0.58f, x + s, y + s * 0.58f);
                break;
            case "net":
                g.DrawEllipse(pen, x, y + 1, s, s - 2);
                g.DrawEllipse(pen, x, y + 3.5f, s, s - 9);
                break;
            case "temp":
                g.DrawLine(pen, x + s / 2f, y + 1.5f, x + s / 2f, y + s - 5);
                g.DrawEllipse(pen, x + s / 2f - 3, y + s - 9, 6f, 6f);
                break;
            case "fan":
                g.DrawEllipse(pen, x, y + 1, s, s - 2);
                for (int i = 0; i < 4; i++)
                {
                    double a = i * Math.PI / 2 + 0.5;
                    g.DrawLine(pen, x + s / 2f, y + s / 2f,
                        x + s / 2f + (float)(Math.Cos(a) * s * 0.36),
                        y + s / 2f + (float)(Math.Sin(a) * s * 0.36));
                }
                break;
            case "board":
                using (var p = RoundRect(new RectangleF(x, y + 1, s, s - 2), 3))
                    g.DrawPath(pen, p);
                g.DrawRectangle(pen, x + 3.5f, y + 5, 4.5f, 4.5f);
                g.DrawLine(pen, x + 3.5f, y + s - 6, x + s - 3, y + s - 6);
                break;
            case "proc":
                g.DrawRectangle(pen, x + 1, y + 2, s - 2, s - 6);
                g.DrawLine(pen, x + 4, y + s - 2, x + s - 4, y + s - 2);
                break;
            case "os":
                using (var p = RoundRect(new RectangleF(x + 0.5f, y + 1f, s - 1, s - 2), 2.5f))
                    g.DrawPath(pen, p);
                g.DrawLine(pen, x + s * 0.5f, y + 1.5f, x + s * 0.5f, y + s - 1.5f);
                g.DrawLine(pen, x + 1f, y + s * 0.5f, x + s - 1f, y + s * 0.5f);
                break;
            case "display":
                using (var p = RoundRect(new RectangleF(x + 0.5f, y + 1f, s - 1, s - 4), 2f))
                    g.DrawPath(pen, p);
                g.DrawLine(pen, x + s * 0.5f, y + s - 3f, x + s * 0.5f, y + s - 0.6f);
                g.DrawLine(pen, x + s * 0.28f, y + s - 0.6f, x + s * 0.72f, y + s - 0.6f);
                break;
        }
    }
}
