namespace ParadoxHelper.Core.Agents;

public interface IAgentPlugin : IPlugin
{
    Task<IAgentSession> StartSessionAsync(AgentSessionOptions options, CancellationToken cancellationToken);
}
