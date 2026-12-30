using System.Diagnostics;
using ParadoxHelper.Core.Agents;
using ParadoxHelper.Core.Diagnostics;

namespace ParadoxHelper.Agents.Codex;

public sealed class CodexAgentPlugin : IAgentPlugin
{
    private readonly Func<IReadOnlyList<string>, ProcessStartInfo> command;

    public CodexAgentPlugin() : this(arguments => AgentProcess.CreateStartInfo(CodexCommands.FindExecutable(), arguments, Path.GetTempPath())) { }

    internal CodexAgentPlugin(Func<IReadOnlyList<string>, ProcessStartInfo> command)
    {
        this.command = command;
        ConnectionChecks = [new CodexVersionCheck(command), new CodexLoginCheck(command)];
    }

    public string Id => "codex";
    public string DisplayName => "Codex";
    public IReadOnlyList<IConnectionCheck> ConnectionChecks { get; }

    public async Task<IAgentSession> StartSessionAsync(AgentSessionOptions options, CancellationToken cancellationToken)
    {
        if (!Directory.Exists(options.WorkingDirectory)) throw new DirectoryNotFoundException(options.WorkingDirectory);
        var instructions = CodexInstructions.Build(options.SkillsDirectory);
        var client = new AppServerClient(command(CodexCommands.AppServerArguments));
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
