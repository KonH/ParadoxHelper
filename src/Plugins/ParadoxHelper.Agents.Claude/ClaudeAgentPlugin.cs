using System.Text.Json;
using ParadoxHelper.Core.Agents;
using ParadoxHelper.Core.Diagnostics;

namespace ParadoxHelper.Agents.Claude;

public sealed class ClaudeAgentPlugin : IAgentPlugin, IExternalAgentInstaller, IAgentModelProvider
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

    public Task InstallAsync(string mcpExecutable, string skillsDirectory, CancellationToken cancellationToken) =>
        new ClaudeExternalInstaller(executable ?? ClaudeCommands.FindExecutable(), Path.Combine(ClaudeCommands.ConfigDirectory, "skills"))
            .InstallAsync(mcpExecutable, skillsDirectory, cancellationToken);

    public async Task<AgentModelCatalog> ListModelsAsync(CancellationToken cancellationToken)
    {
        var command = executable ?? ClaudeCommands.FindExecutable();
        var directory = Directory.CreateTempSubdirectory("paradox-helper-claude-models-").FullName;
        try
        {
            var info = AgentProcess.CreateStartInfo(command, ClaudeCommands.CatalogArguments, directory);
            return ClaudeModelCatalog.Parse(await ClaudeCommands.RunAsync(info, cancellationToken, ClaudeCommands.CatalogRequest));
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    public async Task<IAgentSession> StartSessionAsync(AgentSessionOptions options, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var command = executable ?? ClaudeCommands.FindExecutable();
        if (!Directory.Exists(options.WorkingDirectory)) throw new DirectoryNotFoundException(options.WorkingDirectory);
        ClaudeCommands.RejectForeignWorkspaceEntries(options.WorkingDirectory);
        SkillComposer.Compose(options.SkillsDirectory, "claude", Path.Combine(options.WorkingDirectory, ".claude", "skills"));
        var temporary = Directory.CreateTempSubdirectory("paradox-helper-claude-").FullName;
        try
        {
            var config = Path.Combine(temporary, "mcp.json");
            await File.WriteAllTextAsync(config, ClaudeCommands.McpConfig(options.McpServers), cancellationToken);
            return new ClaudeSession(AgentProcess.CreateStartInfo(command, ClaudeCommands.SessionArguments(config, options.Model ?? model, options.ResponseLanguage, options.Effort), options.WorkingDirectory), temporary, ObserveLine);
        }
        catch
        {
            Directory.Delete(temporary, recursive: true);
            throw;
        }
    }
}

internal sealed class ClaudeConnectionCheck(string name, bool authentication, string? executable,
    Func<IReadOnlyList<string>, System.Diagnostics.ProcessStartInfo>? command = null) : IConnectionCheck
{
    public string Name => name;

    public async Task<CheckResult> RunAsync(CancellationToken cancellationToken)
    {
        try
        {
            IReadOnlyList<string> arguments = authentication ? ["auth", "status"] : ["--version"];
            var info = command is null ? AgentProcess.CreateStartInfo(executable ?? ClaudeCommands.FindExecutable(), arguments) : command(arguments);
            var output = await ClaudeCommands.RunAsync(info, cancellationToken);
            if (!authentication) return new(CheckStatus.Ok, output.Trim());
            using var document = JsonDocument.Parse(output);
            if (!document.RootElement.TryGetProperty("loggedIn", out var loggedIn) || loggedIn.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
                return new(CheckStatus.Failed, "Claude auth status did not return a boolean loggedIn field.");
            return loggedIn.GetBoolean()
                ? new(CheckStatus.Ok, "Claude Code is authenticated.")
                : new(CheckStatus.Failed, "Claude Code is not authenticated. Run claude auth login.");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return new(CheckStatus.Failed, ex.Message);
        }
    }
}
