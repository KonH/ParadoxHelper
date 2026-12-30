using System.Runtime.InteropServices;

namespace ParadoxHelper.App;

/// <summary>Reports a startup error without Avalonia, which is not running yet.</summary>
internal static class StartupErrorDialog
{
    private const uint IconError = 0x10;

    public static void Show(string message)
    {
        Console.Error.WriteLine(message);
        if (OperatingSystem.IsWindows())
            MessageBoxW(0, message, "ParadoxHelper", IconError);
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int MessageBoxW(nint owner, string text, string caption, uint type);
}
