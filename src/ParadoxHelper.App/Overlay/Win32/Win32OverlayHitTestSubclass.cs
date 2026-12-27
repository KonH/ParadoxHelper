using System.Runtime.InteropServices;

namespace ParadoxHelper.App.Overlay.Win32;

internal static class Win32OverlayHitTestSubclass
{
    private const uint WmStyleChanging = 0x007C;
    private const uint WmStyleChanged = 0x007D;
    private const uint WmNchittest = 0x0084;
    private static readonly IntPtr HtTransparent = new(-1);
    private const uint SubclassId = 0x504850;

    private static readonly Dictionary<IntPtr, bool> Passive = new();
    private static readonly SubclassProc SubclassDelegate = SubclassProcedure;

    public static void Attach(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero)
        {
            return;
        }

        if (!Passive.ContainsKey(hwnd))
        {
            if (!SetWindowSubclass(hwnd, SubclassDelegate, SubclassId, IntPtr.Zero))
            {
                throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error(), "Cannot protect overlay styles.");
            }
            Passive[hwnd] = false;
        }
    }

    public static void Detach(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero)
        {
            return;
        }

        RemoveWindowSubclass(hwnd, SubclassDelegate, SubclassId);
        Passive.Remove(hwnd);
    }

    public static void SetPassthrough(IntPtr hwnd, bool clickThrough)
    {
        Attach(hwnd);
        Passive[hwnd] = clickThrough;
    }

    private static IntPtr SubclassProcedure(
        IntPtr hwnd,
        uint msg,
        IntPtr wParam,
        IntPtr lParam,
        UIntPtr subclassId,
        IntPtr referenceData)
    {
        if (msg == WmNchittest && Passive.TryGetValue(hwnd, out var passthrough) && passthrough)
        {
            return HtTransparent;
        }

        if (msg == WmStyleChanging && unchecked((int)wParam.ToInt64()) == Win32Native.GwlExstyle)
        {
            var styles = Marshal.PtrToStructure<StyleStruct>(lParam);
            styles.New = Win32OverlayWindowHelper.ProtectStyles(styles.New, Passive[hwnd]);
            Marshal.StructureToPtr(styles, lParam, false);
            return IntPtr.Zero;
        }
        else if (msg == WmStyleChanged && unchecked((int)wParam.ToInt64()) == Win32Native.GwlExstyle)
        {
            Win32Native.EnableLayeredWindow(hwnd);
        }

        return DefSubclassProc(hwnd, msg, wParam, lParam);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct StyleStruct
    {
        public uint Old;
        public uint New;
    }

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate IntPtr SubclassProc(
        IntPtr hWnd,
        uint uMsg,
        IntPtr wParam,
        IntPtr lParam,
        UIntPtr uIdSubclass,
        IntPtr dwRefData);

    [DllImport("comctl32.dll", SetLastError = true)]
    private static extern bool SetWindowSubclass(
        IntPtr hWnd,
        SubclassProc pfnSubclass,
        uint uIdSubclass,
        IntPtr dwRefData);

    [DllImport("comctl32.dll", SetLastError = true)]
    private static extern bool RemoveWindowSubclass(
        IntPtr hWnd,
        SubclassProc pfnSubclass,
        uint uIdSubclass);

    [DllImport("comctl32.dll")]
    private static extern IntPtr DefSubclassProc(IntPtr hWnd, uint uMsg, IntPtr wParam, IntPtr lParam);
}
