using ParadoxHelper.Core.Diagnostics;

namespace ParadoxHelper.Core;

public interface IPlugin
{
    string Id { get; }
    string DisplayName { get; }
    IReadOnlyList<IConnectionCheck> ConnectionChecks { get; }
}
