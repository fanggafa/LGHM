// The product mark and wordmark. Both are drawn, not bitmaps: the panel renders
// at whatever DPI the monitor reports, and a scaled PNG would go soft.
using System.Drawing;
using System.Drawing.Drawing2D;

namespace LiquidGlassMon;

internal static class Brand
{
    /// <summary>Full product name, used where there is room for words.</summary>
    public const string Name = "Liquid Glass Hardware Monitoring";

    /// <summary>
    /// Initials of the product name as a 2×2 monogram on a glass tile. Four
    /// letters in one row would be ~5 px each at panel size; stacked two by two
    /// they stay legible at 28 px and still read as a mark.
    /// </summary>
    public static void Mark(Graphics g, RectangleF r)
    {
        float radius = r.Width * 0.28f;
        using var tile = Glass.RoundRect(r, radius);

        using (var fill = new LinearGradientBrush(
                   new PointF(r.X, r.Y), new PointF(r.Right, r.Bottom),
                   Color.FromArgb(255, 98, 216, 255), Color.FromArgb(255, 88, 130, 252)))
            g.FillPath(fill, tile);

        // dome specular, clipped so only the top arc survives
        var state = g.Save();
        g.SetClip(tile, CombineMode.Intersect);
        using (var spec = new SolidBrush(Color.FromArgb(76, 255, 255, 255)))
            g.FillEllipse(spec, r.X - r.Width * 0.25f, r.Y - r.Height * 0.62f, r.Width * 1.2f, r.Height);
        g.Restore(state);

        var font = Theme.Font(r.Height * 0.31f, FontStyle.Bold);
        var ink = Color.FromArgb(251, 255, 255, 255);
        float lineH = g.MeasureString("LG", font).Height * 0.88f;
        float top = r.Y + (r.Height - lineH * 2) / 2f;

        string[] rows = { "LG", "HM" };
        for (int row = 0; row < rows.Length; row++)
        {
            float w = Glass.Width(g, rows[row], font);
            Glass.Text(g, rows[row], font, ink, r.X + (r.Width - w) / 2f, top + row * lineH);
        }

        using var edge = new Pen(Color.FromArgb(112, 255, 255, 255), Math.Max(1f, r.Width * 0.04f));
        g.DrawPath(edge, Glass.RoundRect(r, radius));
    }

    /// <summary>
    /// Mark + "Liquid Glass Mon". The middle word carries the accent so the
    /// lockup has colour even on a monochrome panel. Returns its width.
    /// </summary>
    public static float Lockup(Graphics g, float x, float y, float markSize, float fontSize)
    {
        Mark(g, new RectangleF(x, y, markSize, markSize));

        var font = Theme.Font(fontSize, FontStyle.Bold);
        float gap = markSize * 0.36f;
        float tx = x + markSize + gap;
        // Centre on the measured glyph box, not on the nominal size: GDI+ text
        // carries internal leading that would otherwise push it below centre.
        float textH = g.MeasureString("Liquid", font).Height;
        float ty = y + (markSize - textH) / 2f;

        float w1 = Glass.Width(g, "Liquid", font);
        float w2 = Glass.Width(g, "Glass", font);
        float w3 = Glass.Width(g, "Mon", font);

        Glass.Text(g, "Liquid", font, Theme.TextPrimary, tx, ty);
        Glass.Text(g, "Glass", font, Theme.AccentCyan, tx + w1, ty);
        Glass.Text(g, "Mon", font, Color.FromArgb(226, 232, 238, 246), tx + w1 + w2, ty);

        return markSize + gap + w1 + w2 + w3;
    }
}
