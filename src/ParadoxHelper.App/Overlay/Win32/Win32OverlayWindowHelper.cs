namespace ParadoxHelper.App.Overlay.Win32;

internal static class Win32OverlayWindowHelper
{
    private static readonly uint BaseExStyle =
        Win32Native.WsExLayered
        | Win32Native.WsExNoActivate
        | Win32Native.WsExToolwindow;

    public static void ApplyBaseStyles(IntPtr hwnd)
    {
        Win32OverlayHitTestSubclass.Attach(hwnd);
        var style = (uint)Win32Native.GetWindowLongPtr(hwnd, Win32Native.GwlExstyle).ToInt64();
        style |= BaseExStyle;
        style &= ~Win32Native.WsExTransparent;
        Win32Native.SetWindowLongPtr(hwnd, Win32Native.GwlExstyle, new IntPtr(style));
        Win32Native.EnableLayeredWindow(hwnd);
        Win32Native.NotifyFrameChanged(hwnd);
        Win32Native.SetWindowPosTopMost(hwnd);
    }

    public static void SetClickThrough(IntPtr hwnd, bool clickThrough)
    {
        Win32OverlayHitTestSubclass.SetPassthrough(hwnd, clickThrough);

        var style = (uint)Win32Native.GetWindowLongPtr(hwnd, Win32Native.GwlExstyle).ToInt64();
        style |= BaseExStyle;
        style |= Win32Native.WsExLayered;
        if (clickThrough)
        {
            style |= Win32Native.WsExTransparent;
            style &= ~Win32Native.WsExNoredirectionbitmap;
        }
        else
        {
            style &= ~Win32Native.WsExTransparent;
        }

        Win32Native.SetWindowLongPtr(hwnd, Win32Native.GwlExstyle, new IntPtr(style));
        Win32Native.EnableLayeredWindow(hwnd);
        Win32Native.NotifyFrameChanged(hwnd);
    }
}