// The tray panel. Layout follows the iOS control centre: a header, two hero
// cards, then three grouped glass cards (performance / resources / processes).
// The six bare text blocks of 0.7.0 are gone - dense rows sitting directly on
// the body were the main reason the panel read as a terminal.
using System.Drawing;
using System.Drawing.Drawing2D;

namespace LGHM;

internal sealed class PanelView
{
    public float Scale { get; set; } = 1f;
    public int OpacityPercent { get; set; } = 88;
    public Inventory Info { get; set; } = new();
    public Snapshot Snap { get; set; } = new();

    public readonly History CpuHist = new(72);
    public readonly History GpuHist = new(72);
    public readonly History RamHist = new(72);
    public readonly History NetHist = new(72);

    public readonly Dictionary<string, RectangleF> Hits = new();
    public string Hover { get; set; } = "";

    private double _netPeak = 64;

    public void Update(Snapshot s)
    {
        Snap = s;
        CpuHist.Push(s.CpuLoad);
        GpuHist.Push(s.GpuLoad);
        RamHist.Push(s.RamLoad);
        double kb = s.NetDownBps / 1024.0;
        NetHist.Push(kb);
        _netPeak = Math.Max(_netPeak, kb);
    }

    private float S(float v) => v * Scale;

    // ------------------------------------------------------------ measurement

    public (int Width, int Height) Size()
    {
        int w = (int)S(Theme.DesignWidth) + Theme.ShadowMargin * 2;
        int h = (int)Paint(null) + Theme.ShadowMargin * 2;
        return (w, h);
    }

    public Bitmap Render()
    {
        var (w, h) = Size();
        var bmp = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(bmp);
        Glass.Prepare(g);
        g.Clear(Color.Transparent);

        int m = Theme.ShadowMargin;
        var body = new RectangleF(m, m, w - m * 2, h - m * 2);

        Glass.OuterShadow(g, body, S(Theme.RadiusOuter), (int)(m * 0.85f), 80);
        Glass.Body(g, body, S(Theme.RadiusOuter), OpacityPercent);

        Hits.Clear();
        g.SetClip(body, CombineMode.Intersect);
        PaintContent(g, body);
        g.ResetClip();

        Glass.SpecularRim(g, body, S(Theme.RadiusOuter));

        if (!string.IsNullOrEmpty(Hover) && Hits.TryGetValue(Hover, out var hit))
            PaintTooltip(g, hit);

        return bmp;
    }

    private int Paint(Graphics? g)
    {
        // Measurement pass: same code path, no drawing, so height can never
        // drift from what is painted.
        if (g is null)
        {
            var probe = new Bitmap(1, 1);
            using var pg = Graphics.FromImage(probe);
            return PaintContent(pg, new RectangleF(0, 0, S(Theme.DesignWidth), 100000));
        }
        return 0;
    }

    private int PaintContent(Graphics g, RectangleF body)
    {
        float pad = S(Theme.Pad);
        float x = body.X + pad;
        float w = body.Width - pad * 2;
        float y = body.Y + pad;

        y = PaintHeader(g, x, y, w);
        y = PaintMachineCard(g, x, y + S(13), w);
        y = PaintGroup(g, x, y + S(15), w, Theme.AccentCyan, PaintPerfInner);
        y = PaintGroup(g, x, y + S(15), w, Theme.AccentGreen, PaintResourceInner);
        y = PaintGroup(g, x, y + S(15), w, Theme.AccentPurple, PaintProcInner);

        return (int)(y + pad - body.Y);
    }

    /// <summary>
    /// Measures the inner content on a throwaway surface, paints the glass card
    /// first, then paints the content at the same coordinates. Both passes use
    /// identical coordinates, so hit rectangles and the measured height always
    /// agree with what is actually drawn.
    /// </summary>
    private float PaintGroup(Graphics g, float x, float y, float w, Color accent,
                             Func<Graphics, float, float, float, float> inner)
    {
        // Content is inset from the card outline. Without this, labels and
        // progress bars sat exactly on the rounded border and read as
        // overlapping frames.
        float inset = S(16);
        float cx = x + inset, cw = w - inset * 2;
        float contentY = y + S(15);
        float bottom;
        using (var probe = new Bitmap(1, 1))
        using (var pg = Graphics.FromImage(probe))
        {
            Glass.Prepare(pg);
            bottom = inner(pg, cx, contentY, cw);
        }

        float h = Math.Max(S(56), bottom - y + S(15));
        Glass.Card(g, new RectangleF(x, y, w, h), S(Theme.RadiusCard), accent);
        inner(g, cx, contentY, cw);
        return y + h;
    }

