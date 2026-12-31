using ParadoxHelper.Core;
using ParadoxHelper.Core.Agents;
using ParadoxHelper.Core.Plugins;
using ParadoxHelper.Ui;

namespace ParadoxHelper.App.Hosting;

public sealed record GameRegistration(IGamePlugin Plugin, IGameUi? Ui, IReadOnlyList<string> ExtensionProblems);
public sealed record PluginProblem(string Source, string Message);

public sealed class PluginHost
{
    private readonly List<PluginProblem> problems = [];
    public IReadOnlyList<GameRegistration> Games { get; }
    public IReadOnlyList<IAgentPlugin> Agents { get; }
    public IReadOnlyList<IPlugin> Plugins { get; }
    public IReadOnlyList<PluginProblem> Problems => problems;
    public IReadOnlyList<string> AttachedExtensions { get; }
    public void ReportProblem(string source, Exception error) => problems.Add(new(source, error.GetBaseException().Message));

    public PluginHost(IEnumerable<string> roots)
    {
        var games = new List<IGamePlugin>();
        var agents = new List<IAgentPlugin>();
        var views = new List<IGameUi>();
        var parents = new Dictionary<string, IReadOnlyList<IGamePlugin>>(StringComparer.OrdinalIgnoreCase);
        var rejected = new List<(string Parent, string Message)>();
        var attached = new List<string>();
        foreach (var result in PluginLoader.Load(roots, loadUiAssemblies: true))
        {
            if (result is FailedPlugin failed)
            {
                problems.Add(new(failed.Directory, failed.ErrorMessage));
                if (failed.Extends is { } failedParent)
                    rejected.Add((failedParent, failed.ErrorMessage));
                continue;
            }

            var loaded = (LoadedPlugin)result;
            if (loaded.Manifest.Extends is { } parent)
            {
                try
                {
                    loaded.AttachTo(parents.GetValueOrDefault(parent) ?? []);
                    attached.Add($"Extension '{loaded.Manifest.Id}' attached to '{parent}'.");
                }
                catch (Exception error)
                {
                    problems.Add(new(loaded.Directory, error.Message));
                    rejected.Add((parent, error.Message));
                }
                continue;
            }

            var previousCount = games.Count + agents.Count + views.Count;
            var previousProblems = problems.Count;
            var previousGames = games.Count;
            Load(games);
            parents[loaded.Manifest.Id] = games.Skip(previousGames).ToArray();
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
            registrations.Add(new(game, matches.Length == 1 ? matches[0] : null,
                rejected.Where(item => parents.TryGetValue(item.Parent, out var own) && own.Contains(game))
                    .Select(item => item.Message).ToArray()));
        }
        foreach (var view in views.Where(view => games.All(game => game.Id != view.GameId)))
            problems.Add(new(view.GameId, "Game UI has no matching game plugin."));

        Games = registrations;
        AttachedExtensions = attached;
        Agents = agents;
        Plugins = games.Cast<IPlugin>().Concat(agents).ToArray();
    }
}
