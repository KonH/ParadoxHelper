using Avalonia;
using ParadoxHelper.App.Overlay;
using ParadoxHelper.Core;

namespace ParadoxHelper.App;

internal static class Program
{
    /// <summary>First argument that runs the MCP server over stdio instead of the window.</summary>
    internal const string McpArgument = "mcp";

    [STAThread]
    public static int Main(string[] args)
    {
        // Before the diagnostic log: an agent starting the server must not rotate the log of a running window.
        if (args is [McpArgument, .. var serverArgs])
        {
            ParadoxHelper.Mcp.McpStdioServer.RunAsync(serverArgs).GetAwaiter().GetResult();
            return 0;
        }

        if (StartLog() is not { } log)
            return 1;

        AppDomain.CurrentDomain.UnhandledException += (_, eventArgs) =>
        {
            try { log.Write($"Unhandled exception: {eventArgs.ExceptionObject}"); }
            catch (Exception writeException) { Console.Error.WriteLine(writeException.Message); }
        };

        try
        {
            if (TryGetOverlaySmokeProcessName(args, out var processName, out var remaining))
            {
                return BuildOverlaySmokeApp(processName).StartWithClassicDesktopLifetime(remaining);
            }

            return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        }
        catch (Exception exception)
        {
            log.Write($"Fatal startup error: {exception}");
            throw;
        }
        finally
        {
            log.Dispose();
        }
    }

    private static DiagnosticLog? StartLog()
    {
        try
        {
            var log = DiagnosticLog.Start();
            log.Write($"ParadoxHelper {ProjectVersion.Current} starting. Data directory: {AppPaths.DataDirectory}");
            return log;
        }
        catch (Exception exception)
        {
            StartupErrorDialog.Show($"ParadoxHelper could not start diagnostic logging: {exception.Message}");
            return null;
        }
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
