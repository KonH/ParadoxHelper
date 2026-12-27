using System.Text.RegularExpressions;

namespace ParadoxHelper.Eu5.Logs;

public sealed partial class GameLogLineParser
{
    [GeneratedRegex(@"^\[\d{2}:\d{2}:\d{2}\]\[[^\]]+\]: (.*)$")]
    private static partial Regex LogMessageRegex();

    public GameDate? CurrentGameDate { get; private set; }

    public GameLogEvent ParseLine(string line)
    {
        var message = ExtractMessage(line) ?? line;
        var category = Classify(message, out var updatedDate);
        if (updatedDate is { } date)
            CurrentGameDate = date;

        return new GameLogEvent(category, line, CurrentGameDate);
    }

    public IReadOnlyList<GameLogEvent> ParseLines(IEnumerable<string> lines)
    {
        var events = new List<GameLogEvent>();
        foreach (var line in lines)
            events.Add(ParseLine(line));
        return events;
    }

    private static string? ExtractMessage(string line)
    {
        var match = LogMessageRegex().Match(line);
        return match.Success ? match.Groups[1].Value : null;
    }

    private GameLogEventCategory Classify(string message, out GameDate? updatedDate)
    {
        updatedDate = null;

        if (message.StartsWith("WAR:", StringComparison.Ordinal))
            return GameLogEventCategory.WarDeclared;

        if (message.StartsWith("COLONISATION:", StringComparison.Ordinal))
            return GameLogEventCategory.Colonisation;

        if (message.StartsWith("EXPLORATION:", StringComparison.Ordinal))
            return GameLogEventCategory.Exploration;

        if (message.StartsWith("NEW YEAR:", StringComparison.Ordinal))
        {
            if (GameDate.TryParseFromNewYear(message, out var date))
                updatedDate = date;
            return GameLogEventCategory.NewYear;
        }

        if (message.StartsWith("Religion:", StringComparison.Ordinal))
        {
            if (GameDate.TryParseFromReligionLine(message, out var date))
                updatedDate = date;
            return GameLogEventCategory.Religion;
        }

        if (message.StartsWith("CIVIL WAR:", StringComparison.Ordinal))
            return GameLogEventCategory.CivilWar;

        return GameLogEventCategory.General;
    }
}