using System.Runtime.InteropServices;

namespace HabitGrid.Platform.Desktop;

/// <summary>
/// Quản lý biểu tượng khay hệ thống (System Tray NotifyIcon) và menu ngữ cảnh bằng Win32 API thuần
/// (không phụ thuộc WPF hay WinForms để dùng được trực tiếp từ HabitGrid.Platform).
/// </summary>
public sealed class SystemTrayManager : IDisposable
{
    private const uint IdOpenDashboard = 1001;
    private const uint IdEditMode = 1002;
    private const uint IdDiscreetMode = 1003;
    private const uint IdToggleWidgets = 1004;
    private const uint IdSettings = 1005;
    private const uint IdExit = 1006;

    private const uint MfString = 0x00000000;
    private const uint MfChecked = 0x00000008;
    private const uint MfSeparator = 0x00000800;
    private const uint MfDefault = 0x00001000;
    private const uint TpmRightButton = 0x0002;
    private const uint TpmReturnCmd = 0x0100;
    private const uint TpmNonotify = 0x0080;
    private const uint WmNull = 0x0000;
    private const int HwndMessage = -3;

    private delegate IntPtr WndProcDelegate(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WndClassEx
    {
        public uint CbSize;
        public uint Style;
        public IntPtr LpfnWndProc;
        public int CbClsExtra;
        public int CbWndExtra;
        public IntPtr HInstance;
        public IntPtr HIcon;
        public IntPtr HCursor;
        public IntPtr HbrBackground;
        public string? LpszMenuName;
        public string LpszClassName;
        public IntPtr HIconSm;
    }

    private readonly Func<bool> _getEditMode;
    private readonly Action<bool> _setEditMode;
    private readonly Func<bool>? _getDiscreetMode;
    private readonly Action? _toggleDiscreetMode;
    private readonly Action _openDashboard;
    private readonly Action _openSettings;
    private readonly Action _toggleWidgets;
    private readonly Action _exitApp;
    private readonly WndProcDelegate _wndProc;
    private readonly string _className;
    private readonly IntPtr _hInstance;
    private IntPtr _hwnd;
    private IntPtr _extractedIcon;
    private bool _disposed;

    public SystemTrayManager(
        Func<bool> getEditMode,
        Action<bool> setEditMode,
        Action openDashboard,
        Action openSettings,
        Action toggleWidgets,
        Action exitApp,
        Func<bool>? getDiscreetMode = null,
        Action? toggleDiscreetMode = null)
    {
        _getEditMode = getEditMode ?? throw new ArgumentNullException(nameof(getEditMode));
        _setEditMode = setEditMode ?? throw new ArgumentNullException(nameof(setEditMode));
        _openDashboard = openDashboard ?? throw new ArgumentNullException(nameof(openDashboard));
        _openSettings = openSettings ?? throw new ArgumentNullException(nameof(openSettings));
        _toggleWidgets = toggleWidgets ?? throw new ArgumentNullException(nameof(toggleWidgets));
        _exitApp = exitApp ?? throw new ArgumentNullException(nameof(exitApp));
        _getDiscreetMode = getDiscreetMode;
        _toggleDiscreetMode = toggleDiscreetMode;

        _wndProc = OnWindowMessage;
        _className = "HabitGridTray_" + Guid.NewGuid().ToString("N");
        _hInstance = GetModuleHandle(null);

        CreateMessageWindow();
        InstallTrayIcon();
    }

    private void CreateMessageWindow()
    {
        var wc = new WndClassEx
        {
            CbSize = (uint)Marshal.SizeOf<WndClassEx>(),
            LpfnWndProc = Marshal.GetFunctionPointerForDelegate(_wndProc),
            HInstance = _hInstance,
            LpszClassName = _className
        };

        RegisterClassEx(ref wc);
        _hwnd = CreateWindowEx(
            0,
            _className,
            "HabitGridTrayWindow",
            0,
            0, 0, 0, 0,
            new IntPtr(HwndMessage),
            IntPtr.Zero,
            _hInstance,
            IntPtr.Zero);
    }

    private void InstallTrayIcon()
    {
        if (_hwnd == IntPtr.Zero)
        {
            return;
        }

        var hIcon = GetApplicationIconHandle();

        var data = new WindowInterop.NOTIFYICONDATA
        {
            cbSize = Marshal.SizeOf<WindowInterop.NOTIFYICONDATA>(),
            hWnd = _hwnd,
            uID = 1001,
            uFlags = WindowInterop.NIF_MESSAGE | WindowInterop.NIF_ICON | WindowInterop.NIF_TIP,
            uCallbackMessage = WindowInterop.WM_TRAYICON,
            hIcon = hIcon,
            szTip = "HabitGrid 6.0 — Desktop Widgets"
        };

        WindowInterop.Shell_NotifyIcon(WindowInterop.NIM_ADD, ref data);
    }

    private IntPtr GetApplicationIconHandle()
    {
        try
        {
            var icoPath = Path.Combine(AppContext.BaseDirectory, "HabitGrid.ico");
            if (File.Exists(icoPath))
            {
                var cx = Math.Max(16, WindowInterop.GetSystemMetrics(WindowInterop.SM_CXSMICON));
                var cy = Math.Max(16, WindowInterop.GetSystemMetrics(WindowInterop.SM_CYSMICON));
                var hLoaded = WindowInterop.LoadImage(
                    IntPtr.Zero,
                    icoPath,
                    WindowInterop.IMAGE_ICON,
                    cx,
                    cy,
                    WindowInterop.LR_LOADFROMFILE);
                if (hLoaded != IntPtr.Zero)
                {
                    _extractedIcon = hLoaded;
                    return hLoaded;
                }
            }

            var exePath = Environment.ProcessPath;
            if (!string.IsNullOrEmpty(exePath))
            {
                var hIcon = WindowInterop.ExtractIcon(IntPtr.Zero, exePath, 0);
                if (hIcon != IntPtr.Zero && hIcon != new IntPtr(1))
                {
                    _extractedIcon = hIcon;
                    return hIcon;
                }
            }
        }
        catch
        {
            // fallback
        }

        return WindowInterop.LoadIcon(IntPtr.Zero, new IntPtr(32512)); // IDI_APPLICATION
    }

    private IntPtr OnWindowMessage(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam)
    {
        if (msg == WindowInterop.WM_TRAYICON)
        {
            var eventId = lParam.ToInt32() & 0xFFFF;
            if (eventId == WindowInterop.WM_LBUTTONUP)
            {
                _openDashboard();
                return IntPtr.Zero;
            }

            if (eventId == WindowInterop.WM_RBUTTONUP)
            {
                ShowContextMenu();
                return IntPtr.Zero;
            }
        }

        return DefWindowProc(hwnd, msg, wParam, lParam);
    }

    private void ShowContextMenu()
    {
        if (_hwnd == IntPtr.Zero)
        {
            return;
        }

        var hMenu = CreatePopupMenu();
        if (hMenu == IntPtr.Zero)
        {
            return;
        }

        try
        {
            AppendMenu(hMenu, MfString | MfDefault, IdOpenDashboard, "Mở HabitGrid");
            AppendMenu(hMenu, MfString | (_getEditMode() ? MfChecked : 0), IdEditMode, "Chế độ chỉnh sửa Widget");

            if (_toggleDiscreetMode is not null)
            {
                var discreet = _getDiscreetMode?.Invoke() == true;
                AppendMenu(hMenu, MfString | (discreet ? MfChecked : 0), IdDiscreetMode, "Chế độ Kín đáo (Discreet)");
            }

            AppendMenu(hMenu, MfString, IdToggleWidgets, "Hiện / Ẩn tất cả Widget");
            AppendMenu(hMenu, MfSeparator, 0, null);
            AppendMenu(hMenu, MfString, IdSettings, "Cài đặt");
            AppendMenu(hMenu, MfSeparator, 0, null);
            AppendMenu(hMenu, MfString, IdExit, "Thoát hoàn toàn");

            WindowInterop.GetCursorPos(out var pt);
            SetForegroundWindow(_hwnd);
            var cmd = TrackPopupMenu(hMenu, TpmRightButton | TpmReturnCmd | TpmNonotify, pt.X, pt.Y, 0, _hwnd, IntPtr.Zero);
            PostMessage(_hwnd, WmNull, IntPtr.Zero, IntPtr.Zero);

            switch (cmd)
            {
                case IdOpenDashboard:
                    _openDashboard();
                    break;
                case IdEditMode:
                    _setEditMode(!_getEditMode());
                    break;
                case IdDiscreetMode:
                    _toggleDiscreetMode?.Invoke();
                    break;
                case IdToggleWidgets:
                    _toggleWidgets();
                    break;
                case IdSettings:
                    _openSettings();
                    break;
                case IdExit:
                    _exitApp();
                    break;
            }
        }
        finally
        {
            DestroyMenu(hMenu);
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;

        if (_hwnd != IntPtr.Zero)
        {
            var data = new WindowInterop.NOTIFYICONDATA
            {
                cbSize = Marshal.SizeOf<WindowInterop.NOTIFYICONDATA>(),
                hWnd = _hwnd,
                uID = 1001
            };

            WindowInterop.Shell_NotifyIcon(WindowInterop.NIM_DELETE, ref data);
            DestroyWindow(_hwnd);
            _hwnd = IntPtr.Zero;
        }

        if (_extractedIcon != IntPtr.Zero)
        {
            DestroyIcon(_extractedIcon);
            _extractedIcon = IntPtr.Zero;
        }

        UnregisterClass(_className, _hInstance);
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr GetModuleHandle(string? lpModuleName);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern ushort RegisterClassEx(ref WndClassEx lpwcx);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnregisterClass(string lpClassName, IntPtr hInstance);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateWindowEx(
        uint dwExStyle,
        string lpClassName,
        string lpWindowName,
        uint dwStyle,
        int x, int y, int nWidth, int nHeight,
        IntPtr hWndParent,
        IntPtr hMenu,
        IntPtr hInstance,
        IntPtr lpParam);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyWindow(IntPtr hWnd);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr DefWindowProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr CreatePopupMenu();

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AppendMenu(IntPtr hMenu, uint uFlags, uint uIDNewItem, string? lpNewItem);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint TrackPopupMenu(IntPtr hMenu, uint uFlags, int x, int y, int nReserved, IntPtr hWnd, IntPtr prcRect);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyMenu(IntPtr hMenu);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PostMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyIcon(IntPtr hIcon);
}
