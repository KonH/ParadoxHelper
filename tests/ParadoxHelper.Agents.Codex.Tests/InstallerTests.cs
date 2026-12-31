using ParadoxHelper.Core.Agents;

namespace ParadoxHelper.Agents.Codex.Tests;

public sealed class InstallerTests : IDisposable
{
    private readonly FakeCodex codex = new();

    private string Mcp => codex.Options.McpServers[0].Command;
    private string AddCommand => $"mcp|add|paradox-helper|--|{Mcp}|mcp";
    private string Skill => Path.Combine(codex.UserSkills, "advisor");

    [Fact]
    public async Task InstallRegistersTheServerAndASecondInstallReplacesTheSkill()
    {
        await InstallAsync();
        Assert.Equal("wrapper text", File.ReadAllText(Path.Combine(Skill, "SKILL.md")));
        Assert.True(File.Exists(Path.Combine(Skill, "references", "debt.md")));
        File.WriteAllText(Path.Combine(codex.Skills, "agents", "codex", "advisor", "SKILL.md"), "updated");
        await InstallAsync();
        Assert.Equal("updated", File.ReadAllText(Path.Combine(Skill, "SKILL.md")));
        Assert.Equal([AddCommand, AddCommand], codex.Commands);
    }

    [Fact]
    public async Task SkillOfAnotherOwnerStopsTheInstallBeforeAnyChange()
    {
        Directory.CreateDirectory(Skill);
        File.WriteAllText(Path.Combine(Skill, "SKILL.md"), "foreign");
        Assert.Contains("not owned by ParadoxHelper", (await Assert.ThrowsAsync<InvalidOperationException>(InstallAsync)).Message);
        Assert.Equal("foreign", File.ReadAllText(Path.Combine(Skill, "SKILL.md")));
        Assert.Empty(codex.Commands);
    }

    [Fact]
    public async Task FailedRegistrationCopiesNoSkills()
    {
        codex.SetScenario(new { failMcpAdd = true });
        Assert.Contains("cannot write config.toml", (await Assert.ThrowsAsync<AgentCommandException>(InstallAsync)).Message);
        Assert.False(Directory.Exists(codex.UserSkills));
    }

    [Fact]
    public async Task FailedSkillCopyReportsThePartialInstallAndARetryCompletesIt()
    {
        using (File.Open(Path.Combine(codex.Skills, "agents", "codex", "advisor", "SKILL.md"), FileMode.Open, FileAccess.Read, FileShare.None))
            Assert.Contains("MCP server was added to Codex, but the skills were not copied", (await Assert.ThrowsAsync<InvalidOperationException>(InstallAsync)).Message);
        await InstallAsync();
        Assert.Equal("wrapper text", File.ReadAllText(Path.Combine(Skill, "SKILL.md")));
        Assert.Equal([AddCommand, AddCommand], codex.Commands);
    }

    [Fact]
    public async Task ForeignSkillThatAppearsDuringRegistrationIsKeptAndReportedAsPartialInstall()
    {
        codex.SetScenario(new { createDuringMcpAdd = Path.Combine(Skill, "SKILL.md") });
        var message = (await Assert.ThrowsAsync<InvalidOperationException>(InstallAsync)).Message;
        Assert.Contains("MCP server was added to Codex, but the skills were not copied", message);
        Assert.Contains("not owned by ParadoxHelper", message);
        Assert.Equal("foreign", File.ReadAllText(Path.Combine(Skill, "SKILL.md")));
    }

    private async Task InstallAsync()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        await codex.Plugin.InstallAsync(new("paradox-helper", Mcp, ["mcp"]), codex.Skills, timeout.Token);
    }

    public void Dispose() => codex.Dispose();
}
