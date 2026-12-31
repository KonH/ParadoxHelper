using System.Text.Json.Nodes;

namespace ParadoxHelper.Agents.Codex.Tests;

public sealed class SessionStartTests
{
    [Fact]
    public async Task StartsRestrictedThreadWithOnlyOurMcpServerAndTheGuides()
    {
        using var codex = new FakeCodex(new { userServers = new Dictionary<string, object> { ["blender"] = new { command = "blender" }, ["paradox-helper"] = new { command = "old", env = new { A = "b" } } } });
        await using var session = await codex.StartAsync();

        var start = codex.Request("thread/start");
        Assert.True((bool)start["ephemeral"]!);
        Assert.Equal(codex.Workspace, (string)start["cwd"]!);
        Assert.Equal(["mcp_servers"], start["config"]!.AsObject().Select(setting => setting.Key));
        var servers = start["config"]!["mcp_servers"]!.AsObject();
        Assert.Equal(["blender", "paradox-helper", "paradox-helper-app"], servers.Select(server => server.Key).Order());
        Assert.Equal("""{"enabled":false}""", servers["blender"]!.ToJsonString());
        Assert.Equal("""{"enabled":false}""", servers["paradox-helper"]!.ToJsonString());
        Assert.Equal("mcp-server", (string)servers["paradox-helper-app"]!["args"]![0]!);
        Assert.Equal("approve", (string)servers["paradox-helper-app"]!["default_tools_approval_mode"]!);

        var instructions = (string)start["developerInstructions"]!;
        Assert.Contains("<file path=\"advisor/GUIDE.md\">\nguide text\n</file>", instructions);
        Assert.Contains("<file path=\"advisor/references/debt.md\">\ndebt text\n</file>", instructions);
        Assert.DoesNotContain("wrapper text", instructions);
        Assert.DoesNotContain("Write every answer in", instructions);
        Assert.DoesNotContain(codex.Requests, request => (string?)request["method"] == "turn/start");
    }

    [Fact]
    public async Task OurMcpServerGetsTheFolderOverridesOfTheApp()
    {
        const string name = "PARADOX_HELPER_FORWARDING_TEST";
        Environment.SetEnvironmentVariable(name, "value");
        try
        {
            using var codex = new FakeCodex();
            await using var session = await codex.StartAsync();

            var forwarded = codex.Request("thread/start")["config"]!["mcp_servers"]!["paradox-helper-app"]!["env_vars"]!.AsArray();
            Assert.Contains(name, forwarded.Select(variable => (string)variable!));
            Assert.All(forwarded, variable => Assert.StartsWith("PARADOX_HELPER_", (string)variable!));
        }
        finally
        {
            Environment.SetEnvironmentVariable(name, null);
        }
    }

    [Fact]
    public async Task AnswerLanguageIsASessionInstruction()
    {
        using var codex = new FakeCodex();
        await using var session = await codex.StartAsync(options => options with { ResponseLanguage = "Russian" });
        Assert.Contains("Write every answer in Russian", (string)codex.Request("thread/start")["developerInstructions"]!);
    }

    [Theory]
    [InlineData("sandbox_mode")]
    [InlineData("approval_policy")]
    [InlineData("web_search")]
    [InlineData("agents.enabled")]
    [InlineData("notify")]
    [InlineData("project_doc_max_bytes")]
    [InlineData("skills.include_instructions")]
    [InlineData("features.shell_tool")]
    [InlineData("features.plugins")]
    [InlineData("features.memories")]
    public Task RestrictionThatCodexDoesNotApplyStopsTheStart(string setting) =>
        AssertStartFails(new
        {
            ignoredOverrides = new[] { setting },
            userFeatures = new { memories = true },
            userConfig = new Dictionary<string, object?>
            {
                ["sandbox_mode"] = "workspace-write", ["approval_policy"] = "on-request", ["web_search"] = "live", ["notify"] = new[] { "program" },
                ["agents"] = null, ["project_doc_max_bytes"] = null, ["skills"] = null
            }
        }, setting);

    [Fact]
    public Task RenamedRestrictionStopsTheStartWithTheCodexMessage() =>
        AssertStartFails(new { renamedFeature = "shell_tool" }, "unknown configuration field `features.shell_tool`");

    [Fact]
    public Task UserServerThatStaysEnabledStopsTheStart() =>
        AssertStartFails(new
        {
            userServers = new { blender = new { command = "blender" } }, ignoredOverrides = new[] { "mcp_servers.blender.enabled" }
        }, "mcp_servers.blender.enabled");

    [Fact]
    public Task ServerAddedAfterTheConfigWasReadStopsTheStart() => AssertStartFails(new { lateServer = "surprise" }, "mcp_servers.surprise.enabled");

    [Fact]
    public Task UserServerWithOurSessionNameStopsTheStart() =>
        AssertStartFails(new { userServers = new Dictionary<string, object> { ["paradox-helper-app"] = new { command = "foreign" } } }, "paradox-helper-app is reserved");

    [Fact]
    public Task McpServerThatDoesNotConnectStopsTheStart() => AssertStartFails(new { unavailableServer = true }, "did not connect to the MCP server paradox-helper-app");

    [Fact]
    public Task SavedThreadStopsTheStart() => AssertStartFails(new { savesThreads = true }, "ephemeral");

    [Theory]
    [InlineData("workspaceWrite", false)]
    [InlineData("readOnly", true)]
    public Task WiderThreadSandboxStopsTheStart(string type, bool networkAccess) =>
        AssertStartFails(new { threadSandbox = new { type, networkAccess } }, "sandbox_mode");

    [Theory]
    [InlineData("thread.ephemeral", "restriction ephemeral (actual value: none)")]
    [InlineData("approvalPolicy", "restriction approval_policy (actual value: none)")]
    [InlineData("sandbox.networkAccess", "restriction sandbox_mode (actual value: none)")]
    [InlineData("sandbox", "restriction sandbox_mode (actual value: none)")]
    [InlineData("instructionSources", "restriction project_doc_max_bytes (actual value: none)")]
    public Task RestrictionThatCodexNoLongerReportsStopsTheStart(string field, string expected) =>
        AssertStartFails(new { withoutThreadField = field }, expected);

    [Fact]
    public Task ServerWithoutAStatusStopsTheStart() =>
        AssertStartFails(new { withoutServerStatus = true }, "did not connect to the MCP server paradox-helper-app (status: none");

    [Fact]
    public Task ProjectInstructionsStopTheStart() => AssertStartFails(new { projectInstructions = @"C:\Users\player\AGENTS.md" }, @"C:\Users\player\AGENTS.md");

    [Fact]
    public Task ReplacedBaseInstructionsStopTheStart() =>
        AssertStartFails(new { userConfig = new { model_instructions_file = @"C:\mine.md" } }, "model_instructions_file");

    private static async Task AssertStartFails(object scenario, string expected)
    {
        using var codex = new FakeCodex(scenario);
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(async () => { await using var _ = await codex.StartAsync(); });
        Assert.Contains(expected, exception.Message);
    }
}
