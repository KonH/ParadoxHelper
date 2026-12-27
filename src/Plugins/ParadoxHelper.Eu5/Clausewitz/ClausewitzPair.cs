namespace ParadoxHelper.Eu5.Clausewitz;

public readonly struct ClausewitzPair
{
    public ClausewitzPair(string? key, ClausewitzNode value)
    {
        Key = key;
        KeyNode = null;
        Value = value;
    }

    public ClausewitzPair(ClausewitzNode keyNode, ClausewitzNode value)
    {
        Key = null;
        KeyNode = keyNode;
        Value = value;
    }

    public string? Key { get; }
    public ClausewitzNode? KeyNode { get; }
    public ClausewitzNode Value { get; }
}
