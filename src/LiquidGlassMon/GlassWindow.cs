// A borderless, per-pixel-alpha window. Everything the user sees comes from a
// single GDI+ bitmap uploaded through UpdateLayeredWindow, so rounded corners
// and the drop shadow are genuinely transparent instead of painted over a
// background colour.
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace LiquidGlassMon;

internal sealed class GlassWindow : IDisposable
{
    private static readonly Dictionary<IntPtr, GlassWindow> Registry = new();
    private static readonly object ClassLock = new();
    private static Native.WndProc? _procKeepAlive;
    private static ushort _atom;

    private Bitmap? _frame;
    private int _dragStartX, _dragStartY, _winStartX, _winStartY;
    private bool _dragging, _pressed, _trackingLeave;

    public IntPtr Handle { get; private set; }
    public bool IsVisible { get; private set; }
    public string Name { get; init; } = "glass";

    /// <summary>Produces the next frame. Called on the UI thread.</summary>
    public Func<Bitmap?>? Painter { get; set; }

    public Action<int, int>? OnClick { get; set; }
    public Action<int, int>? OnHover { get; set; }
    public Action? OnLeave { get; set; }
    public Action? OnDragEnd { get; set; }
    public Action? OnDpiChanged { get; set; }

    /// <summary>Raw messages the window does not interpret (tray callbacks, app wake-ups).</summary>
    public Action<uint, IntPtr, IntPtr>? MessageSink { get; set; }

    public bool IsAlive => Handle != IntPtr.Zero && Native.IsWindow(Handle);

    public void Create(int x, int y, int w, int h, bool topmost = true)
    {
        EnsureClass();
        int ex = Native.WS_EX_LAYERED | Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE;
        if (topmost) ex |= Native.WS_EX_TOPMOST;

        Handle = Native.CreateWindowExW(ex, "LGM_GlassWindow_" + Name, Name, Native.WS_POPUP,
            x, y, w, h, IntPtr.Zero, IntPtr.Zero, Native.GetModuleHandleW(null), IntPtr.Zero);

        if (Handle == IntPtr.Zero) return;
        Registry[Handle] = this;
    }

    private static void EnsureClass()
    {
        lock (ClassLock)
        {
            if (_atom != 0) return;
            _procKeepAlive = StaticProc;
            var wc = new Native.WNDCLASSEX
            {
                cbSize = Marshal.SizeOf<Native.WNDCLASSEX>(),
                style = 0,
                lpfnWndProc = _procKeepAlive,
                hInstance = Native.GetModuleHandleW(null),
                hCursor = Native.LoadCursorW(IntPtr.Zero, 32512), // IDC_ARROW
                lpszClassName = "LGM_GlassWindow",
            };
            // Register one class per window name so several sheets can coexist.
            foreach (var n in new[] { "panel", "details", "processes", "settings", "setup", "host" })
            {
                wc.lpszClassName = "LGM_GlassWindow_" + n;
                Native.RegisterClassExW(ref wc);
            }
            _atom = 1;
        }
    }

    private static IntPtr StaticProc(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam)
    {
        if (Registry.TryGetValue(hwnd, out var self))
            return self.Proc(msg, wParam, lParam);
        return Native.DefWindowProcW(hwnd, msg, wParam, lParam);
    }

    private IntPtr Proc(uint msg, IntPtr wParam, IntPtr lParam)
    {
        int x = unchecked((short)(long)lParam);
        int y = unchecked((short)((long)lParam >> 16));

        switch (msg)
        {
            case Native.WM_LBUTTONDOWN:
                _pressed = true;
                _dragging = false;
                Native.GetCursorPos(out var p0);
                _dragStartX = p0.x; _dragStartY = p0.y;
                Native.GetWindowRect(Handle, out var r0);
                _winStartX = r0.left; _winStartY = r0.top;
                Native.SetCapture(Handle);
                return IntPtr.Zero;

            case Native.WM_MOUSEMOVE:
                if (!_trackingLeave)
                {
                    var tme = new Native.TRACKMOUSEEVENT
                    {
                        cbSize = Marshal.SizeOf<Native.TRACKMOUSEEVENT>(),
                        dwFlags = Native.TME_LEAVE,
                        hwndTrack = Handle,
                    };
                    if (Native.TrackMouseEvent(ref tme)) _trackingLeave = true;
                }

                if (_pressed)
                {
                    Native.GetCursorPos(out var pc);
                    int dx = pc.x - _dragStartX, dy = pc.y - _dragStartY;
                    if (!_dragging && (Math.Abs(dx) > 3 || Math.Abs(dy) > 3)) _dragging = true;
                    if (_dragging)
                    {
                        // Position only: the layered surface travels with the
                        // window, so re-uploading the bitmap here is what makes
                        // dragging stutter.
                        Native.SetWindowPos(Handle, IntPtr.Zero, _winStartX + dx, _winStartY + dy, 0, 0,
                            Native.SWP_NOSIZE | Native.SWP_NOZORDER | Native.SWP_NOACTIVATE | Native.SWP_NOREDRAW);
                        return IntPtr.Zero;
                    }
                }
                OnHover?.Invoke(x, y);
                return IntPtr.Zero;

            case Native.WM_LBUTTONUP:
                bool wasDrag = _dragging;
                _pressed = false;
                _dragging = false;
                Native.ReleaseCapture();
                if (wasDrag) OnDragEnd?.Invoke();
                else OnClick?.Invoke(x, y);
                return IntPtr.Zero;

            case Native.WM_MOUSELEAVE:
                _trackingLeave = false;
                OnLeave?.Invoke();
                return IntPtr.Zero;

            case Native.WM_DPICHANGED:
                OnDpiChanged?.Invoke();
                return IntPtr.Zero;

            case Native.WM_DESTROY:
                Registry.Remove(Handle);
                Handle = IntPtr.Zero;
                return IntPtr.Zero;

            case Native.WM_NCHITTEST:
                return (IntPtr)Native.HTCLIENT;
        }
        MessageSink?.Invoke(msg, wParam, lParam);
        return Native.DefWindowProcW(Handle, msg, wParam, lParam);
    }

