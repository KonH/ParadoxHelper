namespace ParadoxHelper.Core.Agents;

public interface IAgentSession : IAsyncDisposable
{
    /// <summary>Sends a user message and streams the agent's turn. Failures surface as exceptions.</summary>
    IAsyncEnumerable<AgentEvent> SendAsync(string message, CancellationToken cancellationToken);
}
