using System.Runtime.InteropServices;

namespace ParadoxHelper.App.Overlay.Win32;

internal static class Win32OverlayHitTestSubclass
{
    private const uint WmNchittest = 0x0084;
    private static readonly IntPtr HtTransparent = new(-1);
    private const uint SubclassId = 0x504850;

    private static readonly Dictionary<IntPtr, bool> Passive = new();
    private static readonly SubclassProc SubclassDelegate = SubclassProcedure;
    private static bool delegatePinned;

    public static void Attach(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero)
        {
            return;
        }

        if (!delegatePinned)
        {
            GC.KeepAlive(SubclassDelegate);
            delegatePinned = true;
        }

        if (!Passive.ContainsKey(hwnd))
        {
            SetWindowSubclass(hwnd, SubclassDelegate, SubclassId, IntPtr.Zero);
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

        return DefSubclassProc(hwnd, msg, wParam, lParam);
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