    public void Refresh()
    {
        if (!IsAlive || Painter is null) return;
        var frame = Painter();
        if (frame is null) return;
        _frame = frame;
        Upload(frame);
    }

    /// <summary>Pushes a frame straight to the screen (used before the first Show).</summary>
    public void Present(Bitmap frame)
    {
        if (!IsAlive) return;
        _frame = frame;
        Upload(frame);
    }

    private void Upload(Bitmap frame)
    {
        int w = frame.Width, h = frame.Height;

        Native.GetWindowRect(Handle, out var rect);
        var dst = new Native.POINT(rect.left, rect.top);
        var size = new Native.SIZE(w, h);
        var src = new Native.POINT(0, 0);
        var blend = new Native.BLENDFUNCTION
        {
            BlendOp = Native.AC_SRC_OVER,
            SourceConstantAlpha = 255,
            AlphaFormat = Native.AC_SRC_ALPHA,
        };

        IntPtr screenDc = Native.GetDC(IntPtr.Zero);
        IntPtr memDc = Native.CreateCompatibleDC(screenDc);
        var bi = new Native.BITMAPINFO
        {
            bmiHeader = new Native.BITMAPINFOHEADER
            {
                biSize = Marshal.SizeOf<Native.BITMAPINFOHEADER>(),
                biWidth = w,
                biHeight = -h, // top-down
                biPlanes = 1,
                biBitCount = 32,
                biCompression = 0,
            },
        };

        IntPtr dib = Native.CreateDIBSection(memDc, ref bi, Native.DIB_RGB_COLORS, out IntPtr bits, IntPtr.Zero, 0);
        if (dib == IntPtr.Zero)
        {
            Native.DeleteDC(memDc);
            Native.ReleaseDC(IntPtr.Zero, screenDc);
            return;
        }

        IntPtr old = Native.SelectObject(memDc, dib);
        WritePremultiplied(frame, bits);
        Native.UpdateLayeredWindow(Handle, screenDc, ref dst, ref size, memDc, ref src, 0, ref blend, Native.ULW_ALPHA);

        Native.SelectObject(memDc, old);
        Native.DeleteObject(dib);
        Native.DeleteDC(memDc);
        Native.ReleaseDC(IntPtr.Zero, screenDc);
    }

    /// <summary>
    /// UpdateLayeredWindow expects premultiplied BGRA. GDI+ hands out straight
    /// alpha, and skipping this step is what produces bright fringes around
    /// antialiased text and rounded corners.
    /// </summary>
    private static unsafe void WritePremultiplied(Bitmap frame, IntPtr dest)
    {
        var data = frame.LockBits(new Rectangle(0, 0, frame.Width, frame.Height),
            ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            byte* srcBase = (byte*)data.Scan0;
            byte* dstBase = (byte*)dest;
            int rowBytes = frame.Width * 4;
            for (int row = 0; row < frame.Height; row++)
            {
                byte* s = srcBase + row * data.Stride;
                byte* d = dstBase + row * rowBytes;
                for (int i = 0; i < rowBytes; i += 4)
                {
                    byte a = s[i + 3];
                    if (a == 255)
                    {
                        *(uint*)(d + i) = *(uint*)(s + i);
                    }
                    else if (a == 0)
                    {
                        *(uint*)(d + i) = 0;
                    }
                    else
                    {
                        d[i + 0] = (byte)(s[i + 0] * a / 255);
                        d[i + 1] = (byte)(s[i + 1] * a / 255);
                        d[i + 2] = (byte)(s[i + 2] * a / 255);
                        d[i + 3] = a;
                    }
                }
            }
        }
        finally { frame.UnlockBits(data); }
    }

    public void Show()
    {
        if (!IsAlive) return;
        Native.ShowWindow(Handle, Native.SW_SHOW);
        IsVisible = true;
    }

    public void Hide()
    {
        if (!IsAlive) return;
        Native.ShowWindow(Handle, Native.SW_HIDE);
        IsVisible = false;
    }

    /// <summary>Keeps a NOACTIVATE topmost window from being pushed behind others.</summary>
    public void Raise() => _ = Native.SetWindowPos(Handle, (IntPtr)(-1), 0, 0, 0, 0,
        Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);

    public (int x, int y) Position()
    {
        Native.GetWindowRect(Handle, out var r);
        return (r.left, r.top);
    }

    public void Move(int x, int y) => _ = Native.SetWindowPos(Handle, IntPtr.Zero, x, y, 0, 0,
        Native.SWP_NOSIZE | Native.SWP_NOZORDER | Native.SWP_NOACTIVATE);

    public void Destroy()
    {
        if (!IsAlive) return;
        Native.DestroyWindow(Handle);
        Handle = IntPtr.Zero;
    }

    /// <summary>Force a fresh frame; used when the panel size or DPI changes.</summary>
    public void Invalidate() 
    {
        _frame?.Dispose();
        _frame = null;
    }

    public void Dispose()
    {
        Destroy();
        _frame?.Dispose();
    }
}