    // ---------------------------------------------------------------- header

    private float PaintHeader(Graphics g, float x, float y, float w)
    {
        // The lockup replaces the old "硬件监控" text: the product already has a
        // name, and a word in 14 px bold was the least distinctive part of the
        // panel. The clock and the "管理员权限" tag are gone too - the elevation
        // state is only worth mentioning when it is wrong.
        Brand.Lockup(g, x, y + S(1), S(36), S(13), w - S(160));

        float bs = S(25);
        float by = y + S(4);
        float cx = x + w - bs;
        foreach (var (key, glyph) in new[]
                 {
                     ("close", "close"), ("pin", "pin"), ("gear", "gear"), ("proc", "proc"), ("info", "info")
                 })
        {
            Hits[key] = new RectangleF(cx, by, bs, bs);
            PaintButton(g, cx, by, bs, glyph, Hover == key);
            cx -= bs + S(5);
        }

        return y + S(38);
    }

    private void PaintButton(Graphics g, float x, float y, float size, string glyph, bool hover)
    {
        if (hover)
        {
            using var fill = new SolidBrush(Theme.HoverFill);
            g.FillEllipse(fill, x, y, size, size);
            using var edge = new Pen(Theme.HoverEdge, 1);
            g.DrawEllipse(edge, x, y, size, size);
        }

        var color = hover ? Theme.TextPrimary : Theme.ButtonIdle;
        float cx = x + size / 2f, cy = y + size / 2f;
        using var pen = new Pen(color, Math.Max(1, S(1.4f))) { StartCap = LineCap.Round, EndCap = LineCap.Round };

        switch (glyph)
        {
            case "close":
                g.DrawLine(pen, cx - S(4), cy - S(4), cx + S(4), cy + S(4));
                g.DrawLine(pen, cx + S(4), cy - S(4), cx - S(4), cy + S(4));
                break;
            case "pin":
                using (var b = new SolidBrush(color))
                    g.FillEllipse(b, cx - S(3), cy - S(6.5f), S(6), S(6));
                g.DrawLine(pen, cx, cy - S(0.5f), cx, cy + S(6));
                break;
            case "gear":
                g.DrawEllipse(pen, cx - S(5.5f), cy - S(5.5f), S(11), S(11));
                g.DrawEllipse(pen, cx - S(2), cy - S(2), S(4), S(4));
                break;
            case "proc":
                g.DrawRectangle(pen, cx - S(5), cy - S(6), S(10), S(8));
                g.DrawLine(pen, cx - S(6), cy + S(4), cx + S(6), cy + S(4));
                break;
            case "info":
                g.DrawEllipse(pen, cx - S(6), cy - S(6), S(12), S(12));
                using (var b = new SolidBrush(color))
                    g.FillEllipse(b, cx - S(0.9f), cy - S(3.2f), S(1.8f), S(1.8f));
                g.DrawLine(pen, cx, cy - S(0.4f), cx, cy + S(3.2f));
                break;
        }
    }

    // ------------------------------------------------------- machine card

