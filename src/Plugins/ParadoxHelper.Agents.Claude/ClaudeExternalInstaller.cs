using System.Diagnostics;
using System.Text.RegularExpressions;

namespace ParadoxHelper.Agents.Claude;

public sealed class ClaudeExternalInstaller
{
    private readonly Func<IReadOnlyList<string>, ProcessStartInfo> command;
    private readonly string skillsDestination;

    public ClaudeExternalInstaller() : this(ClaudeCommands.FindExecutable(),
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".claude", "skills")) { }

    public ClaudeExternalInstaller(string executable, string skillsDestination)
        : this(arguments => ClaudeCommands.Create(executable, arguments), skillsDestination) { }

    internal ClaudeExternalInstaller(Func<IReadOnlyList<string>, ProcessStartInfo> command, string skillsDestination)
    {
        this.command = command;
        this.skillsDestination = skillsDestination;
    }

    public async Task InstallAsync(string mcpExecutable, string skillsDirectory, CancellationToken cancellationToken)
    {
        if (!File.Exists(mcpExecutable)) throw new FileNotFoundException("MCP executable not found.", mcpExecutable);
        await RemoveRegistrationAsync(cancellationToken);
        await ClaudeCommands.RunAsync(command(ClaudeCommands.InstallArguments(mcpExecutable)), cancellationToken);
        SkillComposer.Compose(skillsDirectory, skillsDestination);
    }

    public async Task UninstallAsync(CancellationToken cancellationToken)
    {
        await RemoveRegistrationAsync(cancellationToken);
        SkillComposer.Remove(skillsDestination);
    }

    private async Task RemoveRegistrationAsync(CancellationToken cancellationToken)
    {
        try { await ClaudeCommands.RunAsync(command(ClaudeCommands.UninstallArguments), cancellationToken); }
        catch (ClaudeCommandException ex) when (ex.ExitCode == 1 && IsMissingRegistration(ex))
        {
            // A prior uninstall or partially completed reinstall may have already removed it.
        }
    }

    private static bool IsMissingRegistration(ClaudeCommandException exception)
    {
        var message = (exception.StandardOutput + exception.StandardError).Trim();
        return Regex.IsMatch(message,
            @"^No (?:user(?:-scoped)? )?MCP server found with name: paradox-helper\.?$",
            RegexOptions.CultureInvariant);
    }
}
