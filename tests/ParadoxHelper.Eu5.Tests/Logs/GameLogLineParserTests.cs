using ParadoxHelper.Eu5.Logs;

namespace ParadoxHelper.Eu5.Tests.Logs;

public sealed class GameLogLineParserTests
{
    private static IReadOnlyList<string> FixtureLines =>
        File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "Logs", "Fixtures", "game_events.log"));

    [Fact]
    public void Parses_each_known_category_and_keeps_unknown_as_general()
    {
        var parser = new GameLogLineParser();
        var events = parser.ParseLines(FixtureLines);

        Assert.Equal(GameLogEventCategory.Colonisation, events[0].Category);
        Assert.Equal(GameLogEventCategory.Exploration, events[1].Category);
        Assert.Equal(GameLogEventCategory.NewYear, events[2].Category);
        Assert.Equal(new GameDate(1527), events[2].GameDate);
        Assert.Equal(GameLogEventCategory.WarDeclared, events[3].Category);
        Assert.Equal(new GameDate(1527), events[3].GameDate);
        Assert.Equal(GameLogEventCategory.CivilWar, events[4].Category);
        Assert.Equal(GameLogEventCategory.Religion, events[5].Category);
        Assert.Equal(new GameDate(1530, 1, 1), events[5].GameDate);
        Assert.Equal(GameLogEventCategory.General, events[6].Category);
        Assert.Equal(GameLogEventCategory.General, events[7].Category);
        Assert.All(events, e => Assert.False(string.IsNullOrWhiteSpace(e.RawText)));
    }

    [Theory]
    [InlineData(GameLogEventCategory.WarDeclared)]
    [InlineData(GameLogEventCategory.Colonisation)]
    [InlineData(GameLogEventCategory.Exploration)]
    [InlineData(GameLogEventCategory.NewYear)]
    [InlineData(GameLogEventCategory.Religion)]
    [InlineData(GameLogEventCategory.CivilWar)]
    public void Fixture_contains_category(GameLogEventCategory category) =>
        Assert.Contains(category, FixtureLines.Select(l => new GameLogLineParser().ParseLine(l).Category));
}