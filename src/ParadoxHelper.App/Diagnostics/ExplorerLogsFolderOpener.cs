using System.Diagnostics;

namespace ParadoxHelper.App.Diagnostics;

public sealed class ExplorerLogsFolderOpener : ILogsFolderOpener
{
    public void Open(string directory)
    {
        if (!Directory.Exists(directory))
            throw new DirectoryNotFoundException($"Diagnostic logs folder was not found: {directory}");

        var start = new ProcessStartInfo
        {
            FileName = "explorer.exe",
            Arguments = $"\"{directory}\"",
            UseShellExecute = true
        };
        using var process = Process.Start(start)
            ?? throw new InvalidOperationException($"Explorer did not start for '{directory}'.");
    }
}
