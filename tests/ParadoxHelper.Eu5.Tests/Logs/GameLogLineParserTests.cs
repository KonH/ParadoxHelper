using ParadoxHelper.Eu5.Logs;

namespace ParadoxHelper.Eu5.Tests.Logs;

public sealed class GameLogLineParserTests
{
    private static IReadOnlyList<string> FixtureLines =>
        File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "Logs", "Fixtures", "game_events.log"));

    [Fact]
    public void Parses_each_known_category_with_explicit_dates_and_known_year_only()
    {
        var parser = new GameLogLineParser();
        var events = parser.ParsePhysicalLines(FixtureLines);

        Assert.Equal(9, events.Count);
        Assert.Equal(GameLogEventCategory.Colonisation, events[0].Category);
        Assert.Null(events[0].Date);
        Assert.Null(events[0].KnownYear);

        Assert.Equal(GameLogEventCategory.Exploration, events[1].Category);

        Assert.Equal(GameLogEventCategory.NewYear, events[2].Category);
        Assert.Equal(GameDate.FromYear(1527), events[2].Date);
        Assert.Equal(1527, events[2].KnownYear);

        Assert.Equal(GameLogEventCategory.WarDeclared, events[3].Category);
        Assert.Null(events[3].Date);
        Assert.Equal(1527, events[3].KnownYear);

        Assert.Equal(GameLogEventCategory.CivilWar, events[4].Category);
        Assert.Equal(GameLogEventCategory.Religion, events[5].Category);
        Assert.Equal(new GameDate(1530, 1, 1), events[5].Date);
        Assert.Equal(1530, events[5].KnownYear);

        Assert.Equal(GameLogEventCategory.Revolt, events[6].Category);
        Assert.Equal(GameLogEventCategory.General, events[7].Category);
        Assert.Equal(GameLogEventCategory.General, events[8].Category);
        Assert.Contains(Environment.NewLine, events[8].RawText);
        Assert.All(events, e => Assert.False(string.IsNullOrWhiteSpace(e.RawText)));
    }

    [Fact]
    public void Throws_when_new_year_date_is_malformed()
    {
        var parser = new GameLogLineParser();
        var line = "[20:40:51][gamestate.cpp:1005]: NEW YEAR: abc";

        Assert.Throws<FormatException>(() => parser.ParsePhysicalLines([line]));
    }

    [Fact]
    public void Covers_every_game_log_event_category()
    {
        var categories = Enum.GetValues<GameLogEventCategory>();
        var seen = new GameLogLineParser()
            .ParsePhysicalLines(FixtureLines)
            .Select(e => e.Category)
            .Distinct()
            .ToHashSet();

        foreach (var category in categories)
            Assert.Contains(category, seen);
    }
}
