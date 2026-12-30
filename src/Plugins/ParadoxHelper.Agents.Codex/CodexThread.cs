using System.Text.Json;
using ParadoxHelper.Core.Agents;

namespace ParadoxHelper.Agents.Codex;

/// <summary>Starts a restricted thread. Nothing reaches the model before every check has passed.</summary>
internal static class CodexThread
{
    public static async Task<string> StartAsync(AppServerClient client, AgentSessionOptions options, string instructions, CancellationToken cancellationToken)
    {
        var codexHome = await client.InitializeAsync(cancellationToken);
        var config = (await client.CallAsync("config/read", new { cwd = options.WorkingDirectory }, cancellationToken)).GetProperty("config");
        CodexLockdown.VerifyConfig(config);

        var servers = DisableUserServers(config);
        var own = new HashSet<string>();
        foreach (var server in options.McpServers)
        {
            // An own name keeps the user's entry for an installed ParadoxHelper from merging into this one.
            var name = $"{server.Name}-app";
            if (!own.Add(name) || !servers.TryAdd(name, new
                {
                    command = server.Command, args = server.Arguments, enabled = true, required = true, default_tools_approval_mode = "approve"
                }))
                throw new InvalidOperationException($"The Codex MCP server name {name} is reserved for ParadoxHelper. Rename that server in config.toml.");
        }

        // Only mcp_servers may be passed here: a features table would replace the start-up overrides and bring the shell back.
        var started = await client.CallAsync("thread/start", new
        {
            cwd = options.WorkingDirectory, ephemeral = true, developerInstructions = instructions, config = new { mcp_servers = servers }
        }, cancellationToken);
        CodexLockdown.VerifyThread(started, codexHome);
        var threadId = started.GetProperty("thread").GetProperty("id").GetString()!;
        var features = await client.ListAsync("experimentalFeature/list", threadId, cancellationToken);
        CodexLockdown.VerifyFeatures(features.ToDictionary(feature => feature.GetProperty("name").GetString()!, feature => feature.GetProperty("enabled").GetBoolean()));
        CodexLockdown.VerifyServers(await client.ListAsync("mcpServerStatus/list", threadId, cancellationToken), own);
        return threadId;
    }

    private static Dictionary<string, object> DisableUserServers(JsonElement config) =>
        config.TryGetProperty("mcp_servers", out var servers) && servers.ValueKind == JsonValueKind.Object
            ? servers.EnumerateObject().ToDictionary(server => server.Name, object (_) => new { enabled = false })
            : [];
}
