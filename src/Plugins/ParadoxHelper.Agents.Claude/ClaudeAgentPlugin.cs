using System.Text.Json;
using ParadoxHelper.Core.Agents;
using ParadoxHelper.Core.Diagnostics;

namespace ParadoxHelper.Agents.Claude;

public sealed class ClaudeAgentPlugin : IAgentPlugin
{
    private readonly string? executable;
    private readonly string? model;

    public ClaudeAgentPlugin() : this(null, null) { }

    public ClaudeAgentPlugin(string? executable, string? model)
    {
        this.executable = executable;
        this.model = model;
        ConnectionChecks = [new ClaudeConnectionCheck("Claude Code CLI", false, executable), new ClaudeConnectionCheck("Claude authentication", true, executable)];
    }

    public string Id => "claude";
    public string DisplayName => "Claude Code";
    public IReadOnlyList<IConnectionCheck> ConnectionChecks { get; }
    internal Action<string>? ObserveLine { get; init; }

    public async Task<IAgentSession> StartSessionAsync(AgentSessionOptions options, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var command = executable ?? ClaudeCommands.FindExecutable();
        if (!Directory.Exists(options.WorkingDirectory)) throw new DirectoryNotFoundException(options.WorkingDirectory);
        ClaudeCommands.RejectForeignProjectSettings(options.WorkingDirectory);
        SkillComposer.Compose(options.SkillsDirectory, Path.Combine(options.WorkingDirectory, ".claude", "skills"));
        var temporary = Directory.CreateTempSubdirectory("paradox-helper-claude-").FullName;
        try
        {
            var config = Path.Combine(temporary, "mcp.json");
            await File.WriteAllTextAsync(config, ClaudeCommands.McpConfig(options.McpServers), cancellationToken);
            return new ClaudeSession(ClaudeCommands.Create(command, ClaudeCommands.SessionArguments(config, model), options.WorkingDirectory), temporary, ObserveLine);
        }
        catch
        {
            Directory.Delete(temporary, recursive: true);
            throw;
        }
    }
}

internal sealed class ClaudeConnectionCheck(string name, bool authentication, string? executable) : IConnectionCheck
{
    public string Name => name;

    public async Task<CheckResult> RunAsync(CancellationToken cancellationToken)
    {
        try
        {
            var output = await ClaudeCommands.RunAsync(ClaudeCommands.Create(executable ?? ClaudeCommands.FindExecutable(),
                authentication ? ["auth", "status"] : ["--version"]), cancellationToken);
            if (!authentication) return new(CheckStatus.Ok, output.Trim());
            using var document = JsonDocument.Parse(output);
            return document.RootElement.GetProperty("loggedIn").GetBoolean()
                ? new(CheckStatus.Ok, "Claude Code is authenticated.")
                : new(CheckStatus.Failed, "Claude Code is not authenticated. Run claude auth login.");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return new(CheckStatus.Failed, ex.Message);
        }
    }
}
