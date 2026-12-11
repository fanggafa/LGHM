// The product mark and wordmark. Both are drawn, not bitmaps: the panel renders
// at whatever DPI the monitor reports, and a scaled PNG would go soft.
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace LGHM;

internal static class Brand
{
    /// <summary>The name everything user-facing says: LGHM.</summary>
    public const string Name = "LGHM";

    /// <summary>Spelled-out name, for release notes, the installer and the README.</summary>
    public const string FullName = "Liquid Glass Hardware Monitoring";

    /// <summary>
    /// The initials as one row of four letters on a glass tile. Each letter gets
    /// the same cell width and is centred inside it, so the block stays symmetric
    /// no matter how wide "G" or "M" happen to draw - centring the two rows on
    /// their own measured widths made LG and HM start at different x positions,
    /// which read as a crooked mark.
    /// </summary>
    /// <param name="letters">
    /// False drops the monogram and keeps the tile alone. A 16 px icon has ~4 px
    /// of cap height, where four letters turn into a grey smear; the shell
    /// renders that size first, so the small frames are tile-only.
    /// </param>
    public static void Mark(Graphics g, RectangleF r, bool letters = true)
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

        if (letters)
        {
            const string word = "LGHM";
            float avail = r.Width * 0.86f;

            // Fit the row to the tile instead of trusting a fixed ratio: the
            // letters are proportional, so "LGHM" at 34% of the height was wider
            // than the tile and the G collided with the H.
            var font = Theme.Font(r.Height * 0.30f, FontStyle.Bold);
            var widths = new float[word.Length];
            float total = 0f;
            for (int i = 0; i < word.Length; i++)
            {
                widths[i] = Glass.Width(g, word[i].ToString(), font);
                total += widths[i];
            }
            if (total > avail)
            {
                // Theme.Font hands out shared, cached instances - never dispose
                // one, the same size is reused by the wordmark further on.
                font = Theme.Font(r.Height * 0.30f * (avail / total) * 0.97f, FontStyle.Bold);
                total = 0f;
                for (int i = 0; i < word.Length; i++)
                {
                    widths[i] = Glass.Width(g, word[i].ToString(), font);
                    total += widths[i];
                }
            }

            // One shared gap between glyphs, so the spacing is even and the block
            // is centred by its measured width rather than by cell count.
            float gap = word.Length > 1 ? (avail - total) / (word.Length - 1) : 0f;
            float x = r.X + (r.Width - avail) / 2f + (avail - (total + gap * (word.Length - 1))) / 2f;

            using var ink = new SolidBrush(Color.FromArgb(251, 255, 255, 255));
            using var centre = new StringFormat
            {
                Alignment = StringAlignment.Center,
                LineAlignment = StringAlignment.Center,
                FormatFlags = StringFormatFlags.NoWrap,
            };

            for (int i = 0; i < word.Length; i++)
            {
                g.DrawString(word[i].ToString(), font, ink,
                    new RectangleF(x, r.Y, widths[i], r.Height), centre);
                x += widths[i] + gap;
            }
        }

