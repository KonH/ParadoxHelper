namespace ParadoxHelper.Eu5.Logs;

public readonly record struct GameDate(int Year, int? Month, int? Day)
{
    public static GameDate FromYear(int year) => new(year, null, null);

    public static bool TryParseFromNewYear(string message, out GameDate date)
    {
        date = default;
        const string prefix = "NEW YEAR: ";
        if (!message.StartsWith(prefix, StringComparison.Ordinal))
            return false;

        if (!int.TryParse(message[prefix.Length..].Trim(), out var year))
            return false;

        date = FromYear(year);
        return true;
    }

    public static bool TryParseFromReligionLine(string message, out GameDate date)
    {
        date = default;
        const string onMarker = " on ";
        var onIndex = message.LastIndexOf(onMarker, StringComparison.Ordinal);
        if (onIndex < 0)
            return false;

        var dateText = message[(onIndex + onMarker.Length)..].Trim();
        return TryParseEuropeanDate(dateText, out date);
    }

    private static bool TryParseEuropeanDate(string text, out GameDate date)
    {
        date = default;
        var parts = text.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length != 3)
            return false;

        if (!int.TryParse(parts[0], out var day) || !int.TryParse(parts[2].TrimEnd(','), out var year))
            return false;

        var month = parts[1].TrimEnd(',') switch
        {
            "January" => 1,
            "February" => 2,
            "March" => 3,
            "April" => 4,
            "May" => 5,
            "June" => 6,
            "July" => 7,
            "August" => 8,
            "September" => 9,
            "October" => 10,
            "November" => 11,
            "December" => 12,
            _ => 0,
        };

        if (month == 0)
            return false;

        date = new GameDate(year, month, day);
        return true;
    }
}
