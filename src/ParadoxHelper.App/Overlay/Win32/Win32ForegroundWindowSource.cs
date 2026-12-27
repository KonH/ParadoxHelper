using System.Diagnostics;

namespace ParadoxHelper.App.Overlay.Win32;

internal sealed class Win32ForegroundWindowSource : IForegroundWindowSource
{
    public ForegroundInfo GetForeground()
    {
        var hwnd = Win32Native.GetForegroundWindow();
        if (hwnd == IntPtr.Zero)
        {
            return new ForegroundInfo(IntPtr.Zero, null);
        }

        Win32Native.GetWindowThreadProcessId(hwnd, out var pid);
        if (pid == 0)
        {
            return new ForegroundInfo(hwnd, null);
        }

        try
        {
            using var process = Process.GetProcessById((int)pid);
            return new ForegroundInfo(hwnd, process.ProcessName);
        }
        catch
        {
            return new ForegroundInfo(hwnd, null);
        }
    }
}