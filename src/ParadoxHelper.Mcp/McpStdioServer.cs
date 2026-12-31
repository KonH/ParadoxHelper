using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ParadoxHelper.Core;

namespace ParadoxHelper.Mcp;

/// <summary>The <c>paradox-helper</c> MCP server over stdio.</summary>
public static class McpStdioServer
{
    public static async Task RunAsync(string[] args)
    {
        var builder = Host.CreateApplicationBuilder(args);
        builder.Logging.ClearProviders();
        builder.Logging.AddConsole(options => options.LogToStandardErrorThreshold = LogLevel.Trace);
        // Agents started in a clone approve every tool of this server without asking, so it takes no plugins of the user.
        string[] pluginDirectories = args.Contains("--shipped-plugins-only")
            ? [AppPaths.BuiltInPluginsDirectory]
            : [AppPaths.BuiltInPluginsDirectory, AppPaths.UserPluginsDirectory];
        builder.Services.AddMcpServer(options => options.ServerInfo = new() { Name = "paradox-helper", Version = "1.0.0" })
            .WithStdioServerTransport()
            .AddPluginTools(pluginDirectories, Console.Error);
        await builder.Build().RunAsync();
    }
}
