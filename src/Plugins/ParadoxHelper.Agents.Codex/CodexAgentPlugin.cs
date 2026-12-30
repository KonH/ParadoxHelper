using System.Diagnostics;
using ParadoxHelper.Core.Agents;
using ParadoxHelper.Core.Diagnostics;

namespace ParadoxHelper.Agents.Codex;

public sealed class CodexAgentPlugin : IAgentPlugin, IExternalAgentInstaller, IAgentModelProvider
{
    private readonly Func<IReadOnlyList<string>, ProcessStartInfo> command;
    private readonly string userSkillsDirectory;

    public CodexAgentPlugin() : this(
        arguments => AgentProcess.CreateStartInfo(CodexCommands.FindExecutable(), arguments, Path.GetTempPath()),
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".agents", "skills")) { }

    internal CodexAgentPlugin(Func<IReadOnlyList<string>, ProcessStartInfo> command, string userSkillsDirectory)
    {
        this.command = command;
        this.userSkillsDirectory = userSkillsDirectory;
        ConnectionChecks = [new CodexVersionCheck(command), new CodexLoginCheck(command)];
    }

    public string Id => "codex";
    public string DisplayName => "Codex";
    public IReadOnlyList<IConnectionCheck> ConnectionChecks { get; }

    public Task InstallAsync(string mcpExecutable, string skillsDirectory, CancellationToken cancellationToken) =>
        new CodexExternalInstaller(command, userSkillsDirectory).InstallAsync(mcpExecutable, skillsDirectory, cancellationToken);

    public async Task<AgentModelCatalog> ListModelsAsync(CancellationToken cancellationToken)
    {
        await using var client = new AppServerClient(command(CodexCommands.AppServerArguments));
        await client.InitializeAsync(cancellationToken);
        var config = (await client.CallAsync("config/read", new { }, cancellationToken)).GetProperty("config");
        return await CodexModelCatalog.ReadAsync(client, config, cancellationToken);
    }

    public async Task<IAgentSession> StartSessionAsync(AgentSessionOptions options, CancellationToken cancellationToken)
    {
        if (!Directory.Exists(options.WorkingDirectory)) throw new DirectoryNotFoundException(options.WorkingDirectory);
        var instructions = CodexInstructions.Build(options.SkillsDirectory, options.ResponseLanguage);
        var client = new AppServerClient(command(CodexCommands.SessionArguments(options.Model, options.Effort)));
        try
        {
            var threadId = await CodexThread.StartAsync(client, options, instructions, cancellationToken);
            return new CodexSession(client, threadId);
        }
        catch
        {
            await client.DisposeAsync();
            throw;
        }
    }
}
