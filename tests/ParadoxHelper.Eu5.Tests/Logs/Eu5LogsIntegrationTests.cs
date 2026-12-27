using ParadoxHelper.Eu5.Logs;

namespace ParadoxHelper.Eu5.Tests.Logs;

[Trait("Category", "Integration")]
public sealed class Eu5LogsIntegrationTests
{
    [Fact]
    public void Parses_real_game_and_debug_logs_without_errors()
    {
        var logsDirectory = Eu5LogsPaths.LogsDirectory;
        Assert.True(
            Directory.Exists(logsDirectory),
            $"EU5 logs directory was not found: {logsDirectory}");

        var gameLog = Eu5LogsPaths.GameLogPath;
        var debugLog = Eu5LogsPaths.DebugLogPath;
        Assert.True(File.Exists(gameLog), $"Missing game log: {gameLog}");
        Assert.True(File.Exists(debugLog), $"Missing debug log: {debugLog}");

        var gameLines = File.ReadAllLines(gameLog);
        var gameParser = new GameLogLineParser();
        var events = gameParser.ParseLines(gameLines);
        Assert.NotEmpty(events);

        var stateParser = new DebugLogStateParser();
        stateParser.ApplyLines(File.ReadAllLines(debugLog));
        Assert.True(
            stateParser.Phase is Eu5GamePhase.MainMenu or Eu5GamePhase.Loading or Eu5GamePhase.InGame,
            $"Unexpected debug.log phase: {stateParser.Phase}");
    }
}