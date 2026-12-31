using ParadoxHelper.Core.Agents;

namespace ParadoxHelper.Agents.Claude.Tests;

public sealed class InstallerTests : IDisposable
{
    // The fake `mcp get` prints the recorded real output; see Fixtures/README.md.
    private readonly ScriptCli cli = new("""
        $state = Join-Path $PSScriptRoot 'registered'
        $skills = Join-Path $PSScriptRoot 'destination/advisor/SKILL.md'
        Add-Content -Path (Join-Path $PSScriptRoot 'commands.log') -Value (($args -join '|') + ';skills=' + (Test-Path $skills))
        switch ($args[1]) {
            'get' {
                $failure = Join-Path $PSScriptRoot 'fail-get'
                if (Test-Path $failure) {
                    $output = Join-Path $PSScriptRoot 'fail-get-output'
                    if (Test-Path $output) { [Console]::Out.Write((Get-Content $output -Raw)) }
                    [Console]::Error.WriteLine((Get-Content $failure -Raw))
                    exit 1
                }
                if (!(Test-Path $state)) {
                    [Console]::Error.Write([IO.File]::ReadAllText((Join-Path $PSScriptRoot 'mcp-get-missing.txt')))
                    exit 1
                }
                [Console]::Out.WriteLine('paradox-helper')
            }
            'remove' {
                $failure = Join-Path $PSScriptRoot 'fail-remove'
                if (Test-Path $failure) {
                    [Console]::Error.WriteLine((Get-Content $failure -Raw))
                    exit 1
                }
                if (!(Test-Path $state)) {
                    [Console]::Error.WriteLine('unexpected remove of missing registration')
                    exit 1
                }
                Remove-Item -LiteralPath $state
            }
            'add' {
                if ((Test-Path (Join-Path $PSScriptRoot 'fail-add')) -or (Test-Path $state)) {
                    [Console]::Error.WriteLine('Registration failed')
                    exit 2
                }
                Set-Content -Path $state -Value 'registered'
            }
            default { throw 'Unexpected command' }
        }
        """);

    private string Source => Path.Combine(cli.Root, "source");
    private string Destination => Path.Combine(cli.Root, "destination");
    private string Mcp => Path.Combine(cli.Root, "mcp.exe");
    private McpServerSpec Server => new("paradox-helper", Mcp, ["mcp"]);
    private string Skill => Path.Combine(Destination, "advisor/SKILL.md");
    private string[] Commands => File.ReadAllLines(Path.Combine(cli.Root, "commands.log"));
    private ClaudeExternalInstaller Installer => new(cli.Command, Destination);

    public InstallerTests()
    {
        Directory.CreateDirectory(Path.Combine(Source, "shared/advisor"));
        Directory.CreateDirectory(Path.Combine(Source, "agents/claude/advisor"));
        File.WriteAllText(Path.Combine(Source, "shared/advisor/GUIDE.md"), "guide");
        File.WriteAllText(Path.Combine(Source, "agents/claude/advisor/SKILL.md"), "first");
        File.WriteAllText(Mcp, "test executable placeholder");
        File.Copy(Path.Combine(AppContext.BaseDirectory, "Fixtures", "mcp-get-missing.txt"), Path.Combine(cli.Root, "mcp-get-missing.txt"));
    }