        using var edge = new Pen(Color.FromArgb(112, 255, 255, 255), Math.Max(1f, r.Width * 0.04f));
        g.DrawPath(edge, Glass.RoundRect(r, radius));
    }

    /// <summary>
    /// Mark + the name, e.g. for the panel header. The monogram is suppressed
    /// here on purpose: the tile would spell LGHM and the wordmark right next to
    /// it repeats the same four letters, which reads as a rendering bug. The icon
    /// keeps the letters, because a bare gradient square is anonymous at 32 px.
    /// Passing <paramref name="maxWidth"/> shrinks the text until it fits, which
    /// is what keeps the name from running under the header buttons on a narrow
    /// panel. Returns its width.
    /// </summary>
    public static float Lockup(Graphics g, float x, float y, float markSize, float fontSize,
                               float maxWidth = 0f)
    {
        Mark(g, new RectangleF(x, y, markSize, markSize), letters: false);

        float gap = markSize * 0.36f;
        float tx = x + markSize + gap;
        float room = maxWidth > 0 ? maxWidth - markSize - gap : float.MaxValue;

        string name = Name;
        var font = Theme.Font(fontSize, FontStyle.Bold);
        float width = Glass.Width(g, name, font);

        // Kept for the narrow-panel case: the header has to end before the icon
        // buttons start, so shrink in small steps rather than truncating a name.
        while (width > room && fontSize > 6.5f)
        {
            fontSize -= 0.5f;
            font = Theme.Font(fontSize, FontStyle.Bold);
            width = Glass.Width(g, name, font);
        }

        // Centre on the measured glyph box, not on the nominal size: GDI+ text
        // carries internal leading that would otherwise push it below centre.
        float textH = g.MeasureString(name, font).Height;
        float ty = y + (markSize - textH) / 2f;

        Glass.Text(g, name, font, Theme.TextPrimary, tx, ty);
        return tx + width - x;
    }

    // ------------------------------------------------------------ application icon

    private static readonly int[] IconSizes = { 16, 20, 24, 32, 40, 48, 64, 128, 256 };

    /// <summary>
    /// Writes the mark as a multi-resolution .ico. The file is committed and
    /// referenced by both the apphost (csproj ApplicationIcon) and the installer,
    /// so the icon in Explorer, the shortcut and the setup wizard is the same
    /// drawing as the panel header rather than a hand-exported bitmap that
    /// drifts. Regenerate with <c>--make-icon</c> after touching Mark().
    /// </summary>
    public static void SaveIco(string path)
    {
        var frames = new List<(int Size, bool Png, byte[] Data)>();
        foreach (int size in IconSizes)
        {
            using var bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                g.Clear(Color.Transparent);
                // Below 32 px the monogram is three pixels of grey; keep the tile.
                Mark(g, new RectangleF(0, 0, size, size), letters: size >= 32);
            }

            // 256 is the only size the shell reads as PNG; everything else stays
            // an uncompressed DIB so XP-era code paths (and some shell extensions)
            // still see it.
            bool png = size >= 256;
            byte[] data;
            if (png)
            {
                using var ms = new MemoryStream();
                bmp.Save(ms, ImageFormat.Png);
                data = ms.ToArray();
            }
            else
            {
                data = EncodeDib(bmp);
            }
            frames.Add((size, png, data));
        }

        using var output = new MemoryStream();
        using (var w = new BinaryWriter(output, System.Text.Encoding.ASCII, leaveOpen: true))
        {
            w.Write((short)0);              // reserved
            w.Write((short)1);              // 1 = icon
            w.Write((short)frames.Count);

            int offset = 6 + 16 * frames.Count;
            foreach (var f in frames)
            {
                // 0 means 256 in the directory entry.
                w.Write((byte)(f.Size >= 256 ? 0 : f.Size));
                w.Write((byte)(f.Size >= 256 ? 0 : f.Size));
                w.Write((byte)0);           // palette entries
                w.Write((byte)0);           // reserved
                w.Write((short)1);          // colour planes
                w.Write((short)32);         // bits per pixel
                w.Write(f.Data.Length);
                w.Write(offset);
                offset += f.Data.Length;
            }
            foreach (var f in frames) w.Write(f.Data);
        }

        File.WriteAllBytes(path, output.ToArray());
    }

    /// <summary>
    /// One 32-bit icon frame: BITMAPINFOHEADER with the doubled height, the
    /// BGRA pixels bottom-up, then the 1-bit AND mask (all zero - the alpha
    /// channel already carries transparency).
    /// </summary>
    private static byte[] EncodeDib(Bitmap bmp)
    {
        int w = bmp.Width, h = bmp.Height;
        using var ms = new MemoryStream();
        using var bw = new BinaryWriter(ms);

        bw.Write(40);           // biSize
        bw.Write(w);            // biWidth
        bw.Write(h * 2);        // biHeight: XOR image + AND mask
        bw.Write((short)1);     // biPlanes
        bw.Write((short)32);    // biBitCount
        bw.Write(0);            // biCompression: BI_RGB
        bw.Write(w * h * 4);    // biSizeImage
        bw.Write(0);            // biXPelsPerMeter
        bw.Write(0);            // biYPelsPerMeter
        bw.Write(0);            // biClrUsed
        bw.Write(0);            // biClrImportant

        var data = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            int stride = Math.Abs(data.Stride);
            var row = new byte[stride];
            for (int y = h - 1; y >= 0; y--)
            {
                Marshal.Copy(IntPtr.Add(data.Scan0, y * data.Stride), row, 0, stride);
                bw.Write(row, 0, w * 4);
            }
        }
        finally
        {
            bmp.UnlockBits(data);
        }

        int maskStride = (w + 31) / 32 * 4;
        bw.Write(new byte[maskStride * h]);
        bw.Flush();
        return ms.ToArray();
    }
}
