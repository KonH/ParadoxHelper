using ParadoxHelper.Core;
using ParadoxHelper.Core.Agents;
using ParadoxHelper.Core.Diagnostics;
using PrivateDependency;

namespace GamePlugin;

public sealed class TestGamePlugin : PluginBase, IGamePlugin
{
    public string Id => "test-game";
    public string DisplayName => PluginName.Value;
    public IReadOnlyList<IConnectionCheck> ConnectionChecks => [];
}

public sealed class MissingConstructorAgent(string id) : IAgentPlugin
{
    public string Id => id;
    public string DisplayName => id;
    public IReadOnlyList<IConnectionCheck> ConnectionChecks => [];

    public Task<IAgentSession> StartSessionAsync(AgentSessionOptions options, CancellationToken cancellationToken)
        => throw new NotSupportedException();
}

public abstract class AbstractGamePlugin : IGamePlugin
{
    public abstract string Id { get; }
    public abstract string DisplayName { get; }
    public abstract IReadOnlyList<IConnectionCheck> ConnectionChecks { get; }
}

internal sealed class InternalGamePlugin : IGamePlugin
{
    public string Id => "internal";
    public string DisplayName => "Internal";
    public IReadOnlyList<IConnectionCheck> ConnectionChecks => [];
}
