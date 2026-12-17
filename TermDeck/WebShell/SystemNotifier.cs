using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace TermDeck.Host.WebShell;

/// <summary>
/// 系统级通知：驻留一个托盘图标，通过 Shell_NotifyIcon 气泡（Windows 10/11 渲染为系统通知）提醒，
/// 切到其他窗口时也能看到；用户点击通知时触发 <see cref="Clicked"/>。
/// </summary>
internal sealed class SystemNotifier : IDisposable
{
    private const int WM_TRAYICON = 0x8000 + 0x101;
    private const int NIM_ADD = 0x00000000;
    private const int NIM_MODIFY = 0x00000001;
    private const int NIM_DELETE = 0x00000002;
    private const int NIF_MESSAGE = 0x00000001;
    private const int NIF_ICON = 0x00000002;
    private const int NIF_TIP = 0x00000004;
    private const int NIF_INFO = 0x00000010;
    private const int NIIF_INFO = 0x00000001;
    private const int NIIF_WARNING = 0x00000002;
    // 提示音由 NotificationSoundPlayer 按状态播放，这里关掉托盘气泡自带的系统提示音，避免叠音
    private const int NIIF_NOSOUND = 0x00000010;
    private const int NIN_BALLOONUSERCLICK = 0x0405;
    private const int IDI_APPLICATION = 32512;
    private const int HWND_MESSAGE = -3;
    private const uint TRAY_ICON_ID = 1;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct NOTIFYICONDATA
    {
        public int cbSize;
        public IntPtr hWnd;
        public uint uID;
        public uint uFlags;
        public uint uCallbackMessage;
        public IntPtr hIcon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string szTip;
        public uint dwState;
        public uint dwStateMask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
        public string szInfo;
        public uint uVersion;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)]
        public string szInfoTitle;
        public uint dwInfoFlags;
        public Guid guidItem;
        public IntPtr hBalloonIcon;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool Shell_NotifyIcon(int dwMessage, ref NOTIFYICONDATA lpData);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern uint ExtractIconEx(string lpszFile, int nIconIndex, IntPtr[]? phiconLarge, IntPtr[]? phiconSmall, uint nIcons);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr LoadIcon(IntPtr hInstance, IntPtr lpIconName);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyIcon(IntPtr hIcon);

    private readonly HwndSource _source;
    private readonly IntPtr _icon;
    private readonly bool _ownsIcon;
    private bool _trayIconAdded;
    private bool _disposed;

    /// <summary>用户点击了系统通知（在 UI 线程触发）。</summary>
    public event Action? Clicked;

    public SystemNotifier()
    {
        var parameters = new HwndSourceParameters("TermDeckNotifyWindow")
        {
            Width = 0,
            Height = 0,
            WindowStyle = 0,
            ExtendedWindowStyle = 0,
            ParentWindow = new IntPtr(HWND_MESSAGE),
        };
        _source = new HwndSource(parameters);
        _source.AddHook(WndProc);
        (_icon, _ownsIcon) = LoadAppIcon();
    }

    /// <summary>显示一条系统通知；kind 为 attention 时使用警告样式，其余使用信息样式。</summary>
    public void Show(string kind, string title, string body)
    {
        if (_disposed)
            return;

        if (!EnsureTrayIcon())
            return;

        var data = CreateData(NIF_INFO);
        data.szInfoTitle = Truncate(title, 63);
        data.szInfo = Truncate(body, 255);
        data.dwInfoFlags = (uint)(NIIF_NOSOUND
            | (string.Equals(kind, "attention", StringComparison.OrdinalIgnoreCase)
                ? NIIF_WARNING
                : NIIF_INFO));
        Shell_NotifyIcon(NIM_MODIFY, ref data);
    }

    private bool EnsureTrayIcon()
    {
        var data = CreateData(NIF_MESSAGE | NIF_ICON | NIF_TIP);
        data.uCallbackMessage = WM_TRAYICON;
        data.hIcon = _icon;
        data.szTip = "燧岚终端台";

        // 资源管理器重启后图标会丢失，先尝试更新，失败再重新添加
        if (Shell_NotifyIcon(NIM_MODIFY, ref data))
        {
            _trayIconAdded = true;
            return true;
        }
        _trayIconAdded = Shell_NotifyIcon(NIM_ADD, ref data);
        return _trayIconAdded;
    }

    private NOTIFYICONDATA CreateData(uint flags) => new()
    {
        cbSize = Marshal.SizeOf<NOTIFYICONDATA>(),
        hWnd = _source.Handle,
        uID = TRAY_ICON_ID,
        uFlags = flags,
        szTip = "",
        szInfo = "",
        szInfoTitle = "",
    };

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WM_TRAYICON && ((int)wParam & 0xFFFF) == TRAY_ICON_ID)
        {
            int trayEvent = (int)lParam & 0xFFFF;
            if (trayEvent == NIN_BALLOONUSERCLICK)
            {
                handled = true;
                Clicked?.Invoke();
            }
        }
        return IntPtr.Zero;
    }

    private static (IntPtr Icon, bool OwnsIcon) LoadAppIcon()
    {
        try
        {
            string? exe = Environment.ProcessPath;
            if (!string.IsNullOrEmpty(exe))
            {
                var small = new IntPtr[1];
                if (ExtractIconEx(exe, 0, null, small, 1) > 0 && small[0] != IntPtr.Zero)
                    return (small[0], true);
            }
        }
        catch
        {
            // 取 exe 图标失败时退回系统默认图标
        }
        return (LoadIcon(IntPtr.Zero, new IntPtr(IDI_APPLICATION)), false);
    }

    private static string Truncate(string? text, int maxLength)
    {
        string value = text ?? "";
        return value.Length <= maxLength ? value : value[..maxLength];
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        try
        {
            if (_trayIconAdded)
            {
                var data = CreateData(0);
                Shell_NotifyIcon(NIM_DELETE, ref data);
                _trayIconAdded = false;
            }
            _source.RemoveHook(WndProc);
            _source.Dispose();
            if (_ownsIcon && _icon != IntPtr.Zero)
                DestroyIcon(_icon);
        }
        catch
        {
            // 关闭阶段清理失败忽略
        }
    }
}
