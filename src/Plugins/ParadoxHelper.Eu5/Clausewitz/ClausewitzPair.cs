namespace ParadoxHelper.Eu5.Clausewitz;

public readonly struct ClausewitzPair
{
    public ClausewitzPair(string? key, ClausewitzNode value, ClausewitzTokenKind op = ClausewitzTokenKind.Equals)
    {
        Key = key;
        KeyNode = null;
        Value = value;
        Operator = op;
    }

    public ClausewitzPair(ClausewitzNode keyNode, ClausewitzNode value, ClausewitzTokenKind op = ClausewitzTokenKind.Equals)
    {
        Key = null;
        KeyNode = keyNode;
        Value = value;
        Operator = op;
    }

    public string? Key { get; }
    public ClausewitzNode? KeyNode { get; }
    public ClausewitzNode Value { get; }
    public ClausewitzTokenKind Operator { get; }
}
