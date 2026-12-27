namespace ParadoxHelper.App.Overlay.Win32;

internal static class Win32OverlayWindowHelper
{
    internal static uint ProtectStyles(uint style, bool passive)
    {
        // Keep Avalonia's composition surface: clearing NOREDIRECTIONBITMAP fails with ERROR_INVALID_PARAMETER.
        style |= Win32Native.WsExLayered | Win32Native.WsExNoActivate | Win32Native.WsExToolwindow;
        return passive ? style | Win32Native.WsExTransparent : style & ~Win32Native.WsExTransparent;
    }

    public static void ApplyBaseStyles(IntPtr hwnd)
    {
        Win32OverlayHitTestSubclass.Attach(hwnd);
        Win32Native.SetWindowPosTopMost(hwnd);
    }

    public static void SetClickThrough(IntPtr hwnd, bool clickThrough)
    {
        Win32OverlayHitTestSubclass.SetPassthrough(hwnd, clickThrough);
        var style = (uint)Win32Native.GetWindowLongPtr(hwnd, Win32Native.GwlExstyle).ToInt64();
        Win32Native.SetWindowLongPtr(hwnd, Win32Native.GwlExstyle, new IntPtr(ProtectStyles(style, clickThrough)));
        Win32Native.EnableLayeredWindow(hwnd);
        Win32Native.NotifyFrameChanged(hwnd);
    }
}
