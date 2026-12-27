using System.Runtime.Loader;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Server;
using ParadoxHelper.Core;

namespace ParadoxHelper.Mcp.Tests;

public sealed class PluginRegistrationTests
{
    private readonly string root = Path.Combine(AppContext.BaseDirectory, "RegistrationPlugins", Guid.NewGuid().ToString("N"));

    [Fact]
    public void RegistersRealConcretePluginAndReportsConstructorAndLoadFailures()
    {
        CreatePlugin("good", "Game", "GamePlugin.dll");
        CreatePlugin("broken", "Faulty", "FaultyPlugin.dll");
        var missing = Path.Combine(root, "missing");
        Directory.CreateDirectory(missing);
        File.WriteAllText(Path.Combine(missing, "plugin.json"), "{\"id\":\"missing\",\"coreAssemblies\":[\"absent.dll\"],\"uiAssemblies\":[]}");
        var services = new ServiceCollection();
        using var errors = new StringWriter();
        services.AddLogging();
        services.AddMcpServer().AddPluginTools([root], errors);
        using var provider = services.BuildServiceProvider();
        var status = provider.GetRequiredService<ServerStatus>();
        Assert.Single(status.LoadedPlugins);
        Assert.Equal(2, status.FailedPlugins.Count);
        var descriptor = Assert.Single(services, service => typeof(IGamePlugin).IsAssignableFrom(service.ServiceType));
        var plugin = Assert.IsAssignableFrom<IGamePlugin>(provider.GetRequiredService(descriptor.ServiceType));
        Assert.Equal("test-game", plugin.Id);
        Assert.Same(plugin, descriptor.ImplementationInstance);
        Assert.DoesNotContain(AssemblyLoadContext.GetLoadContext(plugin.GetType().Assembly)!.Assemblies,
            assembly => assembly.GetName().Name == "UiPlugin");
        Assert.Contains("broken", errors.ToString());
        Assert.Contains("absent.dll", errors.ToString());
        using var json = JsonDocument.Parse(new ServerTools(status).GetServerStatus());
        Assert.Equal(2, json.RootElement.GetProperty("failedPlugins").GetArrayLength());
        Assert.Contains("get_server_status", provider.GetServices<McpServerTool>().Select(tool => tool.ProtocolTool.Name));
        foreach (var manifest in Directory.GetFiles(root, "plugin.json", SearchOption.AllDirectories))
            File.Delete(manifest);
    }

    private void CreatePlugin(string id, string payload, string assembly)
    {
        var directory = Path.Combine(root, id);
        Directory.CreateDirectory(directory);
        foreach (var file in Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "Payload", payload)))
            File.Copy(file, Path.Combine(directory, Path.GetFileName(file)));
        File.WriteAllText(Path.Combine(directory, "plugin.json"), JsonSerializer.Serialize(new
        {
            id, coreAssemblies = new[] { assembly }, uiAssemblies = new[] { "missing-ui.dll" }
        }));
    }

}