    /// <summary>
    /// Three facts in a grid: system, board, uptime. Uptime lives here rather
    /// than in the header because it changes slowly and belongs with the other
    /// "what is this machine" answers. The whole card opens the inventory.
    /// </summary>
    private float PaintMachineCard(Graphics g, float x, float y, float w)
    {
        float h = S(90);
        var rect = new RectangleF(x, y, w, h);
        bool hover = Hover == "info";
        Glass.Card(g, rect, S(Theme.RadiusCard), Theme.AccentBlue, hover ? 236 : 214);
        Hits["info"] = rect;

        float padx = S(14);
        float inner = w - padx * 2;

        // Bold, mid-contrast labels: the old 9 px TextFaint labels disappeared
        // on the translucent card once the wallpaper showed through.
        var lab = Theme.Font(S(11.5f), FontStyle.Bold);
        var val = Theme.Font(S(11.5f));

        string os = string.IsNullOrEmpty(Info.OsText) ? OsShort() : Info.OsText;
        string uptime = Snap.UptimeHours > 0 ? Theme.Uptime(Snap.UptimeHours) : "--";

        // Two rows instead of three columns: the board name is the longest
        // string on this card ("TUF GAMING B660M-PLUS WIFI D4") and a third of
        // the width was never enough for it.
        Glass.Text(g, "系统", lab, Theme.TextMuted, x + padx, y + S(8));
        Glass.Text(g, Terse(g, os, val, inner * 0.68f), val, Theme.TextPrimary, x + padx, y + S(29));

        float labW = Glass.Width(g, "已运行", lab);
        Glass.Text(g, "已运行", lab, Theme.TextMuted, x + w - padx - labW, y + S(8));
        float valW = Glass.Width(g, uptime, val);
        Glass.Text(g, uptime, val, Theme.TextPrimary, x + w - padx - valW, y + S(29));

        Glass.Text(g, "主板", lab, Theme.TextMuted, x + padx, y + S(50));
        Glass.Text(g, Terse(g, BoardShort(), val, inner), val, Theme.TextPrimary, x + padx, y + S(71));

        // Only worth a line when it is wrong: the manifest requests elevation,
        // so a non-elevated process is the exception, and it is why every
        // temperature reads "--".
        if (!Snap.Elevated)
        {
            Glass.Text(g, "未以管理员运行 · 温度与风扇不可读", Theme.Font(S(11.5f)),
                Theme.AccentOrange, x + S(2), y + h + S(5));
            return y + h + S(17);
        }

        return y + h;
    }

    // ---------------------------------------------------------------- gauges

    private void PaintGauge(Graphics g, float cx, float cy, double? load, Color accent,
                            string caption)
    {
        var cap = Theme.Font(S(11.5f), FontStyle.Bold);
        float cw = Glass.Width(g, caption, cap);
        Glass.Text(g, caption, cap, Theme.TextSecondary, cx - cw / 2f, cy - S(52));

        double frac = (load ?? 0) / 100.0;
        Glass.Donut(g, new PointF(cx, cy), S(22), S(5), frac, accent,
            load is null ? "--" : $"{load.Value:0.#}%");
        // No temperature caption here: each device column below already has a
        // 温度 row, so a second reading under the dial was pure duplication.
    }

    // ------------------------------------------------------- performance card

