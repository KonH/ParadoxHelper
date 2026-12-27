using ParadoxHelper.Eu5.Logs;

namespace ParadoxHelper.Eu5.Tests.Logs;

[Trait("Category", "Integration")]
public sealed class Eu5LogsIntegrationTests
{
    private static readonly GameLogEventCategory[] RequiredCategories =
    [
        GameLogEventCategory.WarDeclared,
        GameLogEventCategory.Colonisation,
        GameLogEventCategory.Exploration,
        GameLogEventCategory.CivilWar,
        GameLogEventCategory.Revolt,
        GameLogEventCategory.NewYear,
        GameLogEventCategory.Religion,
    ];

    [Fact]
    public void Parses_real_game_and_debug_logs_through_tailers_without_errors()
    {
        var logsDirectory = Eu5LogsPaths.LogsDirectory;
        Assert.True(
            Directory.Exists(logsDirectory),
            $"EU5 logs directory was not found: {logsDirectory}");

        var gameLog = Eu5LogsPaths.GameLogPath;
        var debugLog = Eu5LogsPaths.DebugLogPath;
        Assert.True(File.Exists(gameLog), $"Missing game log: {gameLog}");
        Assert.True(File.Exists(debugLog), $"Missing debug log: {debugLog}");

        var gameTailer = new IncrementalLogTailer(gameLog);
        var gameParser = new GameLogLineParser();
        var gameEvents = new List<GameLogEvent>();
        LogTailReadResult gameRead;
        do
        {
            gameRead = gameTailer.ReadNewLines();
            if (gameRead.Restarted)
                gameParser = new GameLogLineParser();

            gameEvents.AddRange(gameParser.ParsePhysicalLines(gameRead.Lines));
        }
        while (gameRead.Lines.Count > 0);

        var debugTailer = new IncrementalLogTailer(debugLog);
        var stateParser = new DebugLogStateParser();
        LogTailReadResult debugRead;
        do
        {
            debugRead = debugTailer.ReadNewLines();
            if (debugRead.Restarted)
                stateParser = new DebugLogStateParser();

            stateParser.ApplyLines(debugRead.Lines);
        }
        while (debugRead.Lines.Count > 0);

        Assert.NotEmpty(gameEvents);
        foreach (var category in RequiredCategories)
            Assert.Contains(category, gameEvents.Select(e => e.Category));

        var physicalLineCount = PhysicalLineCount(gameLog);
        var physicalLinesInEvents = gameEvents.Sum(e => e.RawText.Split('\n').Length);
        Assert.Equal(physicalLineCount, physicalLinesInEvents);

        Assert.True(
            stateParser.Phase is Eu5GamePhase.MainMenu or Eu5GamePhase.Loading or Eu5GamePhase.InGame,
            $"Unexpected debug.log phase: {stateParser.Phase}");
    }

    private static int PhysicalLineCount(string path)
    {
        var tailer = new IncrementalLogTailer(path);
        var count = 0;
        while (true)
        {
            var read = tailer.ReadNewLines();
            count += read.Lines.Count;
            if (read.Lines.Count == 0)
                break;
        }

        return count;
    }
}