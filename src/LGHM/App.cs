// Wiring: one tray icon, one panel window, three sheets, one sampling thread.
// All view mutation happens on the UI thread - the sampler only hands over a
// finished snapshot and posts a refresh message.
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Diagnostics;

namespace LGHM;

internal sealed class App
{
    public const uint WM_APP_REFRESH = 0x8000 + 2;
    private const uint WM_APP_UPDATE = 0x8000 + 3;
    private const uint WM_APP_RESTART = 0x8000 + 4;
    private const int WM_QUIT = 0x0012;

    private readonly GlassWindow _host = new() { Name = "host" };
    private readonly PanelView _view = new();
    private readonly Sampler _sampler = new();
    private readonly Updater _updater = new();
    private AppSettings _settings = new();

    private TrayIcon? _tray;
    private GlassWindow? _panel;
    private GlassWindow? _details;
    private GlassWindow? _processes;
    private DetailsSheet? _detailsSheet;
    private ProcessSheet? _processSheet;
    private SettingsSheet? _settingsSheet;
    private GlassWindow? _settingsWindow;

    private Snapshot? _pending;
    private bool _visible;
    private bool _topmost = true;
    private int _tick;
    private string _notifiedUpdate = "";
    private readonly Stopwatch _sinceCheck = Stopwatch.StartNew();
    private readonly Stopwatch _sinceStart = Stopwatch.StartNew();

    /// <summary>--sheet &lt;details|processes|settings&gt;: opens a sheet on launch for visual checks.</summary>
    public string? OpenSheetOnStart { get; set; }

    public void Run(long processStartTick)
    {
        Theme.InitFontFamily();
        _settings = AppSettings.Load();
        Theme.SetMode(_settings.ThemeMode);

        // Invisible message-only window: owns the tray callbacks and the repaint
        // ticks, and survives the panel being closed and recreated.
        _host.Create(-200, -200, 16, 16, topmost: false);
        _host.MessageSink += OnHostMessage;

        _view.OpacityPercent = _settings.OpacityPercent;
        ComputeScale();

        _tray = new TrayIcon(_host)
        {
            ClickAction = TogglePanel,
            MenuBuilder = BuildMenu,
            Painter = PaintTrayFace,
            Style = new IconStyle { Field = _settings.TrayField },
        };
        _tray.Show();

        _sampler.Interval = _settings.Interval;
        _sampler.Sampled += OnSampled;
        _sampler.Start();

        // An unreachable GitHub must never delay the panel: the check runs on the
        // thread pool and reports back through a posted message like the sampler.
        _updater.Changed += () =>
        {
            if (_host.IsAlive) Native.PostMessageW(_host.Handle, WM_APP_UPDATE, IntPtr.Zero, IntPtr.Zero);
        };
        _updater.RestartRequested += () =>
        {
            if (_host.IsAlive) Native.PostMessageW(_host.Handle, WM_APP_RESTART, IntPtr.Zero, IntPtr.Zero);
        };
        _updater.Check();

        // WMI inventory costs ~300ms on the first query: keep it off the paint
        // path and fill the panel in when it lands.
        Inventory.WarmUp(inv =>
        {
            _view.Info = inv;
            if (_host.IsAlive)
                Native.PostMessageW(_host.Handle, WM_APP_REFRESH, IntPtr.Zero, IntPtr.Zero);
        });

        ShowPanel();
        ReportStartup(processStartTick);

        switch (OpenSheetOnStart)
        {
            case "details": OpenDetails(); break;
            case "processes": OpenProcesses(); break;
            case "settings": OpenSettings(); break;
        }
    }

