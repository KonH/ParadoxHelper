using ParadoxHelper.Eu5.Logs;

namespace ParadoxHelper.Eu5.Tests.Logs;

public sealed class Eu5GameStateReaderTests
{
    private sealed class StubProcessDetector(bool isRunning) : IEu5ProcessDetector
    {
        public bool IsRunning { get; } = isRunning;
    }

    [Fact]
    public void Reports_no_game_when_process_is_not_running()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Logs", "Fixtures", "debug_state_transitions.log");
        var reader = new Eu5GameStateReader(new StubProcessDetector(isRunning: false));

        reader.Refresh(path);

        Assert.Equal(Eu5GamePhase.NoGame, reader.Phase);
    }

    [Fact]
    public void Reports_in_game_when_process_running_and_debug_log_committed()
    {
        var fixture = Path.Combine(AppContext.BaseDirectory, "Logs", "Fixtures", "debug_state_transitions.log");
        var path = Path.Combine(Path.GetTempPath(), $"eu5-debug-{Guid.NewGuid():N}.log");
        File.WriteAllLines(path, File.ReadAllLines(fixture).Take(6));
        try
        {
            var reader = new Eu5GameStateReader(new StubProcessDetector(isRunning: true), new IncrementalLogTailer());
            reader.Refresh(path);
            Assert.Equal(Eu5GamePhase.InGame, reader.Phase);
        }
        finally
        {
            File.Delete(path);
        }
    }
}