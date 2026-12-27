using System.Diagnostics;

namespace ParadoxHelper.Agents.Claude;

public sealed class ClaudeExternalInstaller
{
    // From claude.exe 2.1.345 binary strings, not a recorded real `mcp get` run:
    // `No MCP server named "` (shared get/remove template) and telemetry `cli_mcp_get_not_found`.
    // Get-specific suffix was not present in the binary; any other non-zero output fails loudly.
    internal const string MissingRegistrationOutput = "No MCP server named \"paradox-helper\"";

    private readonly Func<IReadOnlyList<string>, ProcessStartInfo> command;
    private readonly string skillsDestination;

    public ClaudeExternalInstaller() : this(ClaudeCommands.FindExecutable(),
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".claude", "skills")) { }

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
        (exception.StandardOutput + exception.StandardError).Trim() == MissingRegistrationOutput;
}
