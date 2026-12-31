using System.ComponentModel;
using System.Reflection;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Server;
using ParadoxHelper.Core;
using ParadoxHelper.Core.Plugins;

namespace ParadoxHelper.Mcp;

public sealed record ServerPlugin(string Id, string DisplayName, string Directory);
public sealed record ServerPluginFailure(string Directory, string Error);

public sealed class ServerStatus
{
    public List<ServerPlugin> LoadedPlugins { get; } = [];
    public List<ServerPluginFailure> FailedPlugins { get; } = [];
}

public static class PluginRegistration
{
    public static IMcpServerBuilder AddPluginTools(this IMcpServerBuilder builder,
        IEnumerable<string> roots, TextWriter errors)
    {
        var status = new ServerStatus();
        builder.Services.AddSingleton(status);
        var owners = typeof(ServerTools).GetMethods().Select(method => method.GetCustomAttribute<McpServerToolAttribute>()?.Name)
            .OfType<string>().ToDictionary(name => name, _ => "the MCP host", StringComparer.Ordinal);
        var parents = new Dictionary<string, IReadOnlyList<IGamePlugin>>(StringComparer.OrdinalIgnoreCase);
        foreach (var result in PluginLoader.Load(roots, loadUiAssemblies: false))
        {
            try
            {
                if (result is FailedPlugin failed)
                    throw new InvalidOperationException(failed.ErrorMessage, failed.Exception);
                var loaded = (LoadedPlugin)result;
                if (loaded.Manifest.Extends is { } parent)
                {
                    loaded.AttachTo(parents.GetValueOrDefault(parent) ?? []);
                    status.LoadedPlugins.Add(new(loaded.Manifest.Id, loaded.Manifest.Id, loaded.Directory));
                    continue;
                }
                var plugins = loaded.CreateInstances<IGamePlugin>();
                var types = loaded.Assemblies.SelectMany(assembly => assembly.GetTypes())
                    .Where(type => type.GetCustomAttribute<McpServerToolTypeAttribute>() is not null).ToArray();
                var names = types.SelectMany(type => type.GetMethods())
                    .Where(method => method.GetCustomAttribute<McpServerToolAttribute>() is not null)
                    .Select(method => method.GetCustomAttribute<McpServerToolAttribute>()!.Name ?? method.Name).ToArray();
                var conflicts = names.GroupBy(name => name, StringComparer.Ordinal)
                    .Where(group => group.Count() > 1 || owners.ContainsKey(group.Key))
                    .Select(group => owners.TryGetValue(group.Key, out var owner)
                        ? $"'{group.Key}' (already registered by {owner})"
                        : $"'{group.Key}' (declared more than once in the plugin)").ToArray();
                if (conflicts.Length > 0)
                    throw new InvalidOperationException($"Plugin '{loaded.Manifest.Id}' has duplicate MCP tool names: {string.Join(", ", conflicts)}.");
                var staged = new ServiceCollection();
                new ToolRegistrationBuilder(staged).WithTools((IEnumerable<Type>)types);
                foreach (var descriptor in staged)
                    builder.Services.Add(descriptor);
                foreach (var plugin in plugins)
                    builder.Services.AddSingleton(plugin.GetType(), plugin);
                foreach (var name in names)
                    owners[name] = $"plugin '{loaded.Manifest.Id}'";
                parents[loaded.Manifest.Id] = plugins;
                status.LoadedPlugins.Add(new(loaded.Manifest.Id, plugins.FirstOrDefault()?.DisplayName ?? loaded.Manifest.Id, loaded.Directory));
            }
            catch (Exception exception)
            {
                var failure = new ServerPluginFailure(result.Directory, exception.Message);
                status.FailedPlugins.Add(failure);
                errors.WriteLine($"Plugin load failed [{failure.Directory}]: {failure.Error}");
            }
        }
        return builder.WithTools<ServerTools>();
    }

    private sealed class ToolRegistrationBuilder(IServiceCollection services) : IMcpServerBuilder
    {
        public IServiceCollection Services => services;
    }
}

[McpServerToolType]
public sealed class ServerTools(ServerStatus status)
{
    [McpServerTool(Name = "get_server_status"), Description("List loaded game plugins and plugin failures with errors. Use to diagnose missing game tools.")]
    public string GetServerStatus() => JsonSerializer.Serialize(status, new JsonSerializerOptions(JsonSerializerDefaults.Web));
}