    private float PaintPerfInner(Graphics g, float x, float y, float w)
    {
        // Occupancy dials now share the CPU/GPU card. Two separate cards left a
        // large empty gap between them and duplicated the rounded rim.
        float half = w / 2f;
        float cy = y + S(54);
        PaintGauge(g, x + half / 2f, cy, Snap.CpuLoad, Theme.AccentCyan, "CPU 占用");
        PaintGauge(g, x + half + half / 2f, cy, Snap.GpuLoad, Theme.AccentOrange, "GPU 占用");
        using (var sep = new Pen(Theme.SubtleEdge, 1))
            g.DrawLine(sep, x + half, y + S(10), x + half, y + S(84));
        // Dial bottom is y+81; the device titles start at y+92. No duplicated
        // temperature line in between any more.
        y += S(92);

        string clock = Snap.CpuClockMhz is double mhz ? $"{mhz / 1000.0:0.00} GHz" : "--";
        string power = Snap.CpuPower is double p ? $"{p:0.0} W" : "--";
        string fan = Snap.FanCpu is double f ? $"{f:0} RPM" : NoSensorText();
        string cpuTemp = Snap.CpuTemp is null ? NoSensorText() : Theme.Temp(Snap.CpuTemp);

        // Left column is CPU, right column is GPU: one device per column with
        // its four readings stacked, not a 2x2 grid of mixed fields.
        float gap = S(16);
        float colW = (w - gap) / 2f;
        float left = PaintDeviceColumn(g, x, y, colW, "cpu", "处理器", ShortCpuName(),
            Theme.AccentCyan, new[]
            {
                ("温度", cpuTemp, Theme.TempColor(Snap.CpuTemp)),
                ("频率", clock, Theme.TextPrimary),
                ("功耗", power, Theme.TextPrimary),
                ("风扇", fan, Theme.TextPrimary),
            });
        float right = PaintDeviceColumn(g, x + colW + gap, y, colW, "gpu", "显卡", ShortGpuName(),
            Theme.AccentOrange, new[]
            {
                ("温度", Theme.Temp(Snap.GpuTemp), Theme.TempColor(Snap.GpuTemp)),
                ("核心频率", Snap.GpuClockMhz is double gc ? $"{gc:0} MHz" : "--", Theme.TextPrimary),
                ("显存频率", Snap.GpuMemClockMhz is double gm ? $"{gm:0} MHz" : "--", Theme.TextPrimary),
                ("功耗", Snap.GpuPower is double gp ? $"{gp:0} W" : "--", Theme.TextPrimary),
            });
        using (var sep = new Pen(Theme.SubtleEdge, 1))
            g.DrawLine(sep, x + colW + gap / 2, y + S(4),
                x + colW + gap / 2, Math.Max(left, right) - S(6));
        y = Math.Max(left, right) + S(6);

        // dedicated VRAM, laid out like the reference "独立显存" block
        y += S(14);
        double usedMb = Snap.GpuMemUsedMb ?? 0;
        double totalMb = Snap.GpuMemTotalMb ?? 0;
        double frac = totalMb > 0 ? usedMb / totalMb : 0;

        var small = Theme.Font(S(11.5f));
        string label = totalMb > 0 ? $"{usedMb / 1024:0.0} / {totalMb / 1024:0.0} GB" : "无传感器";
        float lw = Glass.Width(g, label, small);
        Glass.Text(g, label, small, Theme.TextSecondary, x + w - lw, y);

        string used = totalMb > 0 ? $"显存占用 {frac * 100:0.#}%" : "显存占用";
        Glass.Text(g, used, small, Theme.TextMuted, x, y);

        y += S(22);
        Glass.Bar(g, new RectangleF(x, y, w, S(6)), frac, Theme.AccentOrange);
        y += S(10);
        return y;
    }

    /// <summary>
    /// One device as a vertical label/value list: CPU on the left, GPU on the
    /// right, with a divider between them. No 2x2 grid, no mixed-field cells.
    /// </summary>
    private float PaintDeviceColumn(Graphics g, float x, float y, float w, string icon,
        string title, string subtitle, Color accent,
        (string Label, string Value, Color Color)[] items)
    {
        float iconSize = S(13);
        Glass.Icon(g, new RectangleF(x, y + S(3), iconSize, iconSize), icon, accent);
        Glass.Text(g, title, Theme.Font(S(12.5f), FontStyle.Bold), Theme.TextPrimary, x + S(20), y);
        y += S(22);

        var sub = Theme.Font(S(11.5f));
        Glass.Text(g, Terse(g, subtitle, sub, w - S(20)), sub, Theme.TextMuted, x + S(20), y);
        y += S(22);

        // Labels and readings share one font and one baseline. The old
        // 10.5pt label / 12.5pt value pairing made every right-hand number
        // look bigger and sit higher than its own label.
        var row = Theme.Font(S(11.5f), FontStyle.Bold);
        foreach (var it in items)
        {
            Glass.Text(g, it.Label, row, Theme.TextMuted, x, y);
            float vw = Glass.Width(g, it.Value, row);
            Glass.Text(g, it.Value, row, it.Color, x + w - vw, y);
            y += S(28);
        }
        return y - S(6);
    }

    /// <summary>
    /// What to show where a temperature or fan reading would go. "无传感器" is
    /// wrong on a machine that just has not installed the driver yet, and a
    /// first run installs it automatically - so say that instead.
    /// </summary>
    private string NoSensorText() => Snap.Driver switch
    {
        DriverState.Installing => "安装驱动…",
        DriverState.NeedsReboot => "重启后生效",
        DriverState.Missing => "驱动未安装",
        _ => Snap.Elevated ? "无传感器" : "需管理员权限",
    };

    // --------------------------------------------------------- resource card

    private float PaintResourceInner(Graphics g, float x, float y, float w)
    {
        // The inventory sheet carries brand / part number / timings. On the
        // home card only type + speed matter, so keep that pair short enough
        // that it never needs clipping.
        string spec = string.Join(" · ", new[]
        {
            Info.RamType,
            string.IsNullOrEmpty(Info.RamSpeed) ? "" : Info.RamSpeed + "MHz",
        }.Where(s => !string.IsNullOrWhiteSpace(s)));

        y = SectionTitle(g, x, y, w, "ram", "物理内存", spec, Theme.AccentGreen, RamHist, 0, 100);

        double used = Snap.RamUsedGb ?? 0, total = Snap.RamTotalGb ?? 0;
        double frac = total > 0 ? used / total : 0;

        var small = Theme.Font(S(11.5f));
        string numbers = total > 0 ? $"{used:0.0} / {total:0.0} GB" : "--";
        float nw = Glass.Width(g, numbers, small);
        Glass.Text(g, numbers, small, Theme.TextPrimary, x + w - nw, y);

        string pct = total > 0 ? $"占用 {frac * 100:0.#}%" : "占用";
        Glass.Text(g, pct, small, Theme.TextMuted, x, y);

        y += S(22);
        Glass.Bar(g, new RectangleF(x, y, w, S(6)), frac, Theme.AccentGreen);
        y += S(9);

        y += S(14);
        y = SectionTitle(g, x, y, w, "net", "网络", Snap.NetName, Theme.AccentTeal, NetHist,
            0, Math.Max(64, _netPeak * 1.35));

        var val = Theme.Font(S(11.5f), FontStyle.Bold);
        string down = "↓ " + Theme.Rate(Snap.NetDownBps);
        string up = "↑ " + Theme.Rate(Snap.NetUpBps);
        Glass.Text(g, down, val, Theme.TextPrimary, x, y);
        Glass.Text(g, up, val, Theme.TextSecondary, x + Glass.Width(g, down, val) + S(14), y);

        string ping = Snap.PingMs is int ms ? $"Ping {ms} ms" : "Ping --";
        float pw = Glass.Width(g, ping, small);
        Glass.Text(g, ping, small, Theme.TextMuted, x + w - pw, y + S(2));

        y += S(22);
        y += S(14);

        y = SectionTitle(g, x, y, w, "disk", "存储", Snap.DiskName, Theme.AccentBlue, null);

        double free = Snap.DiskFreeGb ?? 0, diskTotal = Snap.DiskTotalGb ?? 0;
        double diskUsed = Math.Max(0, diskTotal - free);
        double diskFrac = diskTotal > 0 ? diskUsed / diskTotal : 0;

        string diskNumbers = diskTotal > 0
            ? $"已用 {diskUsed:0.#} GB / {diskTotal:0.#} GB · 剩余 {free:0.#} GB"
            : "--";
        Glass.Text(g, diskNumbers, small, Theme.TextSecondary, x, y);

        string temp = Snap.DiskTemp is double t ? $"{t:0}°C" : "";
        if (!string.IsNullOrEmpty(temp))
        {
            float tw = Glass.Width(g, temp, small);
            Glass.Text(g, temp, small, Theme.TempColor(Snap.DiskTemp), x + w - tw, y);
        }

        y += S(22);
        Glass.Bar(g, new RectangleF(x, y, w, S(6)), diskFrac, Theme.AccentBlue);
        y += S(10);
        return y;
    }

    // --------------------------------------------------------- process card