    [Fact]
    public async Task ReinstallReplacesRegistrationBeforeComposingAndUninstallIsRepeatable()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        await Installer.InstallAsync(Server, Source, timeout.Token);
        File.WriteAllText(Path.Combine(Source, "agents/claude/advisor/SKILL.md"), "second");
        await Installer.InstallAsync(Server, Source, timeout.Token);
        Assert.Equal("second", File.ReadAllText(Skill));
        Assert.Equal([
            "mcp|get|paradox-helper;skills=False",
            $"mcp|add|--scope|user|paradox-helper|--|{Mcp}|mcp;skills=False",
            "mcp|get|paradox-helper;skills=True",
            "mcp|remove|--scope|user|paradox-helper;skills=True",
            $"mcp|add|--scope|user|paradox-helper|--|{Mcp}|mcp;skills=True"
        ], Commands);
        await Installer.UninstallAsync(timeout.Token);
        await Installer.UninstallAsync(timeout.Token);
        Assert.False(File.Exists(Path.Combine(cli.Root, "registered")));
        Assert.False(Directory.Exists(Path.Combine(Destination, "advisor")));
        Assert.Equal("mcp|get|paradox-helper;skills=True", Commands[5]);
        Assert.Equal("mcp|remove|--scope|user|paradox-helper;skills=True", Commands[6]);
        Assert.Equal("mcp|get|paradox-helper;skills=False", Commands[7]);
        Assert.Equal(8, Commands.Length);
    }

    [Fact]
    public async Task FailedAddLeavesSkillsUntouchedAndRetryCompletes()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        await Installer.InstallAsync(Server, Source, timeout.Token);
        var failure = Path.Combine(cli.Root, "fail-add");
        File.WriteAllText(failure, "fail once");
        File.WriteAllText(Path.Combine(Source, "agents/claude/advisor/SKILL.md"), "updated");
        await Assert.ThrowsAsync<AgentCommandException>(() => Installer.InstallAsync(Server, Source, timeout.Token));
        Assert.Equal("first", File.ReadAllText(Skill));
        Assert.False(File.Exists(Path.Combine(cli.Root, "registered")));
        File.Delete(failure);
        await Installer.InstallAsync(Server, Source, timeout.Token);
        Assert.Equal("updated", File.ReadAllText(Skill));
        Assert.Equal(7, Commands.Length);
    }

    [Fact]
    public async Task InstallValidatesCompositionBeforeRegistrationChanges()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        await Installer.InstallAsync(Server, Source, timeout.Token);
        File.WriteAllText(Path.Combine(Source, "agents/claude/advisor/GUIDE.md"), "conflict");
        Assert.Contains("conflict", (await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Installer.InstallAsync(Server, Source, timeout.Token))).Message);
        Assert.Equal("first", File.ReadAllText(Skill));
        Assert.True(File.Exists(Path.Combine(cli.Root, "registered")));
        Assert.Equal(2, Commands.Length);
    }

    [Theory]
    [InlineData("Access denied")]
    [InlineData("No MCP server found with name: somebody-else")]
    [InlineData("No MCP server named \"somebody-else\"")]
    [InlineData("No MCP server named \"paradox-helper-dev\". Configured servers: paradox-helper")]
    [InlineData("No MCP server named \"paradox-helper\".\nCannot read the configuration file")]
    public async Task UninstallDoesNotSwallowUnrelatedFailures(string error)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        await Installer.InstallAsync(Server, Source, timeout.Token);
        File.WriteAllText(Path.Combine(cli.Root, "fail-get"), error);
        var exception = await Assert.ThrowsAsync<AgentCommandException>(() => Installer.UninstallAsync(timeout.Token));
        Assert.Contains(error, exception.Message);
        Assert.Equal("first", File.ReadAllText(Skill));
        Assert.True(File.Exists(Path.Combine(cli.Root, "registered")));
    }

    [Fact]
    public async Task ErrorAfterMissingMessageOnStandardOutputStopsInstall()
    {
        File.WriteAllText(Path.Combine(cli.Root, "fail-get-output"), "No MCP server named \"paradox-helper\"");
        File.WriteAllText(Path.Combine(cli.Root, "fail-get"), "Access denied");
        await Assert.ThrowsAsync<AgentCommandException>(() => Installer.InstallAsync(Server, Source, CancellationToken.None));
        Assert.Equal(["mcp|get|paradox-helper;skills=False"], Commands);
    }

    [Fact]
    public async Task FailureMessageHasNoTerminalColorCodes()
    {
        File.WriteAllText(Path.Combine(cli.Root, "fail-get"), "\u001b[31mAccess denied\u001b[39m");
        var exception = await Assert.ThrowsAsync<AgentCommandException>(() => Installer.InstallAsync(Server, Source, CancellationToken.None));
        Assert.Contains("Access denied", exception.Message);
        Assert.DoesNotContain('\u001b', exception.Message);
    }

    [Fact]
    public async Task UninstallSkipsRemoveWhenGetReportsNotRegistered()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        Directory.CreateDirectory(Destination);
        await Installer.UninstallAsync(timeout.Token);
        Assert.Equal(["mcp|get|paradox-helper;skills=False"], Commands);
        Assert.False(File.Exists(Path.Combine(cli.Root, "registered")));
    }

    [Fact]
    public async Task UninstallCanResumeAfterRegistrationRemovedButSkillCleanupFailed()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        await Installer.InstallAsync(Server, Source, timeout.Token);
        using (File.Open(Path.Combine(Destination, ".paradox-helper-skills.json"), FileMode.Open, FileAccess.Read, FileShare.None))
            await Assert.ThrowsAsync<IOException>(() => Installer.UninstallAsync(timeout.Token));
        Assert.False(File.Exists(Path.Combine(cli.Root, "registered")));
        Assert.True(File.Exists(Skill));
        await Installer.UninstallAsync(timeout.Token);
        Assert.False(File.Exists(Skill));
        Assert.Equal(5, Commands.Length);
        Assert.Equal("mcp|get|paradox-helper;skills=True", Commands[4]);
    }

    [Fact]
    public async Task InstallCanResumeAfterRegistrationSucceededButSkillCopyFailed()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        using (File.Open(Path.Combine(Source, "agents/claude/advisor/SKILL.md"), FileMode.Open, FileAccess.Read, FileShare.None))
            await Assert.ThrowsAsync<IOException>(() => Installer.InstallAsync(Server, Source, timeout.Token));
        Assert.True(File.Exists(Path.Combine(cli.Root, "registered")));
        await Installer.InstallAsync(Server, Source, timeout.Token);
        Assert.Equal("first", File.ReadAllText(Skill));
        Assert.Equal(5, Commands.Length);
    }

    public void Dispose() => cli.Dispose();
}
