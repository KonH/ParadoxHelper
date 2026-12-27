namespace ParadoxHelper.App.Overlay;

public static class ForegroundMatcher
{
    public static bool ShouldShowOverlay(
        ForegroundInfo foreground,
        string targetProcessName,
        IntPtr overlayWindowHandle,
        bool interactiveMode)
    {
        if (interactiveMode
            && overlayWindowHandle != IntPtr.Zero
            && foreground.WindowHandle == overlayWindowHandle)
        {
            return true;
        }

        if (string.IsNullOrWhiteSpace(foreground.ProcessName))
        {
            return false;
        }

        return ProcessNameMatches(foreground.ProcessName, targetProcessName);
    }

    public static bool ProcessNameMatches(string foregroundProcessName, string targetProcessName)
    {
        return string.Equals(
            NormalizeProcessName(foregroundProcessName),
            NormalizeProcessName(targetProcessName),
            StringComparison.OrdinalIgnoreCase);
    }

    public static string NormalizeProcessName(string processName)
    {
        var name = processName.Trim();
        if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
        {
            name = name[..^4];
        }

        return name;
    }
}