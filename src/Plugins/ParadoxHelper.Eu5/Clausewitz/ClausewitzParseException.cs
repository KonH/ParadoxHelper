namespace ParadoxHelper.Eu5.Clausewitz;

public sealed class ClausewitzParseException : Exception
{
    public ClausewitzParseException(string message, int line, int column)
        : base($"{message} (line {line}, column {column})")
    {
        Line = line;
        Column = column;
    }

    public int Line { get; }
    public int Column { get; }
}
