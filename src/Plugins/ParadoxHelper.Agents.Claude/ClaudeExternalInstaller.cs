using System.Diagnostics;

namespace ParadoxHelper.Agents.Claude;

public sealed class ClaudeExternalInstaller
{
    // Claude Code 2.1.345 continues with ". Configured servers: ..."; see Fixtures/mcp-get-missing.txt in the tests.
    private const string MissingRegistrationPrefix = "No MCP server named \"paradox-helper\"";

    private readonly Func<IReadOnlyList<string>, ProcessStartInfo> command;
    private readonly string skillsDestination;

    public ClaudeExternalInstaller(string executable, string skillsDestination)
        : this(arguments => ClaudeCommands.Create(executable, arguments, Path.GetTempPath()), skillsDestination) { }

    internal ClaudeExternalInstaller(Func<IReadOnlyList<string>, ProcessStartInfo> command, string skillsDestination)
    {
        this.command = command;
        this.skillsDestination = skillsDestination;
    }

    public async Task InstallAsync(string mcpExecutable, string skillsDirectory, CancellationToken cancellationToken)
    {
        if (!File.Exists(mcpExecutable)) throw new FileNotFoundException("MCP executable not found.", mcpExecutable);
        SkillComposer.Validate(skillsDirectory, skillsDestination);
        if (await IsRegisteredAsync(cancellationToken))
            await ClaudeCommands.RunAsync(command(ClaudeCommands.UninstallArguments), cancellationToken);
        await ClaudeCommands.RunAsync(command(ClaudeCommands.InstallArguments(mcpExecutable)), cancellationToken);
        SkillComposer.Compose(skillsDirectory, skillsDestination);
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
        catch (ClaudeCommandException ex) when (ex.ExitCode == 1 && IsMissingRegistration(ex))
        {
            return false;
        }
    }

    private static bool IsMissingRegistration(ClaudeCommandException exception) =>
        (exception.StandardOutput + exception.StandardError).Trim().StartsWith(MissingRegistrationPrefix, StringComparison.Ordinal);
}
