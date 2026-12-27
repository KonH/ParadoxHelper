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
    public void Detects_loading_when_entering_game_from_main_menu()
    {
        var parser = new DebugLogStateParser();
        var lines = File.ReadAllLines(FixturePath);

        parser.ApplyLines(lines.Take(5));
        Assert.Equal(Eu5GamePhase.Loading, parser.Phase);
    }

    [Fact]
    public void Detects_in_game_after_main_menu_to_game_commit()
    {
        var parser = new DebugLogStateParser();
        var lines = File.ReadAllLines(FixturePath);

        parser.ApplyLines(lines.Take(6));
        Assert.Equal(Eu5GamePhase.InGame, parser.Phase);
    }

    [Fact]
    public void Returns_to_main_menu_after_exiting_game()
    {
        var parser = new DebugLogStateParser();
        parser.ApplyLines(File.ReadAllLines(FixturePath));
        Assert.Equal(Eu5GamePhase.MainMenu, parser.Phase);
    }
}