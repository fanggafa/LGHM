// The three sheets that hang off the panel: hardware inventory, process manager
// and settings. Same glass material, same typography, no child controls.
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Diagnostics;

namespace LGHM;

internal abstract class SheetView
{
    public float Scale { get; set; } = 1f;
    public string Hover { get; set; } = "";
    public readonly Dictionary<string, RectangleF> Hits = new();
    public Inventory Info { get; set; } = new();

    public abstract int BodyWidth { get; }

    protected float S(float v) => v * Scale;

    public (int Width, int Height) Size()
    {
        int w = (int)S(BodyWidth) + Theme.ShadowMargin * 2;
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

        Glass.OuterShadow(g, body, S(Theme.RadiusOuter), (int)(m * 0.85f), 110);
        Glass.Body(g, body, S(Theme.RadiusOuter), 94);
        Hits.Clear();
        g.SetClip(body, CombineMode.Intersect);
        PaintContent(g, body);
        g.ResetClip();
        Glass.SpecularRim(g, body, S(Theme.RadiusOuter));

        return bmp;
    }

    private int Paint(Graphics? g)
    {
        if (g is null)
        {
            using var probe = new Bitmap(1, 1);
            using var pg = Graphics.FromImage(probe);
            return PaintContent(pg, new RectangleF(0, 0, S(BodyWidth), 100000));
        }
        return 0;
    }

    protected abstract int PaintContent(Graphics g, RectangleF body);

    public string HitTest(int windowX, int windowY)
    {
        foreach (var (key, r) in Hits)
            if (r.Contains(windowX, windowY)) return key;
        return "";
    }

    // -- shared pieces ----------------------------------------------------

    protected float PaintTitle(Graphics g, RectangleF body, string title, string subtitle)
    {
        float pad = S(20);
        float x = body.X + pad, y = body.Y + S(16);

        Glass.Text(g, title, Theme.Font(S(17), FontStyle.Bold), Theme.TextPrimary, x, y);
        if (!string.IsNullOrEmpty(subtitle))
            Glass.Text(g, Theme.Fit(g, subtitle, Theme.Font(S(10.5f)), body.Width - pad * 2 - S(40)),
                Theme.Font(S(10.5f)), Theme.TextSecondary, x, y + S(25));

        float bs = S(26);
        float bx = body.Right - pad - bs;
        var rect = new RectangleF(bx, y - S(2), bs, bs);
        Hits["close"] = rect;

        if (Hover == "close")
        {
            using var fill = new SolidBrush(Theme.SubtleHover);
            g.FillEllipse(fill, rect);
        }
        var color = Hover == "close" ? Theme.TextPrimary : Theme.TextSecondary;
        float cx = rect.X + bs / 2, cy = rect.Y + bs / 2;
        using var pen = new Pen(color, Math.Max(1, S(1.4f))) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawLine(pen, cx - S(4.5f), cy - S(4.5f), cx + S(4.5f), cy + S(4.5f));
        g.DrawLine(pen, cx + S(4.5f), cy - S(4.5f), cx - S(4.5f), cy + S(4.5f));

        // A little breathing room under the subtitle: the first section label
        // used to sit 3 px below it and read as a second subtitle.
        return y + S(48);
    }

    /// <summary>Small pill button. <paramref name="quiet"/> renders it as an outline instead of a fill.</summary>
    protected void Pill(Graphics g, RectangleF r, string text, Color accent, bool hover, bool quiet = false)
    {
        using (var p = Glass.RoundRect(r, r.Height / 2))
        using (var b = new SolidBrush(quiet
                   ? (hover ? Theme.SubtleHover : Theme.SubtleFill)
                   : Theme.WithAlpha(accent, hover ? 215 : 150)))
            g.FillPath(b, p);

        if (quiet)
        {
            using var p = Glass.RoundRect(r, r.Height / 2);
            using var pen = new Pen(hover ? Theme.SubtleEdge : Theme.WithAlpha(Theme.SubtleEdge, 160), 1);
            g.DrawPath(pen, p);
        }

        var f = Theme.Font(S(10.5f));
        float tw = Glass.Width(g, text, f);
        Glass.Text(g, text, f, quiet ? Theme.TextSecondary : Theme.TextPrimary,
            r.X + (r.Width - tw) / 2, r.Y + S(4));
    }
}

// ---------------------------------------------------------------- details

internal sealed class DetailsSheet : SheetView
{
    public Snapshot Snap { get; set; } = new();
    public override int BodyWidth => 560;

    /// <summary>One hardware item: what it is, the specs under it, and a live value.</summary>
    private sealed record Entry(string Icon, Color Accent, string Label, string Title,
                                List<string> Lines, string Live);

    protected override int PaintContent(Graphics g, RectangleF body)
    {
        float pad = S(20);
        float x = body.X + pad;
        float w = body.Width - pad * 2;
        float y = PaintTitle(g, body, "硬件信息", Subtitle());

        // One column. The names on a real machine (TUF GAMING B660M-PLUS WIFI
        // D4, Predator SSD GM7000 2TB) are the whole point of this sheet, and a
        // two-column grid truncated exactly those strings.
        float gap = S(10);
        foreach (var entry in Entries())
        {
            float h = EntryHeight(entry);
            PaintEntry(g, entry, new RectangleF(x, y, w, h));
            y += h + gap;
        }

        return (int)(y - gap + pad - body.Y);
    }

    private float EntryHeight(Entry e) => S(52) + e.Lines.Count * S(17);

    private void PaintEntry(Graphics g, Entry e, RectangleF r)
    {
        using (var p = Glass.RoundRect(r, S(10)))
        using (var b = new SolidBrush(Theme.SubtleFill))
            g.FillPath(b, p);
        using (var p = Glass.RoundRect(r, S(10)))
        using (var pen = new Pen(Theme.WithAlpha(Theme.SubtleEdge, 90), 1f))
            g.DrawPath(pen, p);

        float padx = S(14);
        float x = r.X + padx;
        float innerW = r.Width - padx * 2;
        float py = r.Y + S(10);

        Glass.Icon(g, new RectangleF(x, py + S(1), S(12), S(12)), e.Icon, e.Accent);
        Glass.Text(g, e.Label, Theme.Font(S(10.5f), FontStyle.Bold), Theme.TextMuted, x + S(18), py);

        // Live reading on the same row as the label: the sheet stays an
        // inventory, but a temperature you can see while reading it costs
        // nothing and answers the next question anyway.
        if (!string.IsNullOrEmpty(e.Live))
        {
            var lf = Theme.Font(S(10.5f));
            float lw = Glass.Width(g, e.Live, lf);
            Glass.Text(g, e.Live, lf, Theme.TextSecondary, r.Right - padx - lw, py + S(0.5f));
        }

        var titleFont = Theme.Font(S(13), FontStyle.Bold);
        Glass.Text(g, Theme.Fit(g, e.Title, titleFont, innerW), titleFont, Theme.TextPrimary,
            x, py + S(15));

        var lineFont = Theme.Font(S(10.5f));
        float ly = py + S(33);
        foreach (var line in e.Lines)
        {
            Glass.Text(g, Theme.Fit(g, line, lineFont, innerW), lineFont, Theme.TextSecondary, x, ly);
            ly += S(17);
        }
    }

    private string Subtitle()
    {
        string kind = string.IsNullOrEmpty(Info.ChassisKind) ? "本机" : Info.ChassisKind;
        string up = Snap.UptimeHours > 0 ? "已运行 " + Theme.Uptime(Snap.UptimeHours) : "刚刚启动";
        return $"{kind} · {up}";
    }

    private List<Entry> Entries()
    {
        var list = new List<Entry>();

        // 系统
        var osLines = new List<string>();
        if (!string.IsNullOrEmpty(Info.OsBuild))
            osLines.Add("Build " + Info.OsBuild + (string.IsNullOrEmpty(Info.OsBits) ? "" : " · " + Info.OsBits));
        list.Add(new Entry("os", Theme.AccentBlue, "系统",
            string.IsNullOrEmpty(Info.OsText) ? OsName() : Info.OsText, osLines,
            Updater.RunningVersion is { Length: > 0 } version ? "v" + version : ""));

        // 主板
        if (!string.IsNullOrEmpty(Info.BoardProduct))
        {
            var board = new List<string>();
            string meta = Join(Info.BoardVendor.Length > 0 ? "厂商 " + Info.BoardVendor : null,
                               Info.Chipset.Length > 0 ? "芯片组 " + Info.Chipset : null);
            if (meta.Length > 0) board.Add(meta);
            if (!string.IsNullOrEmpty(Info.BiosVersion)) board.Add("BIOS " + Info.BiosVersion);
            list.Add(new Entry("board", Theme.AccentPurple, "主板", Info.BoardProduct, board,
                Snap.BoardTemp is double bt ? $"{bt:0} °C" : ""));
        }

        // 处理器
        if (!string.IsNullOrEmpty(Info.Cpu))
        {
            var cpu = new List<string>();
            if (Info.CpuTopology.Length > 0) cpu.Add(Info.CpuTopology);
            if (!string.IsNullOrEmpty(Info.CpuClock)) cpu.Add("基准频率 " + Info.CpuClock);
            list.Add(new Entry("cpu", Theme.AccentCyan, "处理器", Info.Cpu, cpu,
                Join(Snap.CpuTemp is double ct ? $"{ct:0} °C" : null,
                     Snap.CpuLoad is double cl ? $"占用 {cl:0}%" : null)));
        }

        // 显卡
        if (Info.Gpus.Count > 0)
        {
            var gpu = new List<string>();
            string vram = Snap.GpuMemTotalMb is double mb && mb > 0 ? $"{mb / 1024:0.#} GB" : Info.GpuVram;
            if (!string.IsNullOrEmpty(vram)) gpu.Add("显存 " + vram);
            if (!string.IsNullOrEmpty(Info.GpuDriver)) gpu.Add("驱动 " + Info.GpuDriver);
            list.Add(new Entry("gpu", Theme.AccentOrange, "显卡", Info.Gpus[0], gpu,
                Join(Snap.GpuTemp is double gt ? $"{gt:0} °C" : null,
                     Snap.GpuLoad is double gl ? $"占用 {gl:0}%" : null)));
        }

        // 内存
        if (Info.RamTotalGb > 0)
        {
            string speed = Info.RamSpeedMt > 0 && !string.IsNullOrEmpty(Info.RamType)
                ? $"{Info.RamType}-{Info.RamSpeedMt}"
                : Info.RamType;
            string title = string.Join(" ", new[]
            {
                $"{Info.RamTotalGb:0} GB", speed, Info.RamBrand,
            }.Where(s => !string.IsNullOrWhiteSpace(s)));
            var ram = new List<string>();
            string layout = Join(Info.RamCount > 1 ? $"{Info.RamCount} 条" : null,
                                 Info.RamChannels,
                                 Info.RamSpeedMt > 0 ? $"{Info.RamSpeedMt} MT/s" : null);
            if (layout.Length > 0) ram.Add(layout);

            ram.AddRange(Info.RamModules.Take(1));
            if (Info.RamPart.Length > 0 && ram.Count > 0) ram[^1] += " · " + Info.RamPart;
            if (ram.Count == 0 && Info.RamCount > 1) ram.Add($"{Info.RamCount} 条");
            string live = Snap.RamUsedGb is double used && Snap.RamTotalGb is double total && total > 0
                ? $"{used:0.0} / {total:0.0} GB"
                : "";
            list.Add(new Entry("ram", Theme.AccentGreen, "内存", title, ram, live));
        }

        // 存储
        if (Info.DiskItems.Count > 0)
        {
            double totalGb = Info.DiskItems.Sum(d => d.SizeGb);
            string title = Info.DiskItems.Count == 1
                ? $"{Info.DiskItems[0].SizeGb:0.#} GB"
                : $"{Info.DiskItems.Count} 块 · {totalGb / 1024:0.#} TB";
            var disks = Info.DiskItems
                .Take(3)
                .Select(d => string.Join(" · ", new[]
                {
                    d.Model,
                    d.SizeGb > 0 ? $"{d.SizeGb:0.#} GB" : "",
                    d.Ssd ? "SSD" : "HDD",
                }.Where(s => !string.IsNullOrWhiteSpace(s))))
                .ToList();
            list.Add(new Entry("disk", Theme.AccentBlue, "存储", title, disks,
                Snap.DiskFreeGb is double free ? $"{Snap.DiskName} 剩余 {free:0.#} GB" : ""));
        }

        // 显示器
        if (Info.Displays.Count > 0)
        {
            var detail = new List<string>();
            string mode = Join(Info.DisplayMode, Info.DisplaySize);
            if (mode.Length > 0) detail.Add(mode);
            list.Add(new Entry("display", Theme.AccentTeal, "显示器", Info.Displays[0], detail, ""));
        }

        // 声卡 / 网卡 deliberately left out: they are onboard devices this tool
        // never reports on, and they pushed the list past one screen for no
        // information anyone opens this sheet to read.

        return list;
    }

    private static string Join(params string?[] parts)
        => string.Join(" · ", parts.Where(p => !string.IsNullOrWhiteSpace(p)));

    private string OsName() => string.IsNullOrEmpty(Snap.OsName) ? "Windows" : Snap.OsName;
}

// ---------------------------------------------------------------- processes

internal sealed class ProcessSheet : SheetView
{
    private const int VisibleRows = 18;

    public Snapshot Snap { get; set; } = new();
    public string SortBy { get; set; } = "mem";
    public int Selected { get; set; } = -1;

    public override int BodyWidth => 470;

    public List<ProcessRow> Rows() => (SortBy == "cpu"
            ? Snap.Processes.OrderByDescending(p => p.Cpu)
            : Snap.Processes.OrderByDescending(p => p.MemMb))
        .Take(VisibleRows).ToList();

    public ProcessRow? SelectedRow
    {
        get
        {
            var rows = Rows();
            return Selected >= 0 && Selected < rows.Count ? rows[Selected] : null;
        }
    }

    protected override int PaintContent(Graphics g, RectangleF body)
    {
        float pad = S(18);
        float x = body.X + pad;
        float w = body.Width - pad * 2;
        float y = PaintTitle(g, body, "进程管理", "单击一行选择，再按“结束”确认");

        var head = Theme.Font(S(10.5f), FontStyle.Bold);
        float memColX = x + w - S(150);
        float cpuColX = x + w - S(66);

        PaintSortHeader(g, "名称", x, y, "name", w - S(200));
        // Numeric columns are right-aligned, so their headers must be too -
        // a left-aligned "内存" sat ~80 px away from the values it labelled.
        PaintSortHeader(g, "内存", memColX, y, "mem", S(84), right: true);
        PaintSortHeader(g, "% CPU", cpuColX, y, "cpu", S(56), right: true);
        y += S(15);
        y += S(13);

        var rows = Rows();
        var bodyFont = Theme.Font(S(11));

        // Fixed capacity: the window is sized once when it opens, so the height
        // must never depend on how many processes were sampled at that moment.
        for (int i = 0; i < VisibleRows; i++)
        {
            if (i >= rows.Count)
            {
                y += S(24);
                continue;
            }

            var p = rows[i];
            var rect = new RectangleF(x - S(6), y - S(2), w + S(12), S(24));
            Hits["row:" + i] = rect;

            if (Selected == i)
            {
                using var sel = new SolidBrush(Color.FromArgb(46, Theme.AccentRed));
                using var sp = Glass.RoundRect(rect, S(5));
                g.FillPath(sel, sp);
            }
            else if (Hover == "row:" + i)
            {
                using var hv = new SolidBrush(Theme.SubtleHover);
                using var hp = Glass.RoundRect(rect, S(5));
                g.FillPath(hv, hp);
            }

            Glass.Text(g, Theme.Fit(g, p.Name, bodyFont, w - S(170)), bodyFont, Theme.TextPrimary, x, y);

            string mem = p.MemMb >= 1024 ? $"{p.MemMb / 1024:0.0} GB" : $"{p.MemMb:0} MB";
            float mw = Glass.Width(g, mem, bodyFont);
            Glass.Text(g, mem, bodyFont, Theme.TextSecondary, memColX + (S(84) - mw), y);

            string cpu = $"{p.Cpu:0.0}";
            float cw = Glass.Width(g, cpu, bodyFont);
            Glass.Text(g, cpu, bodyFont, Theme.TextSecondary, cpuColX + (S(56) - cw), y);

            y += S(24);
        }

        // Action bar is always there, so selecting a row never resizes the sheet.
        y += S(8);

        var barFont = Theme.Font(S(10.5f));
        var target = SelectedRow;
        if (target is not null)
        {
            string msg = $"结束 “{Theme.Fit(g, target.Name, barFont, w - S(190))}”（PID {target.Pid}）？";
            Glass.Text(g, msg, barFont, Theme.TextPrimary, x, y + S(6));

            float bw = S(58), bh = S(26);
            var okRect = new RectangleF(x + w - bw * 2 - S(8), y, bw, bh);
            var cancelRect = new RectangleF(x + w - bw, y, bw, bh);
            Hits["kill:ok"] = okRect;
            Hits["kill:cancel"] = cancelRect;
            Pill(g, okRect, "结束", Theme.AccentRed, Hover == "kill:ok");
            Pill(g, cancelRect, "取消", Theme.TextMuted, Hover == "kill:cancel", quiet: true);
            y += bh;
        }
        else
        {
            Glass.Text(g, "未选择进程", barFont, Theme.TextMuted, x, y + S(6));
            y += S(26);
        }

        return (int)(y + pad - body.Y);
    }

    private void PaintSortHeader(Graphics g, string text, float x, float y, string key, float width,
                                 bool right = false)
    {
        bool active = SortBy == key;
        var rect = new RectangleF(x, y - S(3), width, S(16));
        Hits["sort:" + key] = rect;

        var f = Theme.Font(S(10.5f), FontStyle.Bold);
        float tw = Glass.Width(g, text, f);
        float tx = right ? x + width - tw : x;
        Glass.Text(g, text, f, active ? Theme.AccentCyan : Theme.TextMuted, tx, y);
        if (active)
        {
            using var pen = new Pen(Theme.AccentCyan, 1);
            g.DrawLine(pen, tx, y + S(13), tx + tw, y + S(13));
        }
    }
}
// ---------------------------------------------------------------- settings

internal sealed class SettingsSheet : SheetView
{
    public AppSettings Settings { get; set; } = new();
    public override int BodyWidth => 392;

    public Action? Changed { get; set; }

    // Update state is copied in before every repaint: the sheet stays a dumb
    // view, so --render can preview any state without touching the network.
    public UpdateState UpdateState { get; set; }
    public string UpdateLatest { get; set; } = "";
    public string UpdateMessage { get; set; } = "";
    public int UpdateProgress { get; set; }
    public string CurrentVersion { get; set; } = "";

    protected override int PaintContent(Graphics g, RectangleF body)
    {
        float pad = S(18);
        float x = body.X + pad;
        float w = body.Width - pad * 2;
        float y = PaintTitle(g, body, "设置", "外观 · 采样 · 更新");

        // Theme switch. App.cs repaints every open window on the click, so the
        // choice is visible immediately rather than only after the next launch.
        y = Label(g, x, y, w, "外观主题", "");
        y += S(14);
        var themeChips = new[] { ("light", "亮色"), ("dark", "暗色") };
        float tx = x;
        foreach (var (key, text) in themeChips)
        {
            var tf = Theme.Font(S(10.5f), FontStyle.Bold);
            float tw2 = Glass.Width(g, text, tf);
            float cw = tw2 + S(30);
            var r = new RectangleF(tx, y, cw, S(27));
            Hits["theme:" + key] = r;
            bool active = string.Equals(Settings.ThemeMode, key, StringComparison.OrdinalIgnoreCase);

            using (var pp = Glass.RoundRect(r, r.Height / 2))
            using (var bb = new SolidBrush(active
                       ? Theme.WithAlpha(Theme.AccentCyan, 175)
                       : Theme.HoverFill))
                g.FillPath(bb, pp);
            using (var pp = Glass.RoundRect(r, r.Height / 2))
            using (var pen = new Pen(active ? Theme.AccentCyan : Theme.Hairline, 1))
                g.DrawPath(pen, pp);

            Glass.Text(g, text, tf, active ? Theme.TextPrimary : Theme.TextSecondary,
                r.X + (r.Width - tw2) / 2, r.Y + S(6));
            tx += cw + S(8);
        }
        y += S(38);

        // opacity
        y = Label(g, x, y, w, "玻璃不透明度", $"{Settings.OpacityPercent}%");
        var track = new RectangleF(x, y + S(7), w, S(6));
        Hits["opacity"] = new RectangleF(track.X, track.Y - S(8), track.Width, S(22));
        Glass.Bar(g, track, Settings.OpacityPercent / 100.0, Theme.AccentCyan);

        float knobX = track.X + track.Width * (Settings.OpacityPercent / 100f);
        using (var knob = new SolidBrush(Color.White))
            g.FillEllipse(knob, knobX - S(5), track.Y - S(2), S(10), S(10));
        using (var ring = new Pen(Color.FromArgb(120, 0, 0, 0), 1))
            g.DrawEllipse(ring, knobX - S(5), track.Y - S(2), S(10), S(10));
        y += S(30);

        // interval
        y = Label(g, x, y, w, "采样间隔", $"{Settings.Interval:0.0} 秒", S(92));
        var dec = new RectangleF(x + w - S(80), y - S(8), S(24), S(24));
        var inc = new RectangleF(x + w - S(26), y - S(8), S(24), S(24));
        Hits["interval_dec"] = dec;
        Hits["interval_inc"] = inc;
        PaintStepper(g, dec, "−", Hover == "interval_dec");
        PaintStepper(g, inc, "+", Hover == "interval_inc");
        y += S(30);

        // autostart
        y = Label(g, x, y, w, "开机自动启动", Settings.Autostart ? "已开启" : "已关闭", S(56));
        var toggle = new RectangleF(x + w - S(44), y - S(9), S(44), S(24));
        Hits["autostart"] = toggle;
        PaintToggle(g, toggle, Settings.Autostart);
        y += S(32);

        // tray face
        y = Label(g, x, y, w, "托盘显示", "");
        var chips = new[] { ("cpu_load", "CPU 负载"), ("cpu_temp", "CPU 温度"), ("gpu_load", "GPU 负载") };
        float cx = x;
        y += S(12);
        foreach (var (key, text) in chips)
        {
            var f = Theme.Font(S(10.5f), FontStyle.Bold);
            float cw = Glass.Width(g, text, f) + S(18);
            var r = new RectangleF(cx, y, cw, S(24));
            Hits["tray:" + key] = r;
            bool active = Settings.TrayField == key;

            using (var p = Glass.RoundRect(r, r.Height / 2))
            using (var b = new SolidBrush(active
                       ? Theme.WithAlpha(Theme.AccentCyan, 150)
                       : Theme.SubtleFill))
                g.FillPath(b, p);
            using (var p = Glass.RoundRect(r, r.Height / 2))
            using (var pen = new Pen(active ? Theme.AccentCyan : Theme.SubtleEdge, 1))
                g.DrawPath(pen, p);

            Glass.Text(g, text, f, active ? Theme.TextPrimary : Theme.TextSecondary, r.X + S(9), r.Y + S(5));
            cx += cw + S(7);
        }
        y += S(34);

        // software update: the app owns its own upgrades, so nobody has to read
        // "quit the tray, replace the exe" in a README again.
        y += S(14);

        float ubw = S(58), ubh = S(24);
        var update = new RectangleF(x + w - ubw, y - S(1), ubw, ubh);
        Hits["update"] = update;

        Glass.Text(g, "软件更新", Theme.Font(S(11.5f)), Theme.TextSecondary, x, y + S(3));

        bool accent = UpdateState == UpdateState.Available;
        Pill(g, update, UpdateAction(), accent ? Theme.AccentBlue : Theme.AccentCyan,
            Hover == "update", quiet: !accent);

        y += S(26);
        var (status, statusColor) = UpdateStatus();
        Glass.Text(g, Theme.Fit(g, status, Theme.Font(S(10.5f)), w), Theme.Font(S(10.5f)), statusColor, x, y);
        y += S(18);

        // footer buttons
        y += S(6);
        y += S(16);

        float bw = (w - S(10)) / 2;
        var save = new RectangleF(x, y, bw, S(30));
        var close = new RectangleF(x + bw + S(10), y, bw, S(30));
        Hits["save"] = save;
        Hits["cancel"] = close;

        using (var p = Glass.RoundRect(save, S(8)))
        using (var b = new SolidBrush(Theme.WithAlpha(Glass.Blend(Theme.AccentCyan, Color.Black, 0.28f), Hover == "save" ? 250 : 225)))
            g.FillPath(b, p);
        var bf = Theme.Font(S(11.5f), FontStyle.Bold);
        // The save button is dark cyan in both themes, so its ink must not
        // follow the palette: dark TextPrimary disappeared on it in light mode.
        Glass.Text(g, "保存", bf, Color.White,
            save.X + (save.Width - Glass.Width(g, "保存", bf)) / 2, save.Y + S(6));

        using (var p = Glass.RoundRect(close, S(8)))
        using (var b = new SolidBrush(Hover == "cancel" ? Theme.SubtleHover : Theme.SubtleFill))
            g.FillPath(b, p);
        using (var p = Glass.RoundRect(close, S(8)))
        using (var pen = new Pen(Theme.SubtleEdge, 1))
            g.DrawPath(pen, p);
        Glass.Text(g, "取消", bf, Theme.TextSecondary,
            close.X + (close.Width - Glass.Width(g, "取消", bf)) / 2, close.Y + S(6));

        y += S(30 + 18);
        return (int)(y - body.Y);
    }

