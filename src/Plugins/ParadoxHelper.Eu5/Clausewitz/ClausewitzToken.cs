namespace ParadoxHelper.Eu5.Clausewitz;

public readonly struct ClausewitzToken
{
    public ClausewitzToken(ClausewitzTokenKind kind, string text, int line, int column)
    {
        Kind = kind;
        Text = text;
        Line = line;
        Column = column;
    }

    public ClausewitzTokenKind Kind { get; }
    public string Text { get; }
    public int Line { get; }
    public int Column { get; }

    public bool IsOperator => Kind is
        ClausewitzTokenKind.Equals or
        ClausewitzTokenKind.Less or
        ClausewitzTokenKind.Greater or
        ClausewitzTokenKind.LessOrEqual or
        ClausewitzTokenKind.GreaterOrEqual or
        ClausewitzTokenKind.NotEqual or
        ClausewitzTokenKind.QuestionEquals;

    public bool IsScalar => Kind is ClausewitzTokenKind.Unquoted or ClausewitzTokenKind.Quoted;
}
