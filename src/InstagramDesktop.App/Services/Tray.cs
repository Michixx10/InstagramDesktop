using System.Runtime.InteropServices;

namespace InstagramDesktop.App.Services;

/// <summary>The app's icon by the clock. It is the way back to a window that was closed while the app keeps running.</summary>
public sealed class Tray : IDisposable
{
    private const uint Clicked = 0x8001;
    private const uint OpenItem = 1;
    private const uint QuitItem = 2;

    private readonly IntPtr _window;
    private readonly Action _open;
    private readonly Action _quit;

    // Windows calls this as long as the window exists, so it must not be collected.
    private readonly SubclassProc _listen;
    private readonly uint _taskbarCreated = RegisterWindowMessage("TaskbarCreated");
    private IconData _icon;

    public Tray(IntPtr window, string iconFile, Action open, Action quit)
    {
        (_window, _open, _quit) = (window, open, quit);
        _icon = new IconData
        {
            Size = Marshal.SizeOf<IconData>(),
            Window = window,
            Id = 1,

            // A message, an icon, a text, and that the text is shown.
            Flags = 0x1 | 0x2 | 0x4 | 0x80,
            CallbackMessage = Clicked,
            Icon = LoadImage(IntPtr.Zero, iconFile, 1, GetSystemMetrics(49), GetSystemMetrics(50), 0x10),
            Tip = "Instagram Desktop",
            Version = 4,
        };
        _listen = Listen;
        SetWindowSubclass(window, _listen, 1, 0);
        Add();
    }

    public void Dispose()
    {
        Shell_NotifyIcon(2, ref _icon);
        RemoveWindowSubclass(_window, _listen, 1);
        DestroyIcon(_icon.Icon);
    }

    private void Add()
    {
        Shell_NotifyIcon(0, ref _icon);
        Shell_NotifyIcon(4, ref _icon);
    }

    private IntPtr Listen(IntPtr window, uint message, IntPtr wide, IntPtr extra, nuint id, nuint data)
    {
        if (message == _taskbarCreated)
        {
            // Explorer has restarted and forgot every icon.
            Add();
        }
        else if (message == Clicked)
        {
            switch ((uint)(extra.ToInt64() & 0xFFFF))
            {
                // A click, or Enter while the icon has the focus.
                case 0x400 or 0x401:
                    _open();
                    break;
                case 0x7B:
                    ShowMenu((short)(wide.ToInt64() & 0xFFFF), (short)((wide.ToInt64() >> 16) & 0xFFFF));
                    break;
            }

            return IntPtr.Zero;
        }

        return DefSubclassProc(window, message, wide, extra);
    }

    private void ShowMenu(int x, int y)
    {
        var menu = CreatePopupMenu();
        AppendMenu(menu, 0, OpenItem, "Open Instagram");
        AppendMenu(menu, 0, QuitItem, "Quit");
        SetMenuDefaultItem(menu, OpenItem, 0);

        // Without this, the menu would stay when the user clicks somewhere else.
        SetForegroundWindow(_window);
        var chosen = TrackPopupMenuEx(menu, 0x100 | 0x2, x, y, _window, IntPtr.Zero);
        DestroyMenu(menu);
        if (chosen == OpenItem)
        {
            _open();
        }
        else if (chosen == QuitItem)
        {
            _quit();
        }
    }

    internal delegate IntPtr SubclassProc(IntPtr window, uint message, IntPtr wide, IntPtr extra, nuint id, nuint data);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct IconData
    {
        public int Size;
        public IntPtr Window;
        public uint Id;
        public uint Flags;
        public uint CallbackMessage;
        public IntPtr Icon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string Tip;
        public uint State;
        public uint StateMask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
        public string Info;
        public uint Version;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)]
        public string InfoTitle;
        public uint InfoFlags;
        public Guid Item;
        public IntPtr BalloonIcon;
    }

    [DllImport("shell32.dll", EntryPoint = "Shell_NotifyIconW", CharSet = CharSet.Unicode)]
    private static extern bool Shell_NotifyIcon(uint message, ref IconData icon);

    [DllImport("comctl32.dll")]
    internal static extern bool SetWindowSubclass(IntPtr window, SubclassProc callback, nuint id, nuint data);

    [DllImport("comctl32.dll")]
    internal static extern bool RemoveWindowSubclass(IntPtr window, SubclassProc callback, nuint id);

    [DllImport("comctl32.dll")]
    internal static extern IntPtr DefSubclassProc(IntPtr window, uint message, IntPtr wide, IntPtr extra);

    [DllImport("user32.dll", EntryPoint = "RegisterWindowMessageW", CharSet = CharSet.Unicode)]
    internal static extern uint RegisterWindowMessage(string name);

    [DllImport("user32.dll", EntryPoint = "LoadImageW", CharSet = CharSet.Unicode)]
    internal static extern IntPtr LoadImage(IntPtr module, string file, uint type, int width, int height, uint flags);

    [DllImport("user32.dll")]
    internal static extern int GetSystemMetrics(int index);

    [DllImport("user32.dll")]
    internal static extern bool DestroyIcon(IntPtr icon);

    [DllImport("user32.dll")]
    private static extern IntPtr CreatePopupMenu();

    [DllImport("user32.dll", EntryPoint = "AppendMenuW", CharSet = CharSet.Unicode)]
    private static extern bool AppendMenu(IntPtr menu, uint flags, nuint id, string text);

    [DllImport("user32.dll")]
    private static extern bool SetMenuDefaultItem(IntPtr menu, uint item, uint isPosition);

    [DllImport("user32.dll")]
    private static extern uint TrackPopupMenuEx(IntPtr menu, uint flags, int x, int y, IntPtr window, IntPtr limits);

    [DllImport("user32.dll")]
    private static extern bool DestroyMenu(IntPtr menu);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr window);
}
