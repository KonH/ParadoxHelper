using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ParadoxHelper.Core;
using ParadoxHelper.Mcp;

var builder = Host.CreateApplicationBuilder(args);
builder.Logging.ClearProviders();
builder.Logging.AddConsole(options => options.LogToStandardErrorThreshold = LogLevel.Trace);
builder.Services.AddMcpServer(options => options.ServerInfo = new() { Name = "paradox-helper", Version = "1.0.0" })
    .WithStdioServerTransport()
    .AddPluginTools([AppPaths.BuiltInPluginsDirectory, AppPaths.UserPluginsDirectory], Console.Error);
await builder.Build().RunAsync();