    // ------------------------------------------------------------- update row

    private string UpdateAction() => UpdateState switch
    {
        UpdateState.Available => "更新",
        UpdateState.Checking or UpdateState.Downloading or UpdateState.Applying => "…",
        UpdateState.Failed => "重试",
        _ => "检查",
    };

    private (string Text, Color Color) UpdateStatus() => UpdateState switch
    {
        UpdateState.Checking => ("正在检查新版本…", Theme.TextMuted),
        UpdateState.UpToDate => ($"{CurrentVersion} 已是最新版本", Theme.TextMuted),
        UpdateState.Available => ($"发现 {UpdateLatest}，点「更新」自动下载并重启", Theme.AccentGreen),
        UpdateState.Downloading => ($"正在下载 {UpdateProgress}%…", Theme.AccentCyan),
        UpdateState.Applying => (UpdateMessage.Length > 0 ? UpdateMessage : "正在替换文件…", Theme.AccentCyan),
        UpdateState.Failed => (UpdateMessage.Length > 0 ? UpdateMessage : "检查失败", Theme.AccentOrange),
        _ => (CurrentVersion.Length > 0 ? $"当前版本 {CurrentVersion}" : "尚未检查", Theme.TextMuted),
    };

    private float Label(Graphics g, float x, float y, float w, string label, string value, float rightGap = 0)
    {
        Glass.Text(g, label, Theme.Font(S(11.5f)), Theme.TextSecondary, x, y);
        var f = Theme.Font(S(11));
        float vw = Glass.Width(g, value, f);
        Glass.Text(g, value, f, Theme.TextSecondary, x + w - vw - rightGap, y);
        return y + S(22);
    }

    private void PaintStepper(Graphics g, RectangleF r, string glyph, bool hover)
    {
        using (var p = Glass.RoundRect(r, S(7)))
        using (var b = new SolidBrush(hover ? Theme.SubtleHover : Theme.SubtleFill))
            g.FillPath(b, p);
        var f = Theme.Font(S(13), FontStyle.Bold);
        float tw = Glass.Width(g, glyph, f);
        Glass.Text(g, glyph, f, Theme.TextPrimary, r.X + (r.Width - tw) / 2, r.Y + S(2));
    }

    private void PaintToggle(Graphics g, RectangleF r, bool on)
    {
        using (var p = Glass.RoundRect(r, r.Height / 2))
        using (var b = new SolidBrush(on ? Theme.WithAlpha(Theme.AccentGreen, 200) : Theme.SubtleHover))
            g.FillPath(b, p);

        float knob = r.Height - S(4);
        float kx = on ? r.Right - knob - S(2) : r.X + S(2);
        using var kb = new SolidBrush(Color.White);
        g.FillEllipse(kb, kx, r.Y + S(2), knob, knob);
        // A white knob on a white translucent track needs an outline in light
        // mode, otherwise the "off" state has no visible switch at all.
        using var edge = new Pen(Theme.CardRimDark, 1);
        g.DrawEllipse(edge, kx, r.Y + S(2), knob, knob);
    }
}
