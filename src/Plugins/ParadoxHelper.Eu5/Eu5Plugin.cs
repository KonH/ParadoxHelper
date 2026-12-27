using ParadoxHelper.Core;
using ParadoxHelper.Core.Diagnostics;
using ParadoxHelper.Eu5.Diagnostics;
using ParadoxHelper.Eu5.Logs;
using ParadoxHelper.Eu5.Runtime;
using ParadoxHelper.Eu5.Saves;

namespace ParadoxHelper.Eu5;

public sealed class Eu5Plugin : IGamePlugin
{
    private readonly object gate = new();
    public Eu5Plugin() : this(new Eu5SnapshotService()) { }

    public Eu5Plugin(Eu5SnapshotService snapshots, string? logsDirectory = null,
        IEu5ProcessDetector? processDetector = null, RakalyRunner? rakaly = null)
    {
        Snapshots = snapshots;
        LogsDirectory = logsDirectory ?? Eu5LogsPaths.LogsDirectory;
        ProcessDetector = processDetector ?? new Eu5ProcessDetector();
        Rakaly = rakaly ?? new RakalyRunner();
        GameState = new Eu5GameStateReader(ProcessDetector, Path.Combine(LogsDirectory, "debug.log"));
        GameLog = new GameLogReader(Path.Combine(LogsDirectory, "game.log"));
        ConnectionChecks = [new Eu5SaveFolderConnectionCheck(), new Eu5LatestSaveAgeConnectionCheck(),
            new Eu5RakalyConnectionCheck(Rakaly), new RuntimeCheck("EU5 logs folder", () =>
                Directory.Exists(LogsDirectory) ? new(CheckStatus.Ok, LogsDirectory)
                    : new(CheckStatus.Failed, $"Logs folder not found: {LogsDirectory}")),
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
    public string LogsDirectory { get; }
    public RakalyRunner Rakaly { get; }
    public IEu5ProcessDetector ProcessDetector { get; }
    public Eu5GameStateReader GameState { get; }
    public GameLogReader GameLog { get; private set; }

    public (bool Running, Eu5GamePhase Phase) GetGameState()
    {
        lock (gate)
        {
            if (ProcessDetector.IsRunning && !File.Exists(Path.Combine(LogsDirectory, "debug.log")))
                throw new FileNotFoundException($"EU5 debug.log not found in '{LogsDirectory}'. Wait for EU5 to initialize its logs.");
            GameState.Refresh();
            return (ProcessDetector.IsRunning, GameState.Phase);
        }
    }

    public IReadOnlyList<GameLogEvent> GetRecentEvents(GameLogEventCategory? category, int limit)
    {
        lock (gate)
        {
            var path = Path.Combine(LogsDirectory, "game.log");
            if (!File.Exists(path))
                throw new FileNotFoundException($"EU5 game log not found: {path}. Start EU5 to create it.");
            GameLog = new GameLogReader(path);
            return GameLog.ReadNewEvents().Reverse()
                .Where(item => category is null || item.Category == category).Take(limit).ToArray();
        }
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
