using ParadoxHelper.Eu5.Logs;

namespace ParadoxHelper.Eu5.Tests.Logs;

public sealed class DebugLogStateParserTests
{
    private static string FixturePath => Path.Combine(AppContext.BaseDirectory, "Logs", "Fixtures", "debug_state_transitions.log");

    [Fact]
    public void Detects_loading_during_startup_transitions()
    {
        var parser = new DebugLogStateParser();
        var lines = File.ReadAllLines(FixturePath);

        parser.ApplyLines(lines.Take(2));
        Assert.Equal(Eu5GamePhase.Loading, parser.Phase);
    }

    [Fact]
    public void Detects_main_menu_after_loading_screen_transition_completes()
    {
        var parser = new DebugLogStateParser();
        var lines = File.ReadAllLines(FixturePath);

        parser.ApplyLines(lines.Take(4));
        Assert.Equal(Eu5GamePhase.MainMenu, parser.Phase);
    }

    [Fact]
    public void Ignores_callback_and_started_lines_without_leaving_main_menu()
    {
        var parser = new DebugLogStateParser();
        var lines = File.ReadAllLines(FixturePath);

        parser.ApplyLines(lines.Take(4));
        parser.ApplyLines(lines.Skip(5).Take(2));
        Assert.Equal(Eu5GamePhase.MainMenu, parser.Phase);
    }

    [Theory]
    [InlineData("[19:59:31][pdx_transition_task.cpp:999]: Running Transition MainMenu->Game", Eu5GamePhase.Loading)]
    [InlineData("[19:59:31][pdx_transition_task.cpp:999]: Transition LoadingScreen->MainMenu took: 1 seconds", Eu5GamePhase.MainMenu)]
    [InlineData("[20:00:13][pdx_transactions.cpp:1]: Commit MainMenu->Game took: 1 seconds", Eu5GamePhase.InGame)]
    public void Detects_transitions_when_source_line_numbers_change(string line, Eu5GamePhase expected)
    {
        var parser = new DebugLogStateParser();
        if (expected == Eu5GamePhase.Loading)
            parser.ApplyLine("[19:59:31][pdx_transition_task.cpp:268]: Transition LoadingScreen->MainMenu took: 12.395181 seconds");

        parser.ApplyLine(line);
        Assert.Equal(expected, parser.Phase);
    }

    [Fact]
    public void Detects_in_game_after_commit_to_game()
    {
        var parser = new DebugLogStateParser();
        var lines = File.ReadAllLines(FixturePath);

        parser.ApplyLines(lines.Take(8));
        Assert.Equal(Eu5GamePhase.InGame, parser.Phase);
    }

    [Fact]
    public void Returns_to_main_menu_after_exiting_game()
    {
        var parser = new DebugLogStateParser();
        var lines = File.ReadAllLines(FixturePath);

        parser.ApplyLines(lines.Take(10));
        Assert.Equal(Eu5GamePhase.MainMenu, parser.Phase);
    }

    [Fact]
    public void Ends_in_loading_during_shutdown_sequence()
    {
        var parser = new DebugLogStateParser();
        parser.ApplyLines(File.ReadAllLines(FixturePath));
        Assert.Equal(Eu5GamePhase.Loading, parser.Phase);
    }
}
