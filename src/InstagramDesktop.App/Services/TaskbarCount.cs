using System.Runtime.InteropServices;
using Microsoft.UI.Xaml;

namespace InstagramDesktop.App.Services;

/// <summary>
/// A number on the app's icon in the taskbar. It is an icon on top of the icon, because Windows only offers its own
/// badges to apps from the Store.
/// </summary>
public sealed class TaskbarCount
{
    // The last picture says "9+".
    private const int Most = 10;

    private readonly IntPtr _window;
    private readonly ITaskbarList3 _taskbar = (ITaskbarList3)new TaskbarList();
    private readonly uint _buttonCreated = Tray.RegisterWindowMessage("TaskbarButtonCreated");

    // Windows calls this as long as the window exists, so it must not be collected.
    private readonly Tray.SubclassProc _listen;
    private int _count;

    public TaskbarCount(Window window)
    {
        _window = WinRT.Interop.WindowNative.GetWindowHandle(window);
        _listen = Listen;
        Tray.SetWindowSubclass(_window, _listen, 2, 0);
        window.Closed += (_, _) => Tray.RemoveWindowSubclass(_window, _listen, 2);
    }

    public void Show(int count)
    {
        _count = count;
        var icon = count > 0
            ? Tray.LoadImage(IntPtr.Zero, Path.Combine(AppContext.BaseDirectory, "Assets", $"Unread{Math.Min(count, Most)}.ico"), 1, Tray.GetSystemMetrics(49), Tray.GetSystemMetrics(50), 0x10)
            : IntPtr.Zero;
        _taskbar.SetOverlayIcon(_window, icon, count > 0 ? $"{count} unread {(count == 1 ? "chat" : "chats")}" : "");

        // Windows keeps a copy.
        Tray.DestroyIcon(icon);
    }

    private IntPtr Listen(IntPtr window, uint message, IntPtr wide, IntPtr extra, nuint id, nuint data)
    {
        if (message == _buttonCreated)
        {
            // The window came back from the tray, or Explorer has restarted. The new button knows nothing.
            Show(_count);
        }

        return Tray.DefSubclassProc(window, message, wide, extra);
    }

    [ComImport]
    [Guid("56FDF344-FD6D-11D0-958A-006097C9A090")]
    private class TaskbarList;

    // Only the last one is used, but Windows counts them.
    [ComImport]
    [Guid("EA1AFB91-9E28-4B86-90E9-9E9F8A5EEFAF")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ITaskbarList3
    {
        void HrInit();

        void AddTab(IntPtr window);

        void DeleteTab(IntPtr window);

        void ActivateTab(IntPtr window);

        void SetActiveAlt(IntPtr window);

        void MarkFullscreenWindow(IntPtr window, int isFullscreen);

        void SetProgressValue(IntPtr window, ulong done, ulong all);

        void SetProgressState(IntPtr window, int state);

        void RegisterTab(IntPtr tab, IntPtr window);

        void UnregisterTab(IntPtr tab);

        void SetTabOrder(IntPtr tab, IntPtr before);

        void SetTabActive(IntPtr tab, IntPtr window, uint reserved);

        void ThumbBarAddButtons(IntPtr window, uint count, IntPtr buttons);

        void ThumbBarUpdateButtons(IntPtr window, uint count, IntPtr buttons);

        void ThumbBarSetImageList(IntPtr window, IntPtr images);

        // Without a button in the taskbar this fails, and the button asks again once it is there.
        [PreserveSig]
        int SetOverlayIcon(IntPtr window, IntPtr icon, [MarshalAs(UnmanagedType.LPWStr)] string description);
    }
}
