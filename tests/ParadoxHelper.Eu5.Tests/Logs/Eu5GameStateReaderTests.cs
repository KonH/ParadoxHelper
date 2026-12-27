using ParadoxHelper.Eu5.Logs;

namespace ParadoxHelper.Eu5.Tests.Logs;

public sealed class Eu5GameStateReaderTests
{
    private sealed class StubProcessDetector(bool isRunning) : IEu5ProcessDetector
    {
        public bool IsRunning { get; set; } = isRunning;
    }

    [Fact]
    public void Reports_no_game_when_process_is_not_running()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Logs", "Fixtures", "debug_state_transitions.log");
        var reader = new Eu5GameStateReader(new StubProcessDetector(isRunning: false), path, new IncrementalLogTailer(path));

        reader.Refresh();

        Assert.Equal(Eu5GamePhase.NoGame, reader.Phase);
    }

    [Fact]
    public void Reports_in_game_when_process_running_and_debug_log_committed()
    {
        var fixture = Path.Combine(AppContext.BaseDirectory, "Logs", "Fixtures", "debug_state_transitions.log");
        var path = Path.Combine(Path.GetTempPath(), $"eu5-debug-{Guid.NewGuid():N}.log");
        File.WriteAllLines(path, File.ReadAllLines(fixture).Take(8));
        try
        {
            var reader = new Eu5GameStateReader(
                new StubProcessDetector(isRunning: true),
                path,
                new IncrementalLogTailer(path));
            reader.Refresh();
            Assert.Equal(Eu5GamePhase.InGame, reader.Phase);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Resets_parser_and_tailer_when_process_stops()
    {
        var path = Path.Combine(Path.GetTempPath(), $"eu5-debug-{Guid.NewGuid():N}.log");
        File.WriteAllText(path, "[20:00:13][pdx_transactions.cpp:209]: Commit MainMenu->Game took: 0.1 seconds\n");
        try
        {
            var process = new StubProcessDetector(isRunning: true);
            var tailer = new IncrementalLogTailer(path);
            var reader = new Eu5GameStateReader(process, path, tailer);
            reader.Refresh();
            Assert.Equal(Eu5GamePhase.InGame, reader.Phase);

            process.IsRunning = false;
            reader.Refresh();
            Assert.Equal(Eu5GamePhase.NoGame, reader.Phase);
            Assert.Equal(0, tailer.Offset);

            process.IsRunning = true;
            reader.Refresh();
            Assert.Equal(Eu5GamePhase.InGame, reader.Phase);
        }
        finally
        {
            File.Delete(path);
        }
    }
}
