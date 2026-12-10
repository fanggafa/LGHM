// The three sheets that hang off the panel: hardware inventory, process manager
// and settings. Same glass material, same typography, no child controls.
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Diagnostics;

namespace LiquidGlassMon;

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
            Glass.Text(g, Theme.Fit(g, subtitle, Theme.Font(S(10)), body.Width - pad * 2 - S(40)),
                Theme.Font(S(10)), Theme.TextMuted, x, y + S(25));

        float bs = S(26);
        float bx = body.Right - pad - bs;
        var rect = new RectangleF(bx, y - S(2), bs, bs);
        Hits["close"] = rect;

        if (Hover == "close")
        {
            using var fill = new SolidBrush(Color.FromArgb(52, 255, 255, 255));
            g.FillEllipse(fill, rect);
        }
        var color = Hover == "close" ? Theme.TextPrimary : Theme.TextSecondary;
        float cx = rect.X + bs / 2, cy = rect.Y + bs / 2;
        using var pen = new Pen(color, Math.Max(1, S(1.4f))) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawLine(pen, cx - S(4.5f), cy - S(4.5f), cx + S(4.5f), cy + S(4.5f));
        g.DrawLine(pen, cx + S(4.5f), cy - S(4.5f), cx - S(4.5f), cy + S(4.5f));

        return y + S(42);
    }

    /// <summary>Small pill button. <paramref name="quiet"/> renders it as an outline instead of a fill.</summary>
    protected void Pill(Graphics g, RectangleF r, string text, Color accent, bool hover, bool quiet = false)
    {
        using (var p = Glass.RoundRect(r, r.Height / 2))
        using (var b = new SolidBrush(quiet
                   ? Color.FromArgb(hover ? 34 : 16, 255, 255, 255)
                   : Theme.WithAlpha(accent, hover ? 215 : 150)))
            g.FillPath(b, p);

        if (quiet)
        {
            using var p = Glass.RoundRect(r, r.Height / 2);
            using var pen = new Pen(Color.FromArgb(hover ? 70 : 44, 255, 255, 255), 1);
            g.DrawPath(pen, p);
        }

        var f = Theme.Font(S(10.5f));
        float tw = Glass.Width(g, text, f);
        Glass.Text(g, text, f, quiet ? Theme.TextSecondary : Theme.TextPrimary,
            r.X + (r.Width - tw) / 2, r.Y + S(4));
    }

    protected void Chip(Graphics g, ref float x, float y, string text, float maxRight)
    {
        var f = Theme.Font(S(10));
        float tw = Glass.Width(g, text, f);
        float w = tw + S(16), h = S(21);
        if (x + w > maxRight) return;

        var rect = new RectangleF(x, y, w, h);
        using (var p = Glass.RoundRect(rect, h / 2))
        using (var b = new SolidBrush(Color.FromArgb(30, 255, 255, 255)))
            g.FillPath(b, p);
        using (var p = Glass.RoundRect(rect, h / 2))
        using (var pen = new Pen(Color.FromArgb(60, 255, 255, 255), 1))
            g.DrawPath(pen, p);

        Glass.Text(g, text, f, Theme.TextSecondary, x + S(8), y + S(4));
        x += w + S(7);
    }
}

// ---------------------------------------------------------------- details

internal sealed class DetailsSheet : SheetView
{
    public Snapshot Snap { get; set; } = new();
    public override int BodyWidth => 520;

    protected override int PaintContent(Graphics g, RectangleF body)
    {
        float pad = S(20);
        float x = body.X + pad;
        float w = body.Width - pad * 2;
        float y = PaintTitle(g, body, "硬件信息", MachineLine());

        // summary chips straight under the title - the inventory sheet is about
        // what the machine is, not how it scores.
        var chips = new List<string>();
        if (!string.IsNullOrEmpty(Info.OsSummary)) chips.Add(Info.OsSummary.Split('·')[0].Trim());
        if (!string.IsNullOrEmpty(Info.Memory)) chips.Add(Info.Memory.Split('（')[0].Trim());
        if (Info.Gpus.Count > 0) chips.Add(Short(Info.Gpus[0]));
        if (Snap.GpuMemTotalMb is double vramMb && vramMb > 0) chips.Add($"显存 {vramMb / 1024:0.#} GB");

        float chipX = x;
        foreach (var chip in chips) Chip(g, ref chipX, y, chip, x + w);
        y += S(36);

        foreach (var (label, values) in Rows())
        {
            if (values.Count == 0) continue;
            Glass.Hairline(g, x, y, x + w);
            y += S(9);

            for (int i = 0; i < values.Count; i++)
            {
                if (i == 0) Glass.Text(g, label, Theme.Font(S(10.5f)), Theme.TextFaint, x, y + S(2));
                string v = Theme.Fit(g, values[i], Theme.Font(S(11)), w - S(78));
                Glass.Text(g, v, Theme.Font(S(11)),
                    i == 0 ? Theme.TextPrimary : Theme.TextSecondary, x + S(78), y + S(1));
                y += S(23);
            }
            y += S(4);
        }

        return (int)(y + pad - body.Y);
    }

    /// <summary>
    /// "华硕 System Product Name 台式电脑" is what WMI reports for a hand-built
    /// machine - the board is the only part of that string worth showing.
    /// </summary>
    private string MachineLine()
    {
        string model = Info.Model;
        bool placeholder = string.IsNullOrEmpty(model)
                           || model.Contains("System Product Name", StringComparison.OrdinalIgnoreCase)
                           || model.Contains("To Be Filled", StringComparison.OrdinalIgnoreCase);
        if (!placeholder) return model;

        string board = Info.Board;
        if (string.IsNullOrEmpty(board)) return Snap.BoardName;
        int sp = board.IndexOf(' ');
        if (sp > 0 && sp <= 6) board = board[(sp + 1)..];
        return board;
    }

    private string Short(string name)
    {
        foreach (var prefix in new[] { "AMD Radeon ", "NVIDIA GeForce ", "Intel Arc ", "Intel " })
            if (name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return name[prefix.Length..];
        return name;
    }

    private List<(string Label, List<string> Values)> Rows()
    {
        var gpus = new List<string>(Info.Gpus);
        string vram = Snap.GpuMemTotalMb is double mb && mb > 0
            ? $"{mb / 1024:0.#} GB"
            : Info.GpuVram;
        if (!string.IsNullOrEmpty(vram)) gpus.Add("显存 " + vram);
        if (!string.IsNullOrEmpty(Info.GpuDriver)) gpus.Add("驱动 " + Info.GpuDriver);

        // The core/thread line belongs to the CPU row: a separate 规格 row made
        // the reader connect two entries to the same part.
        var cpu = new List<string>();
        if (!string.IsNullOrEmpty(Info.Cpu)) cpu.Add(Info.Cpu);
        if (Info.CpuCores > 0)
            cpu.Add($"{Info.CpuCores} 核 {Info.CpuThreads} 线程" +
                    (string.IsNullOrEmpty(Info.CpuClock) ? "" : $" · 基准 {Info.CpuClock}"));

        return new()
        {
            ("处理器", cpu),
            ("主板", Single(Info.Board)),
            ("内存", Single(Info.Memory)),
            ("显卡", gpus),
            ("显示器", Info.Displays),
            ("硬盘", Info.Disks),
            ("声卡", Info.Sound),
            ("网卡", Info.Net),
        };
    }

    private static List<string> Single(string v) => string.IsNullOrEmpty(v) ? new() : new() { v };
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

        var head = Theme.Font(S(9.5f));
        float memColX = x + w - S(150);
        float cpuColX = x + w - S(66);

        PaintSortHeader(g, "名称", x, y, "name", w - S(200));
        PaintSortHeader(g, "内存", memColX, y, "mem", S(84));
        PaintSortHeader(g, "% CPU", cpuColX, y, "cpu", S(56));
        y += S(15);
        Glass.Hairline(g, x, y, x + w);
        y += S(5);

        var rows = Rows();
        var bodyFont = Theme.Font(S(11));

        // Fixed capacity: the window is sized once when it opens, so the height
        // must never depend on how many processes were sampled at that moment.
        for (int i = 0; i < VisibleRows; i++)
        {
            if (i >= rows.Count)
            {
                y += S(21);
                continue;
            }

            var p = rows[i];
            var rect = new RectangleF(x - S(6), y - S(2), w + S(12), S(21));
            Hits["row:" + i] = rect;

            if (Selected == i)
            {
                using var sel = new SolidBrush(Color.FromArgb(46, Theme.AccentRed));
                using var sp = Glass.RoundRect(rect, S(5));
                g.FillPath(sel, sp);
            }
            else if (Hover == "row:" + i)
            {
                using var hv = new SolidBrush(Color.FromArgb(24, 255, 255, 255));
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

            y += S(21);
        }

        // Action bar is always there, so selecting a row never resizes the sheet.
        y += S(8);
        Glass.Hairline(g, x, y - S(4), x + w);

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

    private void PaintSortHeader(Graphics g, string text, float x, float y, string key, float width)
    {
        bool active = SortBy == key;
        var rect = new RectangleF(x, y - S(3), width, S(16));
        Hits["sort:" + key] = rect;

        var f = Theme.Font(S(9.5f));
        Glass.Text(g, text, f, active ? Theme.AccentCyan : Theme.TextMuted, x, y);
        if (active)
        {
            float tw = Glass.Width(g, text, f);
            using var pen = new Pen(Theme.AccentCyan, 1);
            g.DrawLine(pen, x, y + S(13), x + tw, y + S(13));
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
        float y = PaintTitle(g, body, "设置", "外观与采样");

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
            var f = Theme.Font(S(10));
            float cw = Glass.Width(g, text, f) + S(18);
            var r = new RectangleF(cx, y, cw, S(24));
            Hits["tray:" + key] = r;
            bool active = Settings.TrayField == key;

            using (var p = Glass.RoundRect(r, r.Height / 2))
            using (var b = new SolidBrush(active
                       ? Theme.WithAlpha(Theme.AccentCyan, 150)
                       : Color.FromArgb(26, 255, 255, 255)))
                g.FillPath(b, p);
            using (var p = Glass.RoundRect(r, r.Height / 2))
            using (var pen = new Pen(active ? Theme.AccentCyan : Color.FromArgb(56, 255, 255, 255), 1))
                g.DrawPath(pen, p);

            Glass.Text(g, text, f, active ? Theme.TextPrimary : Theme.TextMuted, r.X + S(9), r.Y + S(5));
            cx += cw + S(7);
        }
        y += S(34);

        // software update: the app owns its own upgrades, so nobody has to read
        // "quit the tray, replace the exe" in a README again.
        Glass.Hairline(g, x, y - S(2), x + w);
        y += S(11);

        float ubw = S(58), ubh = S(24);
        var update = new RectangleF(x + w - ubw, y - S(1), ubw, ubh);
        Hits["update"] = update;

        Glass.Text(g, "软件更新", Theme.Font(S(11.5f)), Theme.TextSecondary, x, y + S(3));

        bool accent = UpdateState == UpdateState.Available;
        Pill(g, update, UpdateAction(), accent ? Theme.AccentBlue : Theme.AccentCyan,
            Hover == "update", quiet: !accent);

        y += S(26);
        var (status, statusColor) = UpdateStatus();
        Glass.Text(g, Theme.Fit(g, status, Theme.Font(S(10)), w), Theme.Font(S(10)), statusColor, x, y);
        y += S(18);

        // footer buttons
        y += S(6);
        Glass.Hairline(g, x, y, x + w);
        y += S(12);

        float bw = (w - S(10)) / 2;
        var save = new RectangleF(x, y, bw, S(30));
        var close = new RectangleF(x + bw + S(10), y, bw, S(30));
        Hits["save"] = save;
        Hits["cancel"] = close;

        using (var p = Glass.RoundRect(save, S(8)))
        using (var b = new SolidBrush(Theme.WithAlpha(Glass.Blend(Theme.AccentCyan, Color.Black, 0.28f), Hover == "save" ? 250 : 225)))
            g.FillPath(b, p);
        var bf = Theme.Font(S(11.5f), FontStyle.Bold);
        Glass.Text(g, "保存", bf, Theme.TextPrimary,
            save.X + (save.Width - Glass.Width(g, "保存", bf)) / 2, save.Y + S(6));

        using (var p = Glass.RoundRect(close, S(8)))
        using (var b = new SolidBrush(Color.FromArgb(Hover == "cancel" ? 32 : 0, 255, 255, 255)))
            g.FillPath(b, p);
        using (var p = Glass.RoundRect(close, S(8)))
        using (var pen = new Pen(Color.FromArgb(58, 255, 255, 255), 1))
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
        Glass.Text(g, value, f, Theme.TextMuted, x + w - vw - rightGap, y);
        return y + S(22);
    }

    private void PaintStepper(Graphics g, RectangleF r, string glyph, bool hover)
    {
        using (var p = Glass.RoundRect(r, S(7)))
        using (var b = new SolidBrush(Color.FromArgb(hover ? 46 : 24, 255, 255, 255)))
            g.FillPath(b, p);
        var f = Theme.Font(S(13), FontStyle.Bold);
        float tw = Glass.Width(g, glyph, f);
        Glass.Text(g, glyph, f, Theme.TextPrimary, r.X + (r.Width - tw) / 2, r.Y + S(2));
    }

    private void PaintToggle(Graphics g, RectangleF r, bool on)
    {
        using (var p = Glass.RoundRect(r, r.Height / 2))
        using (var b = new SolidBrush(on ? Theme.WithAlpha(Theme.AccentGreen, 200) : Color.FromArgb(40, 255, 255, 255)))
            g.FillPath(b, p);

        float knob = r.Height - S(4);
        float kx = on ? r.Right - knob - S(2) : r.X + S(2);
        using var kb = new SolidBrush(Color.White);
        g.FillEllipse(kb, kx, r.Y + S(2), knob, knob);
    }
}
