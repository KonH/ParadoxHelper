using System.Diagnostics;
using System.Text.Json;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using Xunit.Abstractions;

namespace ParadoxHelper.Mcp.Tests;

public sealed class StdioIntegrationTests(ITestOutputHelper output)
{
    [Fact, Trait("Category", "Integration")]
    public async Task RealServerLoadsEu5AndReadsLatestSaveWithSharedDiskCache()
    {
        var root = Path.Combine(Path.GetTempPath(), "ParadoxHelper.StdioTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            CopyTree(Path.Combine(AppContext.BaseDirectory, "Payload", "Server"), root);
            var plugin = Path.Combine(root, "plugins", "eu5");
            CopyTree(Path.Combine(AppContext.BaseDirectory, "Payload", "Eu5"), plugin);
            Assert.True(File.Exists(Path.Combine(plugin, "rakaly", "rakaly.exe")), "Bundled rakaly missing. Run tools/fetch-rakaly.ps1, then rebuild.");
            File.WriteAllText(Path.Combine(plugin, "plugin.json"), "{\"id\":\"eu5\",\"coreAssemblies\":[\"ParadoxHelper.Eu5.dll\"],\"uiAssemblies\":[\"missing-ui.dll\"]}");
            var data = Path.Combine(root, "data");
            using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(3));
            var transport = new StdioClientTransport(new StdioClientTransportOptions
            {
                Command = "dotnet", Arguments = [Path.Combine(root, "ParadoxHelper.Mcp.dll")],
                EnvironmentVariables = new Dictionary<string, string?> { ["PARADOX_HELPER_DATA_DIR"] = data },
                StandardErrorLines = line => output.WriteLine(line)
            });
            await using var client = await McpClient.CreateAsync(transport, cancellationToken: timeout.Token);
            Assert.Equal("paradox-helper", client.ServerInfo!.Name);
            var tools = await client.ListToolsAsync(cancellationToken: timeout.Token);
            Assert.Equal(12, tools.Count);
            Assert.Contains(tools, tool => tool.Name == "get_server_status");
            var server = await client.CallToolAsync("get_server_status", cancellationToken: timeout.Token);
            using var serverJson = Parse(server);
            Assert.Equal(0, serverJson.RootElement.GetProperty("failedPlugins").GetArrayLength());
            Assert.Equal("eu5", serverJson.RootElement.GetProperty("loadedPlugins")[0].GetProperty("id").GetString());
            var timer = Stopwatch.StartNew();
            var status = await client.CallToolAsync("eu5_get_status", cancellationToken: timeout.Token);
            var firstMs = timer.Elapsed.TotalMilliseconds;
            using var statusJson = Parse(status);
            Assert.True(statusJson.RootElement.GetProperty("rakalyPresent").GetBoolean());
            var age = statusJson.RootElement.GetProperty("dataAge");
            Assert.EndsWith(".eu5", age.GetProperty("saveName").GetString());
            Assert.False(string.IsNullOrWhiteSpace(age.GetProperty("inGameDate").GetString()));
            timer.Restart();
            var overview = await client.CallToolAsync("eu5_get_country_overview", cancellationToken: timeout.Token);
            var cachedMs = timer.Elapsed.TotalMilliseconds;
            using var overviewJson = Parse(overview);
            Assert.False(string.IsNullOrWhiteSpace(overviewJson.RootElement.GetProperty("data").GetProperty("player").GetProperty("tag").GetString()));
            Assert.Equal(age.GetProperty("saveName").GetString(), overviewJson.RootElement.GetProperty("dataAge").GetProperty("saveName").GetString());
            Assert.Single(Directory.GetFiles(Path.Combine(data, "cache", "eu5"), "*.json"));
            output.WriteLine($"First call (melt): {firstMs:F1} ms; cached call: {cachedMs:F1} ms");
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    private static JsonDocument Parse(CallToolResult result)
    {
        var text = string.Join("", result.Content.OfType<TextContentBlock>().Select(block => block.Text));
        Assert.False(result.IsError == true, text);
        return JsonDocument.Parse(text);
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

