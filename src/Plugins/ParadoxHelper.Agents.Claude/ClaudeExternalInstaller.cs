using System.Diagnostics;
using ParadoxHelper.Core.Agents;

namespace ParadoxHelper.Agents.Claude;

public sealed class ClaudeExternalInstaller
{
    // The rest of the line depends on the configured servers; see Fixtures/mcp-get-missing.txt in the tests.
    private const string MissingRegistrationPrefix = "No MCP server named \"paradox-helper\"";

    private readonly Func<IReadOnlyList<string>, ProcessStartInfo> command;
    private readonly string skillsDestination;

    public ClaudeExternalInstaller(string executable, string skillsDestination)
        : this(arguments => AgentProcess.CreateStartInfo(executable, arguments, Path.GetTempPath()), skillsDestination) { }

    internal ClaudeExternalInstaller(Func<IReadOnlyList<string>, ProcessStartInfo> command, string skillsDestination)
    {
        this.command = command;
        this.skillsDestination = skillsDestination;
    }

    public async Task InstallAsync(McpServerSpec mcpServer, string skillsDirectory, CancellationToken cancellationToken)
    {
        if (!File.Exists(mcpServer.Command)) throw new FileNotFoundException("MCP executable not found.", mcpServer.Command);
        SkillComposer.Validate(skillsDirectory, "claude", skillsDestination);
        if (await IsRegisteredAsync(cancellationToken))
            await ClaudeCommands.RunAsync(command(ClaudeCommands.UninstallArguments), cancellationToken);
        await ClaudeCommands.RunAsync(command(ClaudeCommands.InstallArguments(mcpServer)), cancellationToken);
        SkillComposer.Compose(skillsDirectory, "claude", skillsDestination);
    }

    public async Task UninstallAsync(CancellationToken cancellationToken)
    {
        if (await IsRegisteredAsync(cancellationToken))
            await ClaudeCommands.RunAsync(command(ClaudeCommands.UninstallArguments), cancellationToken);
        SkillComposer.Remove(skillsDestination);
    }

    private async Task<bool> IsRegisteredAsync(CancellationToken cancellationToken)
    {
        try
        {
            await ClaudeCommands.RunAsync(command(ClaudeCommands.GetArguments), cancellationToken);
            return true;
        }
        catch (AgentCommandException ex) when (ex.ExitCode == 1 && IsMissingRegistration(ex))
        {
            return false;
        }
    }

    private static bool IsMissingRegistration(AgentCommandException exception)
    {
        var error = exception.StandardError.Trim();
        return string.IsNullOrWhiteSpace(exception.StandardOutput)
            && error.StartsWith(MissingRegistrationPrefix, StringComparison.Ordinal) && !error.Contains('\n');
    }
}