    private float PaintProcInner(Graphics g, float x, float y, float w)
    {
        y = SectionTitle(g, x, y, w, "proc", "高占用进程",
            Snap.Processes.Count > 1 ? "按内存排序" : "", Theme.AccentPurple, null);

        var head = Theme.Font(S(11.5f), FontStyle.Bold);
        var body = Theme.Font(S(11.5f), FontStyle.Bold);

        Glass.Text(g, "内存", head, Theme.TextMuted, x + w - S(76), y, Glass.Right);
        Glass.Text(g, "% CPU", head, Theme.TextMuted, x + w - S(12), y, Glass.Right);
        y += S(22);

        // Always reserve three rows so the measured height matches the painted
        // height even before the first sample arrives.
        for (int i = 0; i < 3; i++)
        {
            if (i >= Snap.Processes.Count)
            {
                y += S(28);
                continue;
            }

            var p = Snap.Processes[i];
            var rect = new RectangleF(x, y - S(2), w, S(28));
            Hits["proc:" + i] = rect;

            if (Hover == "proc:" + i)
            {
                using var hover = new SolidBrush(Theme.HoverFill);
                g.FillRectangle(hover, rect);
            }

            string name = Terse(g, p.Name, body, w - S(150));
            Glass.Text(g, name, body, Theme.TextPrimary, x, y);

            string mem = p.MemMb >= 1024 ? $"{p.MemMb / 1024:0.0} GB" : $"{p.MemMb:0} MB";
            float mw = Glass.Width(g, mem, body);
            Glass.Text(g, mem, body, Theme.TextSecondary, x + w - S(160) + (S(84) - mw), y);

            string cpu = $"{p.Cpu:0.0}";
            float cw = Glass.Width(g, cpu, body);
            Glass.Text(g, cpu, body, Theme.TextSecondary, x + w - S(62) + (S(50) - cw), y);

            y += S(28);
        }

        return y - S(2);
    }

    // ------------------------------------------------------------- shared

    private float SectionTitle(Graphics g, float x, float y, float w, string icon, string title,
                               string subtitle, Color accent, History? hist, double min = 0, double max = 100)
    {
        float iconSize = S(13);
        Glass.Icon(g, new RectangleF(x, y + S(4), iconSize, iconSize), icon, accent);
        Glass.Text(g, title, Theme.Font(S(12.5f), FontStyle.Bold), Theme.TextPrimary, x + S(20), y + S(1));

        float titleW = Glass.Width(g, title, Theme.Font(S(12.5f), FontStyle.Bold));
        float subX = x + S(20) + titleW + S(8);
        float subMax = w - (subX - x) - (hist is not null ? S(92) : S(4));
        if (!string.IsNullOrEmpty(subtitle) && subMax > S(30))
        {
            string sub = Terse(g, subtitle, Theme.Font(S(11.5f)), subMax);
            Glass.Text(g, sub, Theme.Font(S(11.5f)), Theme.TextSecondary, subX, y + S(3));
        }

        if (hist is not null)
            Glass.Sparkline(g, new RectangleF(x + w - S(86), y + S(2), S(86), S(15)),
                hist.Values(), accent, min, max, fill: false);

        return y + S(22);
    }

    /// <summary>
    /// Home view only: full hardware names live in the inventory sheet, so an
    /// over-long subtitle is cut at a word boundary instead of ellipsised.
    /// No "…" on the panel - a clipped "DDR4" beats "金士顿 · DDR4 · 2400…".
    /// </summary>
    private static string Terse(Graphics g, string text, Font font, float maxWidth)
    {
        if (string.IsNullOrEmpty(text)) return "";
        if (Glass.Width(g, text, font) <= maxWidth) return text;
        var kept = new List<string>();
        foreach (string part in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            string candidate = kept.Count == 0 ? part : string.Join(" ", kept) + " " + part;
            if (Glass.Width(g, candidate, font) > maxWidth) break;
            kept.Add(part);
        }
        return string.Join(" ", kept).TrimEnd(' ', '·').Trim();
    }

    /// <summary>Window coordinates map 1:1 to bitmap pixels, so no offset math here.</summary>
    public string HitTest(int windowX, int windowY)
    {
        foreach (var (key, r) in Hits)
            if (r.Contains(windowX, windowY)) return key;
        return "";
    }

    /// <summary>Board name without the vendor token, which the form factor already implies.</summary>
    private string BoardShort()
    {
        string b = Info.Board;
        if (string.IsNullOrEmpty(b)) return string.IsNullOrEmpty(Snap.BoardName) ? "本机" : Snap.BoardName;
        int sp = b.IndexOf(' ');
        if (sp > 0 && sp <= 6) b = b[(sp + 1)..];
        return b;
    }

