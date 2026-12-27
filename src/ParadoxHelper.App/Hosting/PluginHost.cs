using ParadoxHelper.Core;
using ParadoxHelper.Core.Agents;
using ParadoxHelper.Core.Plugins;
using ParadoxHelper.Ui;

namespace ParadoxHelper.App.Hosting;

public sealed record GameRegistration(IGamePlugin Plugin, IGameUi? Ui);
public sealed record PluginProblem(string Source, string Message);

public sealed class PluginHost
{
    private readonly List<PluginProblem> problems = [];
    public IReadOnlyList<GameRegistration> Games { get; }
    public IReadOnlyList<IAgentPlugin> Agents { get; }
    public IReadOnlyList<IPlugin> Plugins { get; }
    public IReadOnlyList<PluginProblem> Problems => problems;
    public void ReportProblem(string source, Exception error) => problems.Add(new(source, error.GetBaseException().Message));

    public PluginHost(IEnumerable<string> roots)
    {
        var games = new List<IGamePlugin>();
        var agents = new List<IAgentPlugin>();
        var views = new List<IGameUi>();
        foreach (var result in PluginLoader.Load(roots, loadUiAssemblies: true))
        {
            if (result is FailedPlugin failed)
            {
                problems.Add(new(failed.Directory, failed.ErrorMessage));
                continue;
            }

            var loaded = (LoadedPlugin)result;
            var previousCount = games.Count + agents.Count + views.Count;
            var previousProblems = problems.Count;
            Load(games);
            Load(agents);
            Load(views);
            if (games.Count + agents.Count + views.Count == previousCount && problems.Count == previousProblems)
                problems.Add(new(loaded.Directory, "No plugin entry types are implemented in these assemblies."));

            void Load<T>(List<T> instances) where T : class
            {
                try { instances.AddRange(loaded.CreateInstances<T>()); }
                catch (Exception error) { problems.Add(new(loaded.Directory, $"{typeof(T).Name}: {error.GetBaseException().Message}")); }
            }
        }

        var duplicateIds = games.Cast<IPlugin>().Concat(agents).GroupBy(plugin => plugin.Id, StringComparer.Ordinal)
            .Where(group => group.Count() > 1).Select(group => group.Key).ToHashSet(StringComparer.Ordinal);
        foreach (var id in duplicateIds)
            problems.Add(new(id, "Duplicate plugin instance id."));
        games.RemoveAll(game => duplicateIds.Contains(game.Id));
        agents.RemoveAll(agent => duplicateIds.Contains(agent.Id));
        var registrations = new List<GameRegistration>();
        foreach (var game in games)
        {
            var matches = views.Where(view => view.GameId == game.Id).ToArray();
            if (matches.Length != 1)
                problems.Add(new(game.Id, matches.Length == 0 ? "Game UI is missing." : "Multiple game UIs match this game."));
            registrations.Add(new(game, matches.Length == 1 ? matches[0] : null));
        }
        foreach (var view in views.Where(view => games.All(game => game.Id != view.GameId)))
            problems.Add(new(view.GameId, "Game UI has no matching game plugin."));

        Games = registrations;
        Agents = agents;
        Plugins = games.Cast<IPlugin>().Concat(agents).ToArray();
    }
}
