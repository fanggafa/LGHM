// System tray: Shell_NotifyIcon plus a native popup menu. No WinForms, so the
// whole tray path costs a few KB instead of pulling the desktop framework in.
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace LiquidGlassMon;

internal sealed class TrayIcon : IDisposable
{
    private const uint WM_TRAY = 0x8000 + 1;

    private readonly GlassWindow _host;
    private IntPtr _icon;
    private bool _added;
    private string _tip = "Liquid Glass 硬件监控";

    public Func<IReadOnlyList<(string Text, Action? Action)>>? MenuBuilder { get; set; }

    /// <summary>Draws the tray face; receives current load/temperature so the icon can reflect them.</summary>
    public Func<IconStyle, Bitmap>? Painter { get; set; }

    public TrayIcon(GlassWindow host)
    {
        _host = host;
        host.MessageSink += OnMessage;
    }

    public void Show()
    {
        if (!_host.IsAlive) return;

        _icon = BuildIcon();
        var data = Data();
        data.uFlags = Native.NIF_MESSAGE | Native.NIF_ICON | Native.NIF_TIP;
        _added = Native.Shell_NotifyIconW(Native.NIM_ADD, ref data);
    }

    private Native.NOTIFYICONDATA Data() => new()
    {
        cbSize = Marshal.SizeOf<Native.NOTIFYICONDATA>(),
        hWnd = _host.Handle,
        uID = 1,
        uCallbackMessage = WM_TRAY,
        hIcon = _icon,
        szTip = _tip,
        szInfo = "",
        szInfoTitle = "",
    };

    public bool Added => _added;

    public void UpdateTip(string tip)
    {
        if (!_added) return;
        _tip = tip.Length > 120 ? tip[..120] : tip;
        var data = Data();
        data.uFlags = Native.NIF_TIP;
        Native.Shell_NotifyIconW(Native.NIM_MODIFY, ref data);
    }

    /// <summary>Balloon tip, used for "a new version is out" and nothing chatty.</summary>
    public void Notify(string title, string text)
    {
        if (!_added) return;
        var data = Data();
        data.uFlags = Native.NIF_INFO;
        data.szInfo = text.Length > 240 ? text[..240] : text;
        data.szInfoTitle = title.Length > 60 ? title[..60] : title;
        data.dwInfoFlags = Native.NIIF_INFO;
        Native.Shell_NotifyIconW(Native.NIM_MODIFY, ref data);
    }

    public void RefreshIcon()
    {
        if (!_added) return;
        var old = _icon;
        _icon = BuildIcon();
        var data = Data();
        data.uFlags = Native.NIF_ICON;
        Native.Shell_NotifyIconW(Native.NIM_MODIFY, ref data);
        if (old != IntPtr.Zero) Native.DestroyIcon(old);
    }

    private void OnMessage(uint msg, IntPtr wParam, IntPtr lParam)
    {
        if (msg != WM_TRAY) return;
        int evt = (int)(long)lParam;
        switch (evt)
        {
            case 0x0202: // WM_LBUTTONUP
            case 0x0403: // WM_LBUTTONDBLCLK
                ClickAction?.Invoke();
                break;
            case 0x0205: // WM_RBUTTONUP
                ShowMenu();
                break;
        }
    }

    public Action? ClickAction { get; set; }

    private void ShowMenu()
    {
        var items = MenuBuilder?.Invoke() ?? Array.Empty<(string, Action?)>();
        IntPtr menu = Native.CreatePopupMenu();
        var ids = new List<(int Id, Action Action)>();
        try
        {
            Native.GetCursorPos(out var pt);
            int id = 1;
            foreach (var (text, action) in items)
            {
                if (action is null)
                {
                    Native.AppendMenuW(menu, Native.MF_SEPARATOR, IntPtr.Zero, "");
                    continue;
                }
                uint flags = Native.MF_STRING;
                if (text.StartsWith("√ "))
                {
                    flags |= Native.MF_CHECKED;
                }
                Native.AppendMenuW(menu, flags, (IntPtr)id, text.Replace("√ ", ""));
                ids.Add((id, action));
                id++;
            }

            // Foreground first, otherwise the menu refuses to dismiss on click-away.
            Native.SetForegroundWindow(_host.Handle);
            int picked = Native.TrackPopupMenu(menu, Native.TPM_RETURNCMD | Native.TPM_RIGHTBUTTON,
                pt.x, pt.y, 0, _host.Handle, IntPtr.Zero);
            var hit = ids.FirstOrDefault(i => i.Id == picked);
            if (hit.Action is not null && picked != 0)
                hit.Action();
        }
        finally { Native.DestroyMenu(menu); }
    }

    private IntPtr BuildIcon()
    {
        int size = 32;
        using var bmp = new Bitmap(size, size, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bmp))
        {
            Glass.Prepare(g);
            g.Clear(Color.Transparent);
            Painter?.Invoke(Style)?.Let(sb =>
            {
                using (sb) g.DrawImage(sb, 0, 0, size, size);
            });
        }

        IntPtr color = bmp.GetHbitmap(Color.FromArgb(0, 0, 0, 0));
        using var maskBmp = new Bitmap(size, size, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using (var mg = Graphics.FromImage(maskBmp)) mg.Clear(Color.Transparent);
        IntPtr mask = maskBmp.GetHbitmap(Color.FromArgb(0, 0, 0, 0));

        var info = new Native.ICONINFO { fIcon = true, hbmMask = mask, hbmColor = color };
        IntPtr icon = Native.CreateIconIndirect(ref info);
        Native.DeleteObject(color);
        Native.DeleteObject(mask);
        return icon;
    }

    /// <summary>Live values the icon face can show.</summary>
    public IconStyle Style { get; set; } = new();

    public void Dispose()
    {
        if (_added)
        {
            var data = Data();
            Native.Shell_NotifyIconW(Native.NIM_DELETE, ref data);
            _added = false;
        }
        if (_icon != IntPtr.Zero)
        {
            Native.DestroyIcon(_icon);
            _icon = IntPtr.Zero;
        }
    }
}

internal sealed class IconStyle
{
    public double? Load { get; set; }
    public double? Temp { get; set; }
    public string Field { get; set; } = "cpu_load";
}

internal static class ObjectExtensions
{
    public static void Let<T>(this T self, Action<T> action) => action(self);
}