    /// <summary>"Windows 11 Pro 23H2 · Build 22631 64位" → "Windows 11 Pro 23H2".</summary>
    private string OsShort()
    {
        string os = Info.OsSummary;
        if (string.IsNullOrEmpty(os)) os = Snap.OsName;
        int cut = os.IndexOf('·');
        if (cut > 0) os = os[..cut].TrimEnd();
        return os;
    }

    private string ShortGpuName()
    {
        string name = Info.Gpus.Count > 0 ? Info.Gpus[0] : Snap.GpuName;
        if (string.IsNullOrEmpty(name)) return "";
        foreach (var prefix in new[] { "AMD Radeon ", "NVIDIA GeForce ", "Intel Arc ", "Intel " })
            if (name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            { name = name[prefix.Length..]; break; }
        // No fixed cut: Fit() in PaintDeviceColumn trims only when the column
        // is actually too narrow, so "RX 6650 XT" and "RTX 4090 Laptop GPU"
        // keep their real model instead of a chopped prefix.
        return name;
    }

    /// <summary>
    /// "12th Gen Intel(R) Core(TM) i5-12400F" → "i5-12400F". The registry
    /// brand string never fits a half-width column; ellipsising it only shows
    /// the marketing words and hides the model, so keep the model token.
    /// </summary>
    private string ShortCpuName()
    {
        string name = Snap.CpuName;
        if (string.IsNullOrEmpty(name)) name = Info.Cpu;
        if (string.IsNullOrEmpty(name)) return "";

        name = name.Replace("(R)", "").Replace("(TM)", "").Replace("(C)", "");
        while (name.Contains("  ")) name = name.Replace("  ", " ");
        name = name.Trim();

        int ryzen = name.IndexOf("Ryzen", StringComparison.OrdinalIgnoreCase);
        if (ryzen >= 0)
        {
            string[] tail = name[ryzen..].Split(' ');
            return string.Join(" ", tail.Take(3));
        }

        foreach (string token in name.Split(' '))
        {
            string t = token.TrimEnd(',', '.');
            if (IsCpuModel(t)) return t;
        }

        // No recognisable model: strip generation / clock / brand words rather
        // than showing "12th Gen Intel Core(...".
        int gen = name.IndexOf("Gen ", StringComparison.OrdinalIgnoreCase);
        if (gen >= 0 && gen < 8) name = name[(gen + 4)..].Trim();
        int at = name.IndexOf(" @ ", StringComparison.Ordinal);
        if (at > 0) name = name[..at].Trim();
        foreach (var prefix in new[] { "Intel Core ", "Intel ", "AMD " })
            if (name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            { name = name[prefix.Length..]; break; }
        return name;
    }

    private static bool IsCpuModel(string t)
    {
        if (t.Length < 4 || t.Length > 14) return false;
        int digits = 0;
        foreach (char ch in t) if (char.IsDigit(ch)) digits++;
        if (digits < 3) return false;
        char first = char.ToLowerInvariant(t[0]);
        return (first == 'i' && t.Length > 1 && "3579".Contains(t[1]))
            || char.IsDigit(first);
    }

    private void PaintTooltip(Graphics g, RectangleF hit)
    {
        string text = Hover switch
        {
            "close" => "关闭面板",
            "pin" => "固定在桌面",
            "gear" => "设置",
            "proc" => "进程管理",
            "info" => "硬件信息",
            _ => Hover.StartsWith("proc:") ? "打开进程管理" : "",
        };
        if (string.IsNullOrEmpty(text)) return;

        var f = Theme.Font(S(11.5f), FontStyle.Bold);
        float tw = Glass.Width(g, text, f);
        float w = tw + S(16), h = S(22);
        float x = Math.Clamp(hit.X + hit.Width / 2 - w / 2, S(10), S(Theme.DesignWidth) - w - S(10));
        float y = hit.Bottom + S(6);

        var rect = new RectangleF(x, y, w, h);
        using (var p = Glass.RoundRect(rect, S(6)))
        using (var b = new SolidBrush(Theme.TooltipFill))
            g.FillPath(b, p);
        using (var p = Glass.RoundRect(rect, S(6)))
        using (var pen = new Pen(Theme.TooltipEdge, 1))
            g.DrawPath(pen, p);

        Glass.Text(g, text, f, Color.White, x + S(8), y + S(4));
    }
}