    /// <summary>Writes "ms from process start to first painted panel" when tracing.</summary>
    private void ReportStartup(long startTick)
    {
        try
        {
            if (Environment.GetEnvironmentVariable("LGM_TRACE") != "1") return;
            string path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "lgm-trace.txt");
            var work = WorkArea();
            var (bw, bh) = _view.Size();
            string rect = _panel is not null && _panel.IsAlive
                ? string.Join(",", new[] { _panel.Position().x, _panel.Position().y, bw, bh })
                : "no-panel";
            File.WriteAllText(path,
                $"ms={((long)Native.GetTickCount64() - startTick)}\n" +
                $"scale={_view.Scale:0.###}\n" +
                $"window={rect}\n" +
                $"work={work.left},{work.top},{work.right},{work.bottom}\n" +
                $"tray={(_tray?.Added == true ? "ok" : "failed")}\n");
        }
        catch { }
    }

    // ------------------------------------------------------------- geometry

    private static Native.RECT WorkArea()
    {
        Native.SystemParametersInfoW(Native.SPI_GETWORKAREA, 0, out var r, 0);
        if (r.Width <= 0) return new Native.RECT { right = 1920, bottom = 1080 };
        return r;
    }

    /// <summary>
    /// DPI scale, then clamped so a tall panel still fits the work area on a
    /// 125% / 150% display - the Python build happily rendered off-screen.
    /// </summary>
    private void ComputeScale()
    {
        float dpi = Native.DpiOf(IntPtr.Zero) / 96f;
        dpi = Math.Clamp(dpi, 0.85f, 3f);
        _view.Scale = dpi;

        var work = WorkArea();
        var (_, height) = _view.Size();
        float limit = work.Height * 0.92f;
        if (height > limit)
        {
            float shrunken = Math.Max(0.8f, dpi * limit / height);
            _view.Scale = shrunken;
        }
    }

    private (int X, int Y) PanelPosition()
    {
        var work = WorkArea();
        var (w, h) = _view.Size();
        int m = Theme.ShadowMargin;
        return (work.right - w + m - 8, work.bottom - h + m - 8);
    }

    // ---------------------------------------------------------------- panel

    private void TogglePanel()
    {
        if (_visible) HidePanel();
        else ShowPanel();
    }

    private void ShowPanel()
    {
        if (_panel is not null && _panel.IsAlive)
        {
            _panel.Refresh();
            _panel.Show();
            _visible = true;
            return;
        }

        var (x, y) = PanelPosition();
        var (w, h) = _view.Size();

        _panel = new GlassWindow { Name = "panel", Painter = () => _view.Render() };
        _panel.OnHover += (px, py) => SetHover(_view, _panel, px, py);
        _panel.OnLeave += () => { if (_view.Hover != "") { _view.Hover = ""; _panel.Refresh(); } };
        _panel.OnClick += OnPanelClick;
        _panel.OnDragEnd += () => { };
        _panel.Create(x, y, w, h);

        if (_pending is not null) _view.Update(_pending);
        _panel.Present(_view.Render());
        _panel.Show();
        _visible = true;
    }

    private void HidePanel()
    {
        _panel?.Hide();
        _visible = false;
    }

    private void OnPanelClick(int px, int py)
    {
        string key = _view.HitTest(px, py);
        switch (key)
        {
            case "close":
            case "min":
                HidePanel();
                break;
            case "pin":
                _topmost = !_topmost;
                ApplyTopmost();
                break;
            case "gear":
                OpenSettings();
                break;
            case "proc":
                OpenProcesses();
                break;
            case "info":
                OpenDetails();
                break;
            default:
                if (key.StartsWith("proc:")) OpenProcesses();
                break;
        }
    }

    private void ApplyTopmost()
    {
        if (_panel is null || !_panel.IsAlive) return;
        Native.SetWindowPos(_panel.Handle, _topmost ? (IntPtr)(-1) : IntPtr.Zero, 0, 0, 0, 0,
            Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
    }

    private static void SetHover(SheetView view, GlassWindow? window, int px, int py)
    {
        string key = view.HitTest(px, py);
        if (key == view.Hover) return;
        view.Hover = key;
        window?.Refresh();
    }

    private static void SetHover(PanelView view, GlassWindow? window, int px, int py)
    {
        string key = view.HitTest(px, py);
        if (key == view.Hover) return;
        view.Hover = key;
        window?.Refresh();
    }

    /// <summary>Repaint every live window. A theme change is global, so leaving
    /// an already-open sheet on the old palette would look like a bug.</summary>
    private void RepaintAll()
    {
        _panel?.Refresh();
        _details?.Refresh();
        _processes?.Refresh();
        _settingsWindow?.Refresh();
        _tray?.RefreshIcon();
    }

    // --------------------------------------------------------------- sheets

    private void OpenDetails()
    {
        if (_details is not null && _details.IsAlive)
        {
            _details.Destroy();
            _details = null;
            return;
        }

        var sheet = new DetailsSheet { Scale = _view.Scale, Info = Inventory.Shared, Snap = _pending ?? new Snapshot() };
        _detailsSheet = sheet;
        var (w, h) = sheet.Size();
        var work = WorkArea();

        _details = new GlassWindow { Name = "details", Painter = () => sheet.Render() };
        _details.OnHover += (px, py) => SetHover(sheet, _details, px, py);
        _details.OnLeave += () => { if (sheet.Hover != "") { sheet.Hover = ""; _details?.Refresh(); } };
        _details.OnClick += (px, py) =>
        {
            if (sheet.HitTest(px, py) == "close")
            {
                _details?.Destroy();
                _details = null;
                _detailsSheet = null;
            }
        };
        _details.Create(work.left + (work.Width - w) / 2, work.top + (work.Height - h) / 2, w, h);
        _details.Present(sheet.Render());
        _details.Show();
    }

    private void OpenProcesses()
    {
        if (_processes is not null && _processes.IsAlive)
        {
            _processes.Destroy();
            _processes = null;
            return;
        }

        var sheet = new ProcessSheet { Scale = _view.Scale, Snap = _pending ?? new Snapshot() };
        _processSheet = sheet;
        var (w, h) = sheet.Size();
        var work = WorkArea();

        _processes = new GlassWindow { Name = "processes", Painter = () => sheet.Render() };
        _processes.OnHover += (px, py) => SetHover(sheet, _processes, px, py);
        _processes.OnLeave += () => { if (sheet.Hover != "") { sheet.Hover = ""; _processes?.Refresh(); } };
        _processes.OnClick += (px, py) => OnProcessClick(sheet, px, py);
        _processes.Create(work.left + (work.Width - w) / 2, work.top + (work.Height - h) / 2, w, h);
        _processes.Present(sheet.Render());
        _processes.Show();
    }

    private void OnProcessClick(ProcessSheet sheet, int px, int py)
    {
        string key = sheet.HitTest(px, py);

        if (key == "close")
        {
            _processes?.Destroy();
            _processes = null;
            _processSheet = null;
            return;
        }

        if (key.StartsWith("sort:"))
        {
            sheet.SortBy = key[5..];
            sheet.Selected = -1;
            _processes?.Refresh();
            return;
        }

        if (key == "kill:ok")
        {
            var target = sheet.SelectedRow;
            if (target is not null) KillProcess(target);
            sheet.Selected = -1;
            _processes?.Refresh();
            return;
        }

        if (key == "kill:cancel")
        {
            sheet.Selected = -1;
            _processes?.Refresh();
            return;
        }

        if (key.StartsWith("row:"))
        {
            sheet.Selected = int.Parse(key[4..]);
            _processes?.Refresh();
        }
    }

    private static void KillProcess(ProcessRow row)
    {
        try
        {
            using var p = Process.GetProcessById(row.Pid);
            p.Kill();
        }
        catch { }
    }

    private void OpenSettings()
    {
        if (_settingsWindow is not null && _settingsWindow.IsAlive)
        {
            _settingsWindow.Destroy();
            _settingsWindow = null;
            _settingsSheet = null;
            return;
        }

        // Opening settings is a natural moment to ask again, but only if the
        // startup check has not produced an answer yet.
        if (_updater.State == UpdateState.Idle) _updater.Check();

        var draft = new AppSettings
        {
            OpacityPercent = _settings.OpacityPercent,
            ThemeMode = _settings.ThemeMode,
            Interval = _settings.Interval,
            Autostart = _settings.Autostart,
            TrayField = _settings.TrayField,
        };

        var sheet = new SettingsSheet { Scale = _view.Scale, Settings = draft };
        SyncUpdate(sheet);
        _settingsSheet = sheet;
        var (w, h) = sheet.Size();
        var work = WorkArea();

        _settingsWindow = new GlassWindow { Name = "settings", Painter = () => sheet.Render() };
        _settingsWindow.OnHover += (px, py) => SetHover(sheet, _settingsWindow, px, py);
        _settingsWindow.OnLeave += () => { if (sheet.Hover != "") { sheet.Hover = ""; _settingsWindow?.Refresh(); } };
        _settingsWindow.OnClick += (px, py) =>
        {
            string key = sheet.HitTest(px, py);
            if (string.IsNullOrEmpty(key)) return;

            if (key == "close" || key == "cancel")
            {
                // Theme changes are live previews. Discarding the dialog must
                // put the palette back, not leave the app half-switched.
                if (!string.Equals(_settings.ThemeMode, Theme.Mode, StringComparison.OrdinalIgnoreCase))
                {
                    Theme.SetMode(_settings.ThemeMode);
                    RepaintAll();
                }
                _settingsWindow?.Destroy();
                _settingsWindow = null;
                _settingsSheet = null;
                return;
            }

            if (key == "update")
            {
                // 「更新」is only painted when a release is actually known, so a
                // click on 「检查」can never start a download by accident.
                if (_updater.State == UpdateState.Available) _updater.Install();
                else if (!_updater.Busy) _updater.Check();
                SyncUpdate(sheet);
                _settingsWindow?.Refresh();
                return;
            }

            if (key == "save")
            {
                _settings.OpacityPercent = draft.OpacityPercent;
                _settings.ThemeMode = draft.ThemeMode;
                _settings.Interval = draft.Interval;
                _settings.Autostart = draft.Autostart;
                _settings.TrayField = draft.TrayField;
                _settings.Save();

                Theme.SetMode(draft.ThemeMode);
                _view.OpacityPercent = draft.OpacityPercent;
                _sampler.Interval = draft.Interval;
                if (_tray is not null) _tray.Style.Field = draft.TrayField;
                AppSettings.ApplyAutostart(draft.Autostart, Environment.ProcessPath ?? "");

                _settingsWindow?.Destroy();
                _settingsWindow = null;
                _settingsSheet = null;
                RepaintAll();
                return;
            }

            if (key.StartsWith("theme:"))
            {
                draft.ThemeMode = key[6..];
                Theme.SetMode(draft.ThemeMode);
                RepaintAll();
                return;
            }

            if (key == "opacity")
            {
                // the click lands somewhere inside the track; convert to a percentage
                var track = sheet.Hits["opacity"];
                float rel = Math.Clamp((px - Theme.ShadowMargin - track.X) / track.Width, 0f, 1f);
                draft.OpacityPercent = (int)Math.Round(40 + rel * 60);
            }
            else if (key == "interval_inc") draft.Interval = Math.Min(5, Math.Round(draft.Interval + 0.5, 1));
            else if (key == "interval_dec") draft.Interval = Math.Max(0.5, Math.Round(draft.Interval - 0.5, 1));
            else if (key == "autostart") draft.Autostart = !draft.Autostart;
            else if (key.StartsWith("tray:")) draft.TrayField = key[5..];

            _settingsWindow?.Refresh();
        };

        _settingsWindow.Create(work.left + (work.Width - w) / 2, work.top + (work.Height - h) / 2, w, h);
        _settingsWindow.Present(sheet.Render());
        _settingsWindow.Show();
    }

    // --------------------------------------------------------------- sampling

    private void OnSampled(Snapshot snap)
    {
        _pending = snap;
        if (_host.IsAlive) Native.PostMessageW(_host.Handle, WM_APP_REFRESH, IntPtr.Zero, IntPtr.Zero);
    }

    private void OnHostMessage(uint msg, IntPtr wParam, IntPtr lParam)
    {
        if (msg == WM_APP_UPDATE) { OnUpdateChanged(); return; }
        // The swap is done and the new process is already waiting on our pid:
        // leaving the loop here is what makes the hand-off finish.
        if (msg == WM_APP_RESTART) { Quit(); return; }
        if (msg != WM_APP_REFRESH) return;

        var snap = _pending;
        if (snap is null) return;

        _view.Update(snap);

        if (_tray is not null)
        {
            var style = _tray.Style;
            style.Load = _settings.TrayField == "gpu_load" ? snap.GpuLoad : snap.CpuLoad;
            style.Temp = snap.CpuTemp;
            if (_tick % 5 == 0) _tray.RefreshIcon();
            _tray.UpdateTip($"LGHM\nCPU {Theme.Pct(snap.CpuLoad)} · {Theme.Temp(snap.CpuTemp)}\n" +
                            $"GPU {Theme.Pct(snap.GpuLoad)} · {Theme.Temp(snap.GpuTemp)}");
        }

        var paintClock = Stopwatch.StartNew();
        if (_visible && _panel is not null && _panel.IsAlive)
        {
            _panel.Refresh();
            if (_tick % 3 == 0) _panel.Raise();
        }
        paintClock.Stop();

        if (_tick % 20 == 0 && Environment.GetEnvironmentVariable("LGM_TRACE") == "1")
        {
            try
            {
                File.AppendAllText(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "lgm-stats.txt"),
                    $"tick={_tick} sample={_sampler.LastSampleMs:0.0}ms paint={paintClock.Elapsed.TotalMilliseconds:0.0}ms " +
                    $"ws={Environment.WorkingSet / 1048576}MB\n");
            }
            catch { }
        }

        // Sheets repaint only while open, so a closed sheet costs nothing; they
        // also need the fresh sample, otherwise a sheet opened before the first
        // tick would stay empty forever.
        if (_detailsSheet is not null) _detailsSheet.Snap = snap;
        if (_processSheet is not null) _processSheet.Snap = snap;
        _details?.Refresh();
        _processes?.Refresh();

        _tick++;

        // A tray app can run for weeks, so one startup check is not enough. Six
        // hours is frequent enough to notice a release the day it lands, and the
        // API allows 60 requests an hour unauthenticated.
        if (_sinceCheck.Elapsed.TotalHours >= 6 && !_updater.Busy)
        {
            _sinceCheck.Restart();
            _updater.Check();
        }
    }

    // ----------------------------------------------------------------- update

    private void OnUpdateChanged()
    {
        // One balloon per version: checking every few hours should not nag, and a
        // dismissed tip must not come back until something actually changed.
        if (_updater.State == UpdateState.Available && _updater.Latest != _notifiedUpdate)
        {
            _notifiedUpdate = _updater.Latest;
            _tray?.Notify("发现新版本 " + _updater.Latest,
                "托盘菜单 → 设置 → 软件更新，点「更新」即可自动完成");
        }

        if (_settingsSheet is not null)
        {
            SyncUpdate(_settingsSheet);
            _settingsWindow?.Refresh();
        }
    }

    private void SyncUpdate(SettingsSheet sheet)
    {
        sheet.UpdateState = _updater.State;
        sheet.UpdateLatest = _updater.Latest;
        sheet.UpdateMessage = _updater.Message;
        sheet.UpdateProgress = _updater.Progress;
        sheet.CurrentVersion = _updater.CurrentText;
    }

    // ------------------------------------------------------------------ tray

    private IReadOnlyList<(string Text, Action? Action)> BuildMenu()
    {
        bool admin = Sampler.IsAdmin;
        return new List<(string, Action?)>
        {
            (_visible ? "隐藏面板" : "显示面板", TogglePanel),
            ("硬件信息", OpenDetails),
            ("进程管理", OpenProcesses),
            ("设置", OpenSettings),
            (null!, null),
            (_settings.Autostart ? "√ 开机自启" : "开机自启", () =>
            {
                _settings.Autostart = !_settings.Autostart;
                _settings.Save();
                AppSettings.ApplyAutostart(_settings.Autostart, Environment.ProcessPath ?? "");
            }),
            _topmost ? ("√ 置顶显示", () => { _topmost = false; ApplyTopmost(); }) : ("置顶显示", () => { _topmost = true; ApplyTopmost(); }),
            (null!, null),
            (_updater.State == UpdateState.Available ? $"有新版本 {_updater.Latest}" : "检查更新", () =>
            {
                OpenSettings();
                if (_updater.State != UpdateState.Available) _updater.Check();
            }),
            ("退出", Quit),
        };
    }

    private Bitmap PaintTrayFace(IconStyle style)
    {
        int size = 32;
        var bmp = new Bitmap(size, size, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Color.Transparent);

        bool tempMode = style.Field == "cpu_temp";
        double? value = tempMode ? style.Temp : style.Load;
        double frac = tempMode
            ? Math.Clamp(((value ?? 30) - 30) / 70.0, 0, 1)
            : Math.Clamp((value ?? 0) / 100.0, 0, 1);
        var color = tempMode ? Theme.TempColor(style.Temp)
                             : frac > 0.75 ? Theme.AccentOrange : Theme.AccentCyan;

        // dial background so the icon reads on both light and dark taskbars
        using (var back = new SolidBrush(Color.FromArgb(230, 22, 24, 30)))
            g.FillEllipse(back, 2, 2, size - 4, size - 4);

        var rect = new RectangleF(6, 6, size - 12, size - 12);
        using (var track = new Pen(Color.FromArgb(90, 255, 255, 255), 3f))
            g.DrawEllipse(track, rect);
        if (frac > 0.02)
        {
            using var arc = new Pen(color, 3f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            g.DrawArc(arc, rect, -90, (float)(360 * frac));
        }

        using (var dot = new SolidBrush(color))
            g.FillEllipse(dot, size / 2f - 2.5f, size / 2f - 2.5f, 5, 5);

        return bmp;
    }

    // ------------------------------------------------------------- lifecycle

    public void Quit()
    {
        _sampler.Dispose();
        _tray?.Dispose();
        _panel?.Destroy();
        _details?.Destroy();
        _processes?.Destroy();
        _settingsWindow?.Destroy();
        if (_host.IsAlive) Native.PostMessageW(_host.Handle, WM_QUIT, IntPtr.Zero, IntPtr.Zero);
    }
}
