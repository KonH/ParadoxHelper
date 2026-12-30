using ParadoxHelper.Core;
using ParadoxHelper.Core.Diagnostics;
using ParadoxHelper.Eu5.Diagnostics;
using ParadoxHelper.Eu5.Install;
using ParadoxHelper.Eu5.Logs;
using ParadoxHelper.Eu5.Runtime;
using ParadoxHelper.Eu5.Saves;

namespace ParadoxHelper.Eu5;

public sealed class Eu5Plugin : IGamePlugin, IConfigurablePlugin
{
    private readonly object gate = new();
    private readonly string logsDirectory;
    private readonly IEu5ProcessDetector processDetector;
    private readonly Eu5GameStateReader gameState;

    public Eu5Plugin() : this(new RakalyRunner()) { }

    private Eu5Plugin(RakalyRunner rakaly) : this(new Eu5SnapshotService(melt: rakaly.Melt), rakaly: rakaly) { }

    public Eu5Plugin(Eu5SnapshotService snapshots, string? logsDirectory = null,
        IEu5ProcessDetector? processDetector = null, RakalyRunner? rakaly = null, Eu5GameFiles? gameFiles = null)
    {
        Snapshots = snapshots;
        Rakaly = rakaly ?? new RakalyRunner();
        GameFiles = gameFiles ?? new Eu5GameFiles();
        this.logsDirectory = logsDirectory ?? Eu5LogsPaths.LogsDirectory;
        this.processDetector = processDetector ?? new Eu5ProcessDetector();
        gameState = new Eu5GameStateReader(this.processDetector, Path.Combine(this.logsDirectory, "debug.log"));
        ConnectionChecks = [new Eu5SaveFolderConnectionCheck(), new Eu5LatestSaveAgeConnectionCheck(),
            new Eu5RakalyConnectionCheck(Rakaly), new RuntimeCheck("EU5 logs folder", () =>
                Directory.Exists(this.logsDirectory) ? new(CheckStatus.Ok, this.logsDirectory)
                    : new(CheckStatus.Failed, $"Logs folder not found: {this.logsDirectory}")),
            new RuntimeCheck("EU5 game files", () =>
            {
                try { return new(CheckStatus.Ok, GameFiles.Locate().Root); }
                catch (Eu5InstallException exception) { return new(CheckStatus.Warning, exception.Message); }
            }),
            new RuntimeCheck("EU5 game state", () =>
            {
                var state = GetGameState();
                return new(state.Running ? CheckStatus.Ok : CheckStatus.Warning, $"Process running: {state.Running}; phase: {state.Phase}");
            })];
    }

    public string Id => "eu5";
    public string DisplayName => "Europa Universalis V";
    public IReadOnlyList<IConnectionCheck> ConnectionChecks { get; }
    public Eu5SnapshotService Snapshots { get; }
    public RakalyRunner Rakaly { get; }
    public Eu5GameFiles GameFiles { get; }
    public IReadOnlyList<PluginSettingDefinition> Settings { get; } =
    [
        new(Eu5InstallLocator.SettingKey, "EU5 install folder",
            "Leave empty to find the Steam install. The app only reads game files; some advice needs them.")
    ];

    public (bool Running, Eu5GamePhase Phase) GetGameState()
    {
        lock (gate)
        {
            if (processDetector.IsRunning && !File.Exists(Path.Combine(logsDirectory, "debug.log")))
                throw new FileNotFoundException($"EU5 debug.log not found in '{logsDirectory}'. Wait for EU5 to initialize its logs.");
            gameState.Refresh();
            return (processDetector.IsRunning, gameState.Phase);
        }
    }

    public IReadOnlyList<GameLogEvent> GetRecentEvents(GameLogEventCategory? category, int limit)
    {
        var path = Path.Combine(logsDirectory, "game.log");
        if (!File.Exists(path))
            throw new FileNotFoundException($"EU5 game log not found: {path}. Start EU5 to create it.");
        return new GameLogReader(path).ReadNewEvents().Reverse()
            .Where(item => category is null || item.Category == category).Take(limit).ToArray();
    }

    private sealed class RuntimeCheck(string name, Func<CheckResult> run) : IConnectionCheck
    {
        public string Name => name;
        public Task<CheckResult> RunAsync(CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(run());
        }
    }
}
