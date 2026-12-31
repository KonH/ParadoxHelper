using System.Text.Json;
using System.Text.RegularExpressions;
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
        SkillComposer.Compose(Source, "claude", Destination);
        Assert.Equal("guide", File.ReadAllText(Path.Combine(Destination, "advisor/GUIDE.md")));
        Assert.Equal("wrapper", File.ReadAllText(Path.Combine(Destination, "advisor/SKILL.md")));
        Assert.Equal("reference", File.ReadAllText(Path.Combine(Destination, "advisor/references/data.md")));
        File.Delete(Path.Combine(Source, "shared/advisor/references/data.md"));
        Directory.Delete(Path.Combine(Source, "shared/obsolete"), true);
        Directory.CreateDirectory(Path.Combine(Destination, "unrelated"));
        SkillComposer.Compose(Source, "claude", Destination);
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
        SkillComposer.Compose(Source, "claude", Destination);
        Write("agents/claude/advisor/GUIDE.md", "conflict");
        var before = File.ReadAllText(Path.Combine(Destination, "advisor/GUIDE.md"));
        Assert.Contains("conflict", Assert.Throws<InvalidOperationException>(() => SkillComposer.Validate(Source, "claude", Destination)).Message);
        Assert.Equal(before, File.ReadAllText(Path.Combine(Destination, "advisor/GUIDE.md")));
        Assert.Contains("conflict", Assert.Throws<InvalidOperationException>(() => SkillComposer.Compose(Source, "claude", Destination)).Message);
        Assert.Equal("guide", File.ReadAllText(Path.Combine(Destination, "advisor/GUIDE.md")));
    }

    [Fact]
    public void MissingSkillsFailLoudly() =>
        Assert.Throws<DirectoryNotFoundException>(() => SkillComposer.Compose(Source, "claude", Destination));

    [Fact]
    public void CompositionNeverReplacesForeignFolderEvenIfAnotherSkillIsOwned()
    {
        Write("shared/owned/GUIDE.md", "owned");
        Directory.CreateDirectory(Path.Combine(Source, "agents/claude"));
        SkillComposer.Compose(Source, "claude", Destination);
        Skills();
        var foreign = Path.Combine(Destination, "advisor");
        Directory.CreateDirectory(foreign);
        File.WriteAllText(Path.Combine(foreign, "personal.md"), "keep me");
        var manifest = File.ReadAllText(Path.Combine(Destination, ".paradox-helper-skills.json"));
        Assert.Throws<InvalidOperationException>(() => SkillComposer.Validate(Source, "claude", Destination));
        var error = Assert.Throws<InvalidOperationException>(() => SkillComposer.Compose(Source, "claude", Destination));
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
        Assert.Equal(["mcp", "add", "--scope", "user", "paradox-helper", "--", executable, "mcp"],
            ClaudeCommands.InstallArguments(new("paradox-helper", executable, ["mcp"])));
        Assert.Equal(["mcp", "remove", "--scope", "user", "paradox-helper"], ClaudeCommands.UninstallArguments);
        Assert.Equal(["mcp", "get", "paradox-helper"], ClaudeCommands.GetArguments);
        var args = ClaudeCommands.SessionArguments("config path.json", "haiku");
        var info = AgentProcess.CreateStartInfo("claude.exe", args, root);
        Assert.Equal(root, info.WorkingDirectory);
        Assert.Equal(args, info.ArgumentList);
        Assert.Contains("--strict-mcp-config", args);
        Assert.Contains("mcp__paradox-helper", args);
        Assert.Contains("Read,Glob,Grep,Skill", args);
        var allowed = args.SkipWhile(argument => argument != "--allowedTools").Skip(1).TakeWhile(argument => !argument.StartsWith("--"));
        Assert.Equal(["mcp__paradox-helper", "Skill"], allowed);
        Assert.Equal("dontAsk", args[args.ToList().IndexOf("--permission-mode") + 1]);
        Assert.DoesNotContain("Bash", args);
        Assert.DoesNotContain("--restricted", args);
        var sourcesIndex = args.ToList().IndexOf("--setting-sources");
        Assert.True(sourcesIndex >= 0);
        Assert.Equal("project", args[sourcesIndex + 1]);
        Assert.Contains("--no-session-persistence", args);
        Assert.Contains("haiku", args);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("Russian")]
    public async Task ResponseLanguageReachesTheStartedProcessAsASystemPrompt(string? language)
    {
        Skills();
        var arguments = await StartedArguments(new AgentSessionOptions(Workspace(), [], Source) { ResponseLanguage = language });
        var config = Regex.Match(arguments, "--mcp-config (\"[^\"]*\"|\\S+)").Groups[1].Value;
        var expected = "-p --input-format stream-json --output-format stream-json --verbose --include-partial-messages " +
            "--mcp-config <config> --strict-mcp-config --tools Read,Glob,Grep,Skill --allowedTools mcp__paradox-helper Skill " +
            "--permission-mode dontAsk --setting-sources project --no-session-persistence";
        if (language is not null)
            expected += " --append-system-prompt \"Write every answer in Russian, even when the message, a skill or a tool result is in another language. " +
                "If the user asks for another language in the chat, use that language instead.\"";
        Assert.Equal(expected, arguments.Replace(config, "<config>"));
    }

    [Theory]
    [InlineData(null, null, "")]
    [InlineData("opus", "high", " --model opus --effort high")]
    [InlineData(null, "low", " --effort low")]
    public async Task ModelAndEffortReachTheStartedProcess(string? model, string? effort, string expected)
    {
        Skills();
        var arguments = await StartedArguments(new AgentSessionOptions(Workspace(), [], Source) { Model = model, Effort = effort });
        Assert.EndsWith("--no-session-persistence" + expected, arguments);
    }

    [Fact]
    public async Task TwoSessionsCanBeUsedIndependently()
    {
        Skills();
        var executable = Path.Combine(root, "claude.cmd");
        File.WriteAllText(executable, "@echo off\r\npowershell.exe -NoProfile -NonInteractive -File \"%~dp0chat.ps1\"\r\n");
        File.WriteAllText(Path.Combine(root, "chat.ps1"), """
            $messages = @()
            while ($line = [Console]::In.ReadLine()) {
                $messages += ($line | ConvertFrom-Json).message.content
                @{type='assistant';message=@{content=@(@{type='text';text=($messages -join '/')})}} | ConvertTo-Json -Depth 5 -Compress
                '{"type":"result","subtype":"success","is_error":false}'
            }
            """);
        var plugin = new ClaudeAgentPlugin(executable, null);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var first = Directory.CreateDirectory(Path.Combine(root, "first")).FullName;
        var second = Directory.CreateDirectory(Path.Combine(root, "second")).FullName;
        await using var firstSession = await plugin.StartSessionAsync(new(first, [], Source), timeout.Token);
        await using var secondSession = await plugin.StartSessionAsync(new(second, [], Source), timeout.Token);

        async Task<string> Reply(IAgentSession session, string message)
        {
            var text = "";
            await foreach (var item in session.SendAsync(message, timeout.Token))
                if (item is AgentMessageEvent delta) text += delta.Text;
            return text;
        }

        Assert.Equal(["one", "two"], await Task.WhenAll(Reply(firstSession, "one"), Reply(secondSession, "two")));
        Assert.Equal("one/again", await Reply(firstSession, "again"));
        Assert.Equal("two/other", await Reply(secondSession, "other"));
    }

    [Fact]
    public async Task ModelsAreReadFromTheInitializeResponse()
    {
        var executable = Path.Combine(root, "claude.cmd");
        var response = Path.Combine(root, "response.jsonl");
        File.WriteAllText(response, """
            {"type":"system","subtype":"notice"}
            {"type":"control_response","response":{"subtype":"success","request_id":"models","response":{"models":[{"value":"default","resolvedModel":"claude-b","displayName":"Default (recommended)","supportedEffortLevels":["low","high"]},{"value":"a","resolvedModel":"claude-a","displayName":"A","supportedEffortLevels":["max"]},{"value":"b","resolvedModel":"claude-b","displayName":"B"}]}}}
            """);
        File.WriteAllText(executable, "@echo off\r\nset /p request=\r\n> \"%~dp0request.txt\" echo %request%\r\n> \"%~dp0args.txt\" echo %*\r\ntype \"%~dp0response.jsonl\"\r\n");
        var catalog = await new ClaudeAgentPlugin(executable, null).ListModelsAsync(CancellationToken.None);
        Assert.Equal("B", catalog.Default.DisplayName);
        Assert.Equal(["low", "high"], catalog.Default.Efforts);
        Assert.Equal(["a", "b"], catalog.Models.Select(model => model.Id));
        Assert.Equal(["max"], catalog.Models[0].Efforts);
        Assert.Empty(catalog.Models[1].Efforts);
        Assert.Contains("\"subtype\":\"initialize\"", File.ReadAllText(Path.Combine(root, "request.txt")));
        Assert.Equal("-p --input-format stream-json --output-format stream-json --verbose --strict-mcp-config --tools \"\" " +
            "--setting-sources project --no-session-persistence", File.ReadAllText(Path.Combine(root, "args.txt")).Trim());
        File.WriteAllText(response, "");
        var error = await Assert.ThrowsAsync<InvalidDataException>(() =>
            new ClaudeAgentPlugin(executable, null).ListModelsAsync(CancellationToken.None));
        Assert.Contains("did not answer", error.Message);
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

    private string Workspace() => Directory.CreateDirectory(Path.Combine(root, "workspace")).FullName;

    /// <summary>Starts a session against a script that records its command line.</summary>
    private async Task<string> StartedArguments(AgentSessionOptions options)
    {
        var executable = Path.Combine(root, "claude.cmd");
        File.WriteAllText(executable, "@echo off\r\n> \"%~dp0args.txt\" echo %*\r\n");
        await using (var session = await new ClaudeAgentPlugin(executable, null).StartSessionAsync(options, CancellationToken.None))
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            await Assert.ThrowsAsync<InvalidOperationException>(async () =>
            {
                await foreach (var _ in session.SendAsync("hello", timeout.Token)) { }
            });
        }
        return File.ReadAllText(Path.Combine(root, "args.txt")).Trim();
    }

    public void Dispose() => Directory.Delete(root, true);
}

