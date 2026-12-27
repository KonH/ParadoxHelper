using System.Diagnostics;
using ParadoxHelper.App.Overlay.Win32;

namespace ParadoxHelper.App.Overlay;

internal static class OverlaySmokeFocus
{
    public static void TryFocusProcess(string processName)
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var normalized = ForegroundMatcher.NormalizeProcessName(processName);
        foreach (var process in Process.GetProcesses())
        {
            try
            {
                if (!ForegroundMatcher.ProcessNameMatches(process.ProcessName, normalized))
                {
                    continue;
                }

                var hwnd = process.MainWindowHandle;
                if (hwnd == IntPtr.Zero)
                {
                    continue;
                }

                Win32Native.SetForegroundWindow(hwnd);
                return;
            }
            finally
            {
                process.Dispose();
            }
        }
    }
}