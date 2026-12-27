namespace ParadoxHelper.Eu5.Clausewitz;

public readonly struct ClausewitzPair
{
    public ClausewitzPair(string? key, ClausewitzNode value)
    {
        Key = key;
        Value = value;
    }

    public string? Key { get; }
    public ClausewitzNode Value { get; }
}
