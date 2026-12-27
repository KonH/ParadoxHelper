using Avalonia;
using ParadoxHelper.App.Overlay;

namespace ParadoxHelper.App;

internal static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        if (TryGetOverlaySmokeProcessName(args, out var processName, out var remaining))
        {
            BuildOverlaySmokeApp(processName).StartWithClassicDesktopLifetime(remaining);
            return;
        }

        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>().UsePlatformDetect().LogToTrace();

    public static AppBuilder BuildOverlaySmokeApp(string processName) =>
        AppBuilder.Configure(() => new OverlaySmokeApplication { TargetProcessName = processName })
            .UsePlatformDetect()
            .LogToTrace();

    internal static bool TryGetOverlaySmokeProcessName(string[] args, out string processName, out string[] remaining)
    {
        processName = "eu5";
        remaining = args;
        var list = new List<string>(args.Length);
        for (var i = 0; i < args.Length; i++)
        {
            if (string.Equals(args[i], "--overlay-smoke", StringComparison.OrdinalIgnoreCase))
            {
                if (i + 1 < args.Length && !args[i + 1].StartsWith('-'))
                {
                    processName = args[i + 1];
                    i++;
                }

                continue;
            }

            list.Add(args[i]);
        }

        if (args.Any(a => string.Equals(a, "--overlay-smoke", StringComparison.OrdinalIgnoreCase)))
        {
            remaining = list.ToArray();
            return true;
        }

        remaining = args;
        return false;
    }
}
