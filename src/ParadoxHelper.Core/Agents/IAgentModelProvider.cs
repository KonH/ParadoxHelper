namespace ParadoxHelper.Core.Agents;

/// <summary>Optional capability of an <see cref="IAgentPlugin"/> that lets the user pick a model and effort.</summary>
public interface IAgentModelProvider
{
    /// <summary>Asks the agent what it offers now. Failures surface as exceptions.</summary>
    Task<AgentModelCatalog> ListModelsAsync(CancellationToken cancellationToken);
}

/// <param name="Default">
/// What the agent runs when no model is passed. Only its name and efforts are used; it need not be listed in <paramref name="Models"/>.
/// </param>
public sealed record AgentModelCatalog(AgentModel Default, IReadOnlyList<AgentModel> Models);

/// <param name="Id">Value passed back as <see cref="AgentSessionOptions.Model"/>.</param>
/// <param name="Efforts">The agent's own effort values, shown and passed verbatim; empty when the model has no effort choice.</param>
public sealed record AgentModel(string Id, string DisplayName, IReadOnlyList<string> Efforts);
