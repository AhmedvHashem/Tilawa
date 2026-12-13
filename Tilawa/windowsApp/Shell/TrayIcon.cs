using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using TilawaWindows.Core;

namespace TilawaWindows.Shell;

/// <summary>
/// Tilawa's notification-area icon. Closing the window only hides it, as on macOS, so this icon
/// is where Tilawa opens again or quits. Its messages arrive through the main window's own loop.
/// </summary>
internal static unsafe class TrayIcon
{
    private const uint CallbackMessage = 0x8001; // WM_APP + 1
    private const uint OpenCommand = 1, QuitCommand = 2;
    private const uint NIM_ADD = 0, NIM_DELETE = 2, NIM_SETVERSION = 4;
    private const uint NIF_MESSAGE = 0x1, NIF_ICON = 0x2, NIF_TIP = 0x4, NIF_SHOWTIP = 0x80;
    private const uint NIN_SELECT = 0x400, NIN_KEYSELECT = 0x401, WM_CONTEXTMENU = 0x7B;
    private const uint TPM_RIGHTBUTTON = 0x2, TPM_NONOTIFY = 0x80, TPM_RETURNCMD = 0x100, TPM_LAYOUTRTL = 0x8000;
    private static readonly uint TaskbarCreated = RegisterWindowMessageW("TaskbarCreated");
    private static IntPtr _window, _icon;
    private static Action? _open, _quit;
    private static bool _shown;
    private static bool _subclassed;

    public static void Add(IntPtr window, string iconPath, Action open, Action quit)
    {
        _window = window;
        _open = open;
        _quit = quit;
        // IMAGE_ICON at the small-icon size (SM_CXSMICON, SM_CYSMICON), LR_LOADFROMFILE.
        _icon = LoadImageW(IntPtr.Zero, iconPath, 1, GetSystemMetrics(49), GetSystemMetrics(50), 0x10);
        _subclassed = SetWindowSubclass(window, &WindowProc, 1, 0);
        Show();
    }

    /// <summary>
    /// Removes the icon. Quit calls it, and so does every restart, which ends the process
    /// without it; Windows would otherwise keep a stale icon until the pointer passes over it.
    /// </summary>
    public static void Remove()
    {
        if (!_shown) return;
        var data = Data();
        Shell_NotifyIconW(NIM_DELETE, ref data);
        _shown = false;
    }

    /// <summary>Removes the tray icon, detaches the window subclass, and frees the icon handle on final UI teardown.</summary>
    public static void Dispose()
    {
        Remove();
        if (_subclassed && _window != IntPtr.Zero)
        {
            RemoveWindowSubclass(_window, &WindowProc, 1);
            _subclassed = false;
        }
        if (_icon != IntPtr.Zero)
        {
            DestroyIcon(_icon);
            _icon = IntPtr.Zero;
        }
        _window = IntPtr.Zero;
        _open = null;
        _quit = null;
    }

    /// <summary>Adds the icon, again after a restart fails or Explorer restarts.</summary>
    public static void Show()
    {
        if (_window == IntPtr.Zero) return;
        _shown = true;
        var data = Data();
        data.uFlags = NIF_MESSAGE | NIF_ICON | NIF_TIP | NIF_SHOWTIP;
        data.uCallbackMessage = CallbackMessage;
        data.hIcon = _icon;
        data.szTip = L.T("Tilawa");
        Shell_NotifyIconW(NIM_ADD, ref data);
        // Version 4 reports a click or Enter as one select event and gives the menu its anchor.
        data.uVersion = 4;
        Shell_NotifyIconW(NIM_SETVERSION, ref data);
    }

    private static NotifyIconData Data() => new()
    {
        cbSize = Marshal.SizeOf<NotifyIconData>(),
        hWnd = _window,
        uID = 1,
        szTip = "",
        szInfo = "",
        szInfoTitle = "",
    };

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static nint WindowProc(IntPtr window, uint message, nint wParam, nint lParam, nuint id, nuint refData)
    {
        if (message == CallbackMessage)
        {
            // An exception here would end the process unreported, like a DispatcherQueue callback.
            Diagnostics.Guard(() =>
            {
                switch ((uint)(lParam & 0xFFFF))
                {
                    case NIN_SELECT or NIN_KEYSELECT:
                        _open?.Invoke();
                        break;
                    case WM_CONTEXTMENU:
                        ShowMenu((short)(wParam & 0xFFFF), (short)((wParam >> 16) & 0xFFFF));
                        break;
                }
            });
            return 0;
        }
        // Explorer restarted and lost every icon.
        if (message == TaskbarCreated && _shown) Diagnostics.Guard(Show);
        return DefSubclassProc(window, message, wParam, lParam);
    }

    private static void ShowMenu(int x, int y)
    {
        var menu = CreatePopupMenu();
        AppendMenuW(menu, 0, OpenCommand, L.T("Open Tilawa"));
        AppendMenuW(menu, 0x800, 0, null); // MF_SEPARATOR
        AppendMenuW(menu, 0, QuitCommand, L.T("Quit Tilawa"));
        SetMenuDefaultItem(menu, OpenCommand, 0);
        // The menu closes on a click elsewhere only while its owner is the foreground window.
        SetForegroundWindow(_window);
        var flags = TPM_RETURNCMD | TPM_NONOTIFY | TPM_RIGHTBUTTON | (L.IsArabic ? TPM_LAYOUTRTL : 0);
        var command = TrackPopupMenuEx(menu, flags, x, y, _window, IntPtr.Zero);
        PostMessageW(_window, 0, 0, 0); // WM_NULL, so the next menu opens on the first click
        DestroyMenu(menu);
        if (command == OpenCommand) _open?.Invoke();
        else if (command == QuitCommand) _quit?.Invoke();
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct NotifyIconData
    {
        public int cbSize;
        public IntPtr hWnd;
        public uint uID;
        public uint uFlags;
        public uint uCallbackMessage;
        public IntPtr hIcon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string szTip;
        public uint dwState;
        public uint dwStateMask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string szInfo;
        public uint uVersion;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string szInfoTitle;
        public uint dwInfoFlags;
        public Guid guidItem;
        public IntPtr hBalloonIcon;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern bool Shell_NotifyIconW(uint message, ref NotifyIconData data);

    [DllImport("comctl32.dll")]
    private static extern bool SetWindowSubclass(IntPtr window, delegate* unmanaged[Stdcall]<IntPtr, uint, nint, nint, nuint, nuint, nint> proc, nuint id, nuint refData);

    [DllImport("comctl32.dll")]
    private static extern bool RemoveWindowSubclass(IntPtr window, delegate* unmanaged[Stdcall]<IntPtr, uint, nint, nint, nuint, nuint, nint> proc, nuint id);

    [DllImport("comctl32.dll")]
    private static extern nint DefSubclassProc(IntPtr window, uint message, nint wParam, nint lParam);

    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(IntPtr icon);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern uint RegisterWindowMessageW(string name);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr LoadImageW(IntPtr instance, string name, uint type, int width, int height, uint flags);

    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int index);

    [DllImport("user32.dll")]
    private static extern IntPtr CreatePopupMenu();

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool AppendMenuW(IntPtr menu, uint flags, nuint id, string? text);

    [DllImport("user32.dll")]
    private static extern bool SetMenuDefaultItem(IntPtr menu, uint item, uint byPosition);

    [DllImport("user32.dll")]
    private static extern int TrackPopupMenuEx(IntPtr menu, uint flags, int x, int y, IntPtr window, IntPtr parameters);

    [DllImport("user32.dll")]
    private static extern bool DestroyMenu(IntPtr menu);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr window);

    [DllImport("user32.dll")]
    private static extern bool PostMessageW(IntPtr window, uint message, nint wParam, nint lParam);
}
