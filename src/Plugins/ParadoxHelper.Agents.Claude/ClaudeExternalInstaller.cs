namespace ParadoxHelper.Agents.Claude;

public sealed class ClaudeExternalInstaller
{
    private readonly string executable;
    private readonly string skillsDestination;

    public ClaudeExternalInstaller() : this(ClaudeCommands.FindExecutable(),
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".claude", "skills")) { }

    public ClaudeExternalInstaller(string executable, string skillsDestination)
    {
        this.executable = executable;
        this.skillsDestination = skillsDestination;
    }

    public async Task InstallAsync(string mcpExecutable, string skillsDirectory, CancellationToken cancellationToken)
    {
        if (!File.Exists(mcpExecutable)) throw new FileNotFoundException("MCP executable not found.", mcpExecutable);
        SkillComposer.Compose(skillsDirectory, skillsDestination);
        await ClaudeCommands.RunAsync(ClaudeCommands.Create(executable, ClaudeCommands.InstallArguments(mcpExecutable)), cancellationToken);
    }

    public async Task UninstallAsync(CancellationToken cancellationToken)
    {
        await ClaudeCommands.RunAsync(ClaudeCommands.Create(executable, ClaudeCommands.UninstallArguments), cancellationToken);
        SkillComposer.Remove(skillsDestination);
    }
}
