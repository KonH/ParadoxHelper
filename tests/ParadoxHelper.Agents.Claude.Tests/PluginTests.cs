using System.Text.Json;
using ParadoxHelper.Core.Agents;

namespace ParadoxHelper.Agents.Claude.Tests;

public sealed class PluginTests : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("paradox-claude-tests-").FullName;
    private string Source => Path.Combine(root, "source");
    private string Destination => Path.Combine(root, "destination");

    private void Write(string relative, string text)
    {
        var path = Path.Combine(Source, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }

    private void Skills()
    {
        Write("shared/advisor/GUIDE.md", "guide");
        Write("agents/claude/advisor/SKILL.md", "wrapper");
    }

    [Fact]
    public void CompositionMergesAndReplacesStaleFilesAndRemovedSkills()
    {
        Skills();
        Write("shared/advisor/references/data.md", "reference");
        Write("shared/obsolete/GUIDE.md", "old");
        SkillComposer.Compose(Source, Destination);
        Assert.Equal("guide", File.ReadAllText(Path.Combine(Destination, "advisor/GUIDE.md")));
        Assert.Equal("wrapper", File.ReadAllText(Path.Combine(Destination, "advisor/SKILL.md")));
        Assert.Equal("reference", File.ReadAllText(Path.Combine(Destination, "advisor/references/data.md")));
        File.Delete(Path.Combine(Source, "shared/advisor/references/data.md"));
        Directory.Delete(Path.Combine(Source, "shared/obsolete"), true);
        Directory.CreateDirectory(Path.Combine(Destination, "unrelated"));
        SkillComposer.Compose(Source, Destination);
        Assert.False(File.Exists(Path.Combine(Destination, "advisor/references/data.md")));
        Assert.False(Directory.Exists(Path.Combine(Destination, "obsolete")));
        SkillComposer.Remove(Destination);
        Assert.False(Directory.Exists(Path.Combine(Destination, "advisor")));
        Assert.True(Directory.Exists(Path.Combine(Destination, "unrelated")));
    }

    [Fact]
    public void CompositionConflictDoesNotChangeDestination()
    {
        Skills();
        SkillComposer.Compose(Source, Destination);
        Write("agents/claude/advisor/GUIDE.md", "conflict");
        var before = File.ReadAllText(Path.Combine(Destination, "advisor/GUIDE.md"));
        Assert.Contains("conflict", Assert.Throws<InvalidOperationException>(() => SkillComposer.Validate(Source, Destination)).Message);
        Assert.Equal(before, File.ReadAllText(Path.Combine(Destination, "advisor/GUIDE.md")));
        Assert.Contains("conflict", Assert.Throws<InvalidOperationException>(() => SkillComposer.Compose(Source, Destination)).Message);
        Assert.Equal("guide", File.ReadAllText(Path.Combine(Destination, "advisor/GUIDE.md")));
    }

    [Fact]
    public void MissingSkillsFailLoudly() =>
        Assert.Throws<DirectoryNotFoundException>(() => SkillComposer.Compose(Source, Destination));

    [Fact]
    public void CompositionNeverReplacesForeignFolderEvenIfAnotherSkillIsOwned()
    {
        Write("shared/owned/GUIDE.md", "owned");
        Directory.CreateDirectory(Path.Combine(Source, "agents/claude"));
        SkillComposer.Compose(Source, Destination);
        Skills();
        var foreign = Path.Combine(Destination, "advisor");
        Directory.CreateDirectory(foreign);
        File.WriteAllText(Path.Combine(foreign, "personal.md"), "keep me");
        var manifest = File.ReadAllText(Path.Combine(Destination, ".paradox-helper-skills.json"));
        Assert.Throws<InvalidOperationException>(() => SkillComposer.Validate(Source, Destination));
        var error = Assert.Throws<InvalidOperationException>(() => SkillComposer.Compose(Source, Destination));
        Assert.Contains(foreign, error.Message);
        Assert.Equal("keep me", File.ReadAllText(Path.Combine(foreign, "personal.md")));
        Assert.Equal("owned", File.ReadAllText(Path.Combine(Destination, "owned/GUIDE.md")));
        Assert.Equal(manifest, File.ReadAllText(Path.Combine(Destination, ".paradox-helper-skills.json")));
        SkillComposer.Remove(Destination);
        Assert.False(Directory.Exists(Path.Combine(Destination, "owned")));
        Assert.Equal("keep me", File.ReadAllText(Path.Combine(foreign, "personal.md")));
    }

    [Fact]
    public void ManifestCannotEscapeDestination()
    {
        Directory.CreateDirectory(Destination);
        File.WriteAllText(Path.Combine(Destination, ".paradox-helper-skills.json"), "[\"../outside\"]");
        Assert.Throws<InvalidDataException>(() => SkillComposer.Remove(Destination));
    }

    [Fact]
    public void McpConfigPreservesNamesCommandsAndArguments()
    {
        using var config = JsonDocument.Parse(ClaudeCommands.McpConfig([
            new McpServerSpec("paradox-helper", @"C:\Program Files\ParadoxHelper\Mcp.exe", ["--path", @"C:\save folder"])
        ]));
        var server = config.RootElement.GetProperty("mcpServers").GetProperty("paradox-helper");
        Assert.Equal("stdio", server.GetProperty("type").GetString());
        Assert.Equal(@"C:\Program Files\ParadoxHelper\Mcp.exe", server.GetProperty("command").GetString());
        Assert.Equal(@"C:\save folder", server.GetProperty("args")[1].GetString());
        Assert.Throws<ArgumentException>(() => ClaudeCommands.McpConfig([
            new McpServerSpec("duplicate", "a", []), new McpServerSpec("duplicate", "b", [])
        ]));
    }

    [Fact]
    public void CommandsUseSeparateArgumentsAndRestrictedTools()
    {
        var executable = @"C:\Program Files\ParadoxHelper\Mcp.exe";
        Assert.Equal(["mcp", "add", "--scope", "user", "paradox-helper", "--", executable], ClaudeCommands.InstallArguments(executable));
        Assert.Equal(["mcp", "remove", "--scope", "user", "paradox-helper"], ClaudeCommands.UninstallArguments);
        Assert.Equal(["mcp", "get", "paradox-helper"], ClaudeCommands.GetArguments);
        var args = ClaudeCommands.SessionArguments("config path.json", root, "haiku");
        var info = ClaudeCommands.Create("claude.exe", args, root);
        Assert.Equal(root, info.WorkingDirectory);
        Assert.Equal(args, info.ArgumentList);
        Assert.Contains("--strict-mcp-config", args);
        Assert.Contains("mcp__paradox-helper", args);
        Assert.Contains("Read,Glob,Grep,Skill", args);
        Assert.Equal(ClaudeCommands.FileToolAllowRule("Read", root), args[args.ToList().IndexOf("--allowedTools") + 2]);
        Assert.Equal(ClaudeCommands.FileToolAllowRule("Glob", root), args[args.ToList().IndexOf("--allowedTools") + 3]);
        Assert.Equal(ClaudeCommands.FileToolAllowRule("Grep", root), args[args.ToList().IndexOf("--allowedTools") + 4]);
        Assert.Equal("Skill", args[args.ToList().IndexOf("--allowedTools") + 5]);
        Assert.DoesNotContain(args, a => a is "Read" or "Glob" or "Grep");
        Assert.StartsWith("Read(//", ClaudeCommands.FileToolAllowRule("Read", root));
        Assert.Contains(Path.GetFullPath(root).Replace('\\', '/'), ClaudeCommands.FileToolAllowRule("Read", root));
        Assert.DoesNotContain("Bash", args);
        Assert.DoesNotContain("--restricted", args);
        var sourcesIndex = args.ToList().IndexOf("--setting-sources");
        Assert.True(sourcesIndex >= 0);
        Assert.Equal("project", args[sourcesIndex + 1]);
        Assert.Contains("--no-session-persistence", args);
        Assert.Contains("haiku", args);
    }

    [Theory]
    [InlineData("CLAUDE.md", false)]
    [InlineData(".claude/CLAUDE.md", false)]
    [InlineData(".claude/settings.json", false)]
    [InlineData(".claude/settings.local.json", false)]
    [InlineData(".claude/rules", true)]
    [InlineData(".claude/agents", true)]
    [InlineData(".claude/commands", true)]
    public async Task SessionStartFailsWhenWorkspaceHasForeignEntries(string relative, bool directory)
    {
        Skills();
        var workspace = Path.Combine(root, "workspace");
        var path = Path.GetFullPath(Path.Combine(workspace, relative.Replace('/', Path.DirectorySeparatorChar)));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        if (directory) Directory.CreateDirectory(path);
        else File.WriteAllText(path, "{}");
        var plugin = new ClaudeAgentPlugin(Path.Combine(root, "missing.exe"), null);
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            plugin.StartSessionAsync(new AgentSessionOptions(workspace, [], Source), CancellationToken.None));
        Assert.Contains(path, exception.Message);
        Assert.Contains("composed skills", exception.Message);
    }

    [Fact]
    public void ParserMapsTextToolsAndCompletionWithoutRepeatingStreamedText()
    {
        var parser = new ClaudeStreamParser();
        var delta = parser.Parse("""{"type":"stream_event","event":{"type":"content_block_delta","delta":{"type":"text_delta","text":"Hello"}}}""");
        Assert.Equal(new AgentMessageEvent("Hello"), Assert.Single(delta));
        var assistant = parser.Parse("""{"type":"assistant","message":{"content":[{"type":"text","text":"Hello"},{"type":"tool_use","name":"mcp__paradox-helper__get_status","input":{"country":"FRA"}}]}}""");
        Assert.Equal(new AgentToolCallEvent("mcp__paradox-helper__get_status", """{"country":"FRA"}"""), Assert.Single(assistant));
        Assert.Equal(new AgentMessageEvent("Next"), Assert.Single(parser.Parse("""{"type":"assistant","message":{"content":[{"type":"text","text":"Next"}]}}""")));
        Assert.IsType<AgentTurnCompletedEvent>(Assert.Single(parser.Parse("""{"type":"result","subtype":"success","is_error":false}""")));
        Assert.Empty(parser.Parse("""{"type":"system","subtype":"init"}"""));
    }

    [Theory]
    [InlineData("""{"type":"result","subtype":"error_during_execution","is_error":true,"errors":["failed"]}""")]
    [InlineData("""{"type":"result","subtype":"error_max_turns","is_error":false}""")]
    public void ParserRejectsErrorResults(string line) =>
        Assert.Throws<InvalidDataException>(() => new ClaudeStreamParser().Parse(line));

    [Fact]
    public void ParserRejectsMalformedJson() =>
        Assert.ThrowsAny<JsonException>(() => new ClaudeStreamParser().Parse("{broken"));

    [Fact]
    public void RecordedHaikuExchangeMapsTwoTurnsWithoutDuplicateText()
    {
        var lines = File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "Fixtures", "haiku-two-turns.jsonl"));
        var parser = new ClaudeStreamParser();
        var events = lines.SelectMany(parser.Parse).ToArray();
        Assert.Equal<AgentEvent>([
            new AgentMessageEvent("PINE"), new AgentTurnCompletedEvent(),
            new AgentMessageEvent("PINE"), new AgentTurnCompletedEvent()
        ], events);
        var results = lines.Select(line => JsonDocument.Parse(line)).ToArray();
        try
        {
            var turns = results.Where(d => d.RootElement.GetProperty("type").GetString() == "result").ToArray();
            Assert.Equal(2, turns.Length);
            Assert.Single(turns.Select(d => d.RootElement.GetProperty("session_id").GetString()).Distinct());
            Assert.Equal(0, turns[0].RootElement.GetProperty("result_index").GetInt32());
            Assert.Equal(1, turns[1].RootElement.GetProperty("result_index").GetInt32());
        }
        finally { foreach (var result in results) result.Dispose(); }
    }

    [Fact]
    public void FixtureSanitizerPreservesShapeAndRemovesIdentifiers()
    {
        var sample = JsonSerializer.Serialize(new
        {
            type = "system", session_id = "private-session", cwd = root, email = "private@example.com",
            api_message_id = "msg_private", begun_message_ids = new[] { "msg_private" },
            account_id = "private-account", credential_expires_at = "private-expiry"
        });
        var sanitized = Assert.Single(FixtureSanitizer.Sanitize([sample], root));
        Assert.DoesNotContain("private", sanitized);
        Assert.DoesNotContain(root, sanitized);
        using var document = JsonDocument.Parse(sanitized);
        Assert.Equal("system", document.RootElement.GetProperty("type").GetString());
        Assert.Equal(document.RootElement.GetProperty("api_message_id").GetString(),
            document.RootElement.GetProperty("begun_message_ids")[0].GetString());
    }

    [Fact]
    public void FixtureSanitizerNeutralizesAccountUsageWithoutChangingJsonTypes()
    {
        const string line = """{"type":"rate_limit_event","rate_limit_info":{"utilization":0.34,"resetsAt":1798403400,"overageStatus":"rejected","overageDisabledReason":"org_level_disabled","isUsingOverage":true,"unifiedWindows":{"five_hour":{"utilization":0.09,"resetsAt":1798588800}}},"total_cost_usd":0.00190982,"modelUsage":{"haiku":{"costUSD":0.00190982,"costBasis":"list"}}}""";
        using var sanitized = JsonDocument.Parse(Assert.Single(FixtureSanitizer.Sanitize([line], root)));
        var rate = sanitized.RootElement.GetProperty("rate_limit_info");
        Assert.Equal(0, rate.GetProperty("utilization").GetDouble());
        Assert.Equal(0, rate.GetProperty("resetsAt").GetInt64());
        Assert.Equal("<REDACTED>", rate.GetProperty("overageStatus").GetString());
        Assert.Equal("<REDACTED>", rate.GetProperty("overageDisabledReason").GetString());
        Assert.False(rate.GetProperty("isUsingOverage").GetBoolean());
        Assert.Equal(0, rate.GetProperty("unifiedWindows").GetProperty("five_hour").GetProperty("utilization").GetDouble());
        Assert.Equal(0, sanitized.RootElement.GetProperty("total_cost_usd").GetDouble());
        Assert.Equal(0, sanitized.RootElement.GetProperty("modelUsage").GetProperty("haiku").GetProperty("costUSD").GetDouble());
    }

    public void Dispose() => Directory.Delete(root, true);
}

