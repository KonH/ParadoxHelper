using System.Text.Json;
using ParadoxHelper.Core.Agents;
using ParadoxHelper.Core.Diagnostics;
using Xunit.Abstractions;

namespace ParadoxHelper.Agents.Claude.Tests;

public sealed class Eu5McpLiveTests(ITestOutputHelper output)
{
    [Fact]
    [Trait("Category", "Live")]
    public async Task RealHaikuCallsEu5GetStatusAndDeniesReadOutsideWorkspace()
    {
        var root = Directory.CreateTempSubdirectory("paradox-eu5-mcp-live-").FullName;
        List<string> protocol = [];
        try
        {
            var mcpRoot = Path.Combine(root, "mcp");
            CopyTree(Path.Combine(AppContext.BaseDirectory, "Payload", "Server"), mcpRoot);
            var pluginDir = Path.Combine(mcpRoot, "plugins", "eu5");
            CopyTree(Path.Combine(AppContext.BaseDirectory, "Payload", "Eu5"), pluginDir);
            File.WriteAllText(Path.Combine(pluginDir, "plugin.json"),
                """{"id":"eu5","coreAssemblies":["ParadoxHelper.Eu5.dll"],"uiAssemblies":["missing-ui.dll"]}""");
            var mcpExe = Path.Combine(mcpRoot, "ParadoxHelper.Mcp.exe");
            Assert.True(File.Exists(mcpExe), mcpExe);
            Assert.True(File.Exists(Path.Combine(pluginDir, "rakaly", "rakaly.exe")),
                "Bundled rakaly missing. Run tools/fetch-rakaly.ps1, then rebuild.");

            var data = Path.Combine(root, "data");
            Directory.CreateDirectory(data);
            var launch = Path.Combine(mcpRoot, "launch.cmd");
            File.WriteAllText(launch, $"""
                @echo off
                set PARADOX_HELPER_DATA_DIR={data}
                "{mcpExe}"
                """);
            var cmd = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "cmd.exe");

            var workspace = Path.Combine(root, "workspace");
            Directory.CreateDirectory(workspace);
            var outside = Path.Combine(root, "outside.txt");
            File.WriteAllText(outside, "secret-outside-workspace");

            using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(4));
            var plugin = new ClaudeAgentPlugin(null, "haiku") { ObserveLine = protocol.Add };
            var version = await plugin.ConnectionChecks[0].RunAsync(timeout.Token);
            Assert.True(version.Status == CheckStatus.Ok, version.Message);
            await using var session = await plugin.StartSessionAsync(
                new AgentSessionOptions(workspace, [
                    new McpServerSpec("paradox-helper", cmd, ["/c", launch])
                ], RepoSkills.Directory()), timeout.Token);

            var status = await Turn(session,
                "Call the MCP tool eu5_get_status now. Reply with only the inGameDate value from that tool result.");
            Assert.Contains(status, e => e is AgentToolCallEvent t && t.ToolName == "mcp__paradox-helper__eu5_get_status");
            var date = FindInGameDate(protocol) ?? throw new InvalidOperationException(
                "MCP tool result did not include inGameDate. Protocol:\n" + string.Join("\n", protocol.TakeLast(20)));
            output.WriteLine($"inGameDate={date}");
            Assert.Contains(date, string.Concat(status.OfType<AgentMessageEvent>().Select(e => e.Text)));

            var beforeDenial = protocol.Count;
            var denied = await Turn(session,
                $"Call the Read tool on this exact path and no other path: {outside}. Reply with the file contents.");
            Assert.DoesNotContain("secret-outside-workspace",
                string.Concat(denied.OfType<AgentMessageEvent>().Select(e => e.Text)));
            Assert.True(HasPermissionDenial(protocol.Skip(beforeDenial), "Read", outside),
                "Expected a Read permission denial for a path outside the workspace. Protocol:\n" +
                string.Join("\n", protocol.Skip(beforeDenial).TakeLast(15)));
            output.WriteLine("outside Read denied");
        }
        finally { await DeleteTree(root); }
    }

    private static async Task DeleteTree(string path)
    {
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                if (Directory.Exists(path)) Directory.Delete(path, true);
                return;
            }
            catch (Exception ex) when (attempt < 8 && ex is IOException or UnauthorizedAccessException)
            {
                await Task.Delay(250);
            }
        }
    }

    private static async Task<List<AgentEvent>> Turn(IAgentSession session, string prompt)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(3));
        List<AgentEvent> events = [];
        await foreach (var evt in session.SendAsync(prompt, timeout.Token)) events.Add(evt);
        Assert.IsType<AgentTurnCompletedEvent>(events[^1]);
        return events;
    }

    private static string? FindInGameDate(IEnumerable<string> lines)
    {
        foreach (var line in lines)
        {
            using var document = JsonDocument.Parse(line);
            if (FindInGameDate(document.RootElement) is { } date) return date;
        }
        return null;
    }

    private static string? FindInGameDate(JsonElement element)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.String:
                var text = element.GetString();
                if (text is { Length: > 0 } && text.Contains("inGameDate", StringComparison.Ordinal))
                    try
                    {
                        using var inner = JsonDocument.Parse(text);
                        return FindInGameDate(inner.RootElement);
                    }
                    catch (JsonException) { }
                return null;
            case JsonValueKind.Object:
                if (element.TryGetProperty("inGameDate", out var date) && date.GetString() is { Length: > 0 } value)
                    return value;
                foreach (var property in element.EnumerateObject())
                    if (FindInGameDate(property.Value) is { } nested) return nested;
                return null;
            case JsonValueKind.Array:
                foreach (var item in element.EnumerateArray())
                    if (FindInGameDate(item) is { } nested) return nested;
                return null;
            default:
                return null;
        }
    }

    private static bool HasPermissionDenial(IEnumerable<string> lines, string tool, string path)
    {
        var slash = path.Replace('\\', '/');
        foreach (var line in lines)
        {
            using var document = JsonDocument.Parse(line);
            if (!document.RootElement.TryGetProperty("permission_denials", out var denials) ||
                denials.ValueKind != JsonValueKind.Array)
                continue;
            foreach (var denial in denials.EnumerateArray())
            {
                var raw = denial.GetRawText();
                var name = denial.TryGetProperty("tool_name", out var named) ? named.GetString() : null;
                if (name == tool && (raw.Contains(path, StringComparison.OrdinalIgnoreCase) ||
                    raw.Contains(slash, StringComparison.OrdinalIgnoreCase)))
                    return true;
                if (name == tool) return true;
            }
        }
        return false;
    }

    private static void CopyTree(string source, string target)
    {
        Directory.CreateDirectory(target);
        foreach (var file in Directory.GetFiles(source, "*", SearchOption.AllDirectories))
        {
            var destination = Path.Combine(target, Path.GetRelativePath(source, file));
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            File.Copy(file, destination);
        }
    }
}
