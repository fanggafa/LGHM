// Win32 surface. Only what the panel actually needs: a layered window, a tray
// icon, DIB upload helpers and three kernel queries. Everything else is either
// managed (NetworkInterface / Process / DriveInfo / Ping) or handled by LHM.
using System.Runtime.InteropServices;

namespace LiquidGlassMon;

internal static class Native
{
    // ---------------------------------------------------------------- constants

    public const int WS_POPUP = unchecked((int)0x80000000);
    public const int WS_EX_LAYERED = 0x00080000;
    public const int WS_EX_TOOLWINDOW = 0x00000080;
    public const int WS_EX_TOPMOST = 0x00000008;
    public const int WS_EX_NOACTIVATE = 0x08000000;

    public const int SW_SHOW = 5;
    public const int SW_HIDE = 0;

    public const uint SWP_NOSIZE = 0x0001;
    public const uint SWP_NOMOVE = 0x0002;
    public const uint SWP_NOZORDER = 0x0004;
    public const uint SWP_NOACTIVATE = 0x0010;
    public const uint SWP_NOREDRAW = 0x0008;

    public const int ULW_ALPHA = 2;
    public const byte AC_SRC_OVER = 0;
    public const byte AC_SRC_ALPHA = 1;

    public const int WM_DESTROY = 0x0002;
    public const int WM_MOUSEMOVE = 0x0200;
    public const int WM_LBUTTONDOWN = 0x0201;
    public const int WM_LBUTTONUP = 0x0202;
    public const int WM_RBUTTONUP = 0x0205;
    public const int WM_MOUSELEAVE = 0x02A3;
    public const int WM_NCHITTEST = 0x0084;
    public const int WM_TIMER = 0x0113;
    public const int WM_DPICHANGED = 0x02E0;
    public const int TME_LEAVE = 0x0002;
    public const int HTCLIENT = 1;

    public const int SPI_GETWORKAREA = 0x0030;

    public const uint NIM_ADD = 0;
    public const uint NIM_MODIFY = 1;
    public const uint NIM_DELETE = 2;
    public const uint NIF_MESSAGE = 0x01;
    public const uint NIF_ICON = 0x02;
    public const uint NIF_TIP = 0x04;
    public const uint NIF_INFO = 0x10;
    public const uint NIIF_INFO = 0x01;

    public const uint MF_STRING = 0x0000;
    public const uint MF_SEPARATOR = 0x0800;
    public const uint MF_CHECKED = 0x0008;
    public const uint MF_GRAYED = 0x0001;
    public const uint TPM_RIGHTBUTTON = 0x0002;
    public const uint TPM_RETURNCMD = 0x0100;

    public const int LOGPIXELSX = 88;

    // ---------------------------------------------------------------- structs

    [StructLayout(LayoutKind.Sequential)]
    public struct POINT
    {
        public int x, y;
        public POINT(int x, int y) { this.x = x; this.y = y; }
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct SIZE
    {
        public int cx, cy;
        public SIZE(int cx, int cy) { this.cx = cx; this.cy = cy; }
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct RECT
    {
        public int left, top, right, bottom;
        public int Width => right - left;
        public int Height => bottom - top;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct BLENDFUNCTION
    {
        public byte BlendOp, BlendFlags, SourceConstantAlpha, AlphaFormat;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct BITMAPINFOHEADER
    {
        public int biSize, biWidth, biHeight;
        public short biPlanes, biBitCount;
        public int biCompression, biSizeImage, biXPelsPerMeter, biYPelsPerMeter,
                   biClrUsed, biClrImportant;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct BITMAPINFO
    {
        public BITMAPINFOHEADER bmiHeader;
        public int bmiColors;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct ICONINFO
    {
        public bool fIcon;
        public int xHotspot, yHotspot;
        public IntPtr hbmMask, hbmColor;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct TRACKMOUSEEVENT
    {
        public int cbSize;
        public int dwFlags;
        public IntPtr hwndTrack;
        public int dwHoverTime;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct NOTIFYICONDATA
    {
        public int cbSize;
        public IntPtr hWnd;
        public uint uID;
        public uint uFlags;
        public uint uCallbackMessage;
        public IntPtr hIcon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string szTip;
        public uint dwState, dwStateMask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string szInfo;
        public uint uVersion;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string szInfoTitle;
        public uint dwInfoFlags;
        public Guid guidItem;
        public IntPtr hBalloonIcon;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct MEMORYSTATUSEX
    {
        public uint dwLength;
        public uint dwMemoryLoad;
        public ulong ullTotalPhys, ullAvailPhys, ullTotalPageFile,
                     ullAvailPageFile, ullTotalVirtual, ullAvailVirtual, ullAvailExtendedVirtual;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct MSG
    {
        public IntPtr hwnd;
        public uint message;
        public IntPtr wParam, lParam;
        public uint time;
        public int ptX, ptY;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct WNDCLASSEX
    {
        public int cbSize;
        public uint style;
        public WndProc lpfnWndProc;
        public int cbClsExtra, cbWndExtra;
        public IntPtr hInstance, hIcon, hCursor, hbrBackground;
        public string lpszMenuName, lpszClassName;
        public IntPtr hIconSm;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct PROCESSOR_POWER_INFORMATION
    {
        public uint Number, MaxMhz, CurrentMhz, MhzLimit, MaxIdleState, CurrentIdleState;
    }

    // ---------------------------------------------------------------- delegates

    public delegate IntPtr WndProc(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam);

    // ---------------------------------------------------------------- user32

    [DllImport("user32", SetLastError = true, CharSet = CharSet.Unicode)]
    public static extern ushort RegisterClassExW(ref WNDCLASSEX wc);

    [DllImport("user32", SetLastError = true, CharSet = CharSet.Unicode)]
    public static extern IntPtr CreateWindowExW(int exStyle, string className, string windowName,
        int style, int x, int y, int w, int h, IntPtr parent, IntPtr menu, IntPtr inst, IntPtr param);

    [DllImport("user32", CharSet = CharSet.Unicode)]
    public static extern IntPtr DefWindowProcW(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32")] public static extern bool DestroyWindow(IntPtr hwnd);
    [DllImport("user32")] public static extern bool ShowWindow(IntPtr hwnd, int cmd);
    [DllImport("user32")] public static extern bool IsWindow(IntPtr hwnd);

    [DllImport("user32")]
    public static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);

    [DllImport("user32")] public static extern bool GetWindowRect(IntPtr hwnd, out RECT rect);
    [DllImport("user32")] public static extern IntPtr GetDC(IntPtr hwnd);
    [DllImport("user32")] public static extern int ReleaseDC(IntPtr hwnd, IntPtr dc);
    [DllImport("user32")] public static extern IntPtr SetCapture(IntPtr hwnd);
    [DllImport("user32")] public static extern bool ReleaseCapture();
    [DllImport("user32")] public static extern bool TrackMouseEvent(ref TRACKMOUSEEVENT tme);
    [DllImport("user32")] public static extern IntPtr LoadCursorW(IntPtr inst, IntPtr name);

    [DllImport("user32")]
    public static extern bool SystemParametersInfoW(int action, int param, out RECT rect, int winIni);

    [DllImport("user32")] public static extern int GetMessageW(out MSG msg, IntPtr hwnd, uint min, uint max);
    [DllImport("user32")] public static extern bool TranslateMessage(ref MSG msg);
    [DllImport("user32")] public static extern IntPtr DispatchMessageW(ref MSG msg);
    [DllImport("user32")] public static extern bool PostMessageW(IntPtr hwnd, uint msg, IntPtr w, IntPtr l);

    [DllImport("user32")]
    public static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr dstDc, ref POINT dstPos,
        ref SIZE size, IntPtr srcDc, ref POINT srcPos, int colorKey, ref BLENDFUNCTION blend, int flags);

    [DllImport("user32")] public static extern IntPtr CreatePopupMenu();
    [DllImport("user32", CharSet = CharSet.Unicode)]
    public static extern bool AppendMenuW(IntPtr menu, uint flags, IntPtr id, string text);
    [DllImport("user32")]
    public static extern int TrackPopupMenu(IntPtr menu, uint flags, int x, int y,
        int reserved, IntPtr hwnd, IntPtr rect);
    [DllImport("user32")] public static extern bool DestroyMenu(IntPtr menu);
    [DllImport("user32")] public static extern bool SetForegroundWindow(IntPtr hwnd);
    [DllImport("user32")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32")] public static extern bool GetCursorPos(out POINT p);
    [DllImport("user32")] public static extern int GetSystemMetrics(int index);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct DISPLAY_DEVICE
    {
        public int cb;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string DeviceName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceString;
        public int StateFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceID;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceKey;
    }

    [DllImport("user32", CharSet = CharSet.Unicode)]
    public static extern bool EnumDisplayDevicesW(string? device, int index,
        ref DISPLAY_DEVICE info, int flags);

    [DllImport("user32")] public static extern IntPtr CreateIconIndirect(ref ICONINFO info);
    [DllImport("user32")] public static extern bool DestroyIcon(IntPtr icon);

    /// <summary>
    /// CPU sets carry the hybrid topology (EfficiencyClass, CoreIndex) that
    /// WMI does not expose at all. Used to split 6P+4E on Alder Lake and later.
    /// </summary>
    [DllImport("kernel32", SetLastError = true)]
    public static extern bool GetSystemCpuSetInformation(IntPtr information, int informationLength,
        out int returnLength, IntPtr process, int flags);

    // ---------------------------------------------------------------- gdi32

    [DllImport("gdi32")] public static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32")] public static extern IntPtr CreateCompatibleBitmap(IntPtr dc, int w, int h);
    [DllImport("gdi32")] public static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
    [DllImport("gdi32")] public static extern bool DeleteObject(IntPtr obj);
    [DllImport("gdi32")] public static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32")] public static extern int GetDeviceCaps(IntPtr dc, int index);

    [DllImport("gdi32")]
    public static extern int SetDIBits(IntPtr dc, IntPtr bmp, int start, int lines,
        byte[] bits, ref BITMAPINFOHEADER bi, int usage);

    /// <summary>32-bpp top-down DIB: the only reliable surface for per-pixel alpha upload.</summary>
    [DllImport("gdi32")]
    public static extern IntPtr CreateDIBSection(IntPtr dc, ref BITMAPINFO bi, uint usage,
        out IntPtr bits, IntPtr section, uint offset);

    public const uint DIB_RGB_COLORS = 0;

    // ---------------------------------------------------------------- shell32

    [DllImport("shell32", CharSet = CharSet.Unicode)]
    public static extern bool Shell_NotifyIconW(uint msg, ref NOTIFYICONDATA data);

    [DllImport("shell32", CharSet = CharSet.Unicode)]
    public static extern int ShellExecuteW(IntPtr hwnd, string op, string file, string args, string dir, int show);

    [DllImport("shell32")] public static extern bool IsUserAnAdmin();

    // ---------------------------------------------------------------- kernel32

    [DllImport("kernel32", CharSet = CharSet.Unicode)]
    public static extern IntPtr GetModuleHandleW(string? name);

    [DllImport("kernel32")]
    public static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX status);

    [DllImport("kernel32")]
    public static extern bool GetSystemTimes(out long idle, out long kernel, out long user);

    [DllImport("kernel32")] public static extern ulong GetTickCount64();

    [DllImport("powrprof")]
    public static extern int CallNtPowerInformation(int level, IntPtr input, int inputSize,
        IntPtr output, int outputSize);

    // ---------------------------------------------------------------- helpers

    /// <summary>Current MHz of every logical core, straight from the power manager (no admin needed).</summary>
    public static int CpuMhz(int cores)
    {
        try
        {
            int size = Marshal.SizeOf<PROCESSOR_POWER_INFORMATION>() * Math.Max(1, cores);
            IntPtr buf = Marshal.AllocCoTaskMem(size);
            try
            {
                // 11 == ProcessorInformation
                int rc = CallNtPowerInformation(11, IntPtr.Zero, 0, buf, size);
                if (rc != 0) return 0;
                long best = 0;
                for (int i = 0; i < cores; i++)
                {
                    IntPtr item = IntPtr.Add(buf, i * Marshal.SizeOf<PROCESSOR_POWER_INFORMATION>());
                    var info = Marshal.PtrToStructure<PROCESSOR_POWER_INFORMATION>(item);
                    if (info.CurrentMhz > best) best = info.CurrentMhz;
                }
                return (int)best;
            }
            finally { Marshal.FreeCoTaskMem(buf); }
        }
        catch { return 0; }
    }

    public static int DpiOf(IntPtr hwnd)
    {
        try
        {
            IntPtr dc = GetDC(hwnd);
            int dpi = GetDeviceCaps(dc, LOGPIXELSX);
            ReleaseDC(hwnd, dc);
            return dpi <= 0 ? 96 : dpi;
        }
        catch { return 96; }
    }
}
