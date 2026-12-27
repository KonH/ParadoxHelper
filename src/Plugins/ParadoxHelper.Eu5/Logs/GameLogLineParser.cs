using System.Text.RegularExpressions;

namespace ParadoxHelper.Eu5.Logs;

public sealed partial class GameLogLineParser
{
    [GeneratedRegex(@"^\[\d{2}:\d{2}:\d{2}\]\[[^\]]+\]: (.*)$")]
    private static partial Regex LogMessageRegex();

    [GeneratedRegex(@"^\[\d{2}:\d{2}:\d{2}\]\[")]
    private static partial Regex TimestampLineRegex();

    private int? _knownYear;

    public void Reset() => _knownYear = null;

    public IReadOnlyList<GameLogEvent> ParsePhysicalLines(IEnumerable<string> physicalLines)
    {
        var events = new List<GameLogEvent>();
        foreach (var physicalLine in physicalLines)
        {
            var line = physicalLine.TrimEnd('\0');
            if (TimestampLineRegex().IsMatch(line))
            {
                events.Add(ParseTimestampedLine(line));
                continue;
            }

            if (events.Count == 0)
            {
                events.Add(new GameLogEvent(GameLogEventCategory.General, line, null, _knownYear));
                continue;
            }

            var previous = events[^1];
            events[^1] = previous with { RawText = previous.RawText + Environment.NewLine + line };
        }

        return events;
    }

    private GameLogEvent ParseTimestampedLine(string line)
    {
        var message = ExtractMessage(line) ?? line;
        var category = Classify(message, out var date);
        if (category == GameLogEventCategory.NewYear)
        {
            _knownYear = date!.Value.Year;
        }
        else if (category == GameLogEventCategory.Religion && date is { } religionDate)
        {
            _knownYear = religionDate.Year;
        }

        return new GameLogEvent(category, line, date, _knownYear);
    }

    private static string? ExtractMessage(string line)
    {
        var match = LogMessageRegex().Match(line);
        return match.Success ? match.Groups[1].Value : null;
    }

    private GameLogEventCategory Classify(string message, out GameDate? date)
    {
        date = null;

        if (message.StartsWith("WAR:", StringComparison.Ordinal))
            return GameLogEventCategory.WarDeclared;

        if (message.StartsWith("COLONISATION:", StringComparison.Ordinal))
            return GameLogEventCategory.Colonisation;

        if (message.StartsWith("EXPLORATION:", StringComparison.Ordinal))
            return GameLogEventCategory.Exploration;

        if (message.StartsWith("NEW YEAR:", StringComparison.Ordinal))
        {
            if (!GameDate.TryParseFromNewYear(message, out var parsed))
                throw new FormatException($"Failed to parse game date from NEW YEAR line: {message}");

            date = parsed;
            return GameLogEventCategory.NewYear;
        }

        if (message.StartsWith("Religion:", StringComparison.Ordinal))
        {
            if (message.Contains(" on ", StringComparison.Ordinal))
            {
                if (!GameDate.TryParseFromReligionLine(message, out var parsed))
                    throw new FormatException($"Failed to parse game date from religion line: {message}");

                date = parsed;
            }

            return GameLogEventCategory.Religion;
        }

        if (message.StartsWith("CIVIL WAR:", StringComparison.Ordinal))
            return GameLogEventCategory.CivilWar;

        if (message.StartsWith("REVOLT:", StringComparison.Ordinal))
            return GameLogEventCategory.Revolt;

        // Expedition waypoint failures and savegame repair lines remain General.
        return GameLogEventCategory.General;
    }
}
