namespace ParadoxHelper.Eu5.Clausewitz;

public sealed class ClausewitzNode
{
    private static readonly ClausewitzNode[] EmptyItems = [];
    private static readonly ClausewitzPair[] EmptyPairs = [];

    private ClausewitzNode(
        ClausewitzNodeKind kind,
        string scalar,
        IReadOnlyList<ClausewitzNode> items,
        IReadOnlyList<ClausewitzPair> pairs)
    {
        Kind = kind;
        Scalar = scalar;
        Items = items;
        Pairs = pairs;
    }

    public ClausewitzNodeKind Kind { get; }
    public string Scalar { get; }
    public IReadOnlyList<ClausewitzNode> Items { get; }
    public IReadOnlyList<ClausewitzPair> Pairs { get; }

    public static ClausewitzNode CreateScalar(string value) =>
        new(ClausewitzNodeKind.Scalar, value, EmptyItems, EmptyPairs);

    public static ClausewitzNode CreateArray(IReadOnlyList<ClausewitzNode> items) =>
        new(ClausewitzNodeKind.Array, "", items, EmptyPairs);

    public static ClausewitzNode CreateObject(IReadOnlyList<ClausewitzPair> pairs) =>
        new(ClausewitzNodeKind.Object, "", EmptyItems, pairs);

    public ClausewitzNode Get(string key)
    {
        ArgumentNullException.ThrowIfNull(key);
        if (Kind != ClausewitzNodeKind.Object)
        {
            throw new InvalidOperationException($"Node is {Kind}, not Object.");
        }

        foreach (var pair in Pairs)
        {
            if (pair.Key == key)
            {
                return pair.Value;
            }
        }

        throw new KeyNotFoundException($"Key '{key}' was not found.");
    }
}
