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
        Assert.Contains("conflict", Assert.Throws<InvalidOperationException>(() => SkillComposer.Compose(Source, Destination)).Message);
        Assert.Equal("guide", File.ReadAllText(Path.Combine(Destination, "advisor/GUIDE.md")));
    }

    [Fact]
    public void MissingSkillsFailLoudly() =>
        Assert.Throws<DirectoryNotFoundException>(() => SkillComposer.Compose(Source, Destination));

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
        var args = ClaudeCommands.SessionArguments("config path.json", "haiku");
        var info = ClaudeCommands.Create("claude.exe", args, root);
        Assert.Equal(root, info.WorkingDirectory);
        Assert.Equal(args, info.ArgumentList);
        Assert.Contains("--strict-mcp-config", args);
        Assert.Contains("mcp__paradox-helper", args);
        Assert.Contains("Read,Glob,Grep,Skill", args);
        Assert.DoesNotContain("Bash", args);
        Assert.Contains("--restricted", args);
        Assert.Contains("haiku", args);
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

    public void Dispose() => Directory.Delete(root, true);
}

