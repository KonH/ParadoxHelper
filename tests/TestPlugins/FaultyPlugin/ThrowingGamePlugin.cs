using ParadoxHelper.Core;
using ParadoxHelper.Core.Diagnostics;

namespace FaultyPlugin;

public sealed class ThrowingGamePlugin : IGamePlugin
{
    public ThrowingGamePlugin() => throw new InvalidOperationException("Constructor failed deliberately.");
    public string Id => "faulty";
    public string DisplayName => "Faulty";
    public IReadOnlyList<IConnectionCheck> ConnectionChecks => [];
}
