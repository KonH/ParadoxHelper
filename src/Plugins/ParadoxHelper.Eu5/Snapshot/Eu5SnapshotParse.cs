using System.Globalization;
using ParadoxHelper.Eu5.Clausewitz;

namespace ParadoxHelper.Eu5.Snapshot;

internal sealed class Eu5SnapshotParse
{
    private readonly ClausewitzReader _reader;

    public Eu5SnapshotParse(ClausewitzReader reader) => _reader = reader;

    public ClausewitzReader Reader => _reader;

    public void SkipSavHeader()
    {
        var peek = _reader.PeekToken();
        if (peek.IsScalar && peek.Text.StartsWith("SAV", StringComparison.Ordinal))
        {
            _reader.ReadToken();
        }
    }

    public bool TryTopLevel(out string key)
    {
        var peek = _reader.PeekToken();
        if (peek.Kind == ClausewitzTokenKind.End)
        {
            key = "";
            return false;
        }

        if (!peek.IsScalar)
        {
            throw Error($"Expected top-level key, got {peek.Kind}");
        }

        key = _reader.ReadToken().Text;
        ReadEquals();
        return true;
    }

    public void Skip() => _reader.SkipValue();

    public bool IsNone()
    {
        var peek = _reader.PeekToken();
        return peek.Kind == ClausewitzTokenKind.Unquoted && peek.Text == "none";
    }

    public ClausewitzNode Value() => _reader.ReadValue();

    public void ReadObject(Action<string> onMember, Action<string>? onUnkeyedScalar = null, Action? onUnkeyedObject = null)
    {
        var open = _reader.ReadToken();
        if (open.Kind == ClausewitzTokenKind.Unquoted && open.Text == "none")
        {
            return;
        }

        if (open.Kind != ClausewitzTokenKind.OpenBrace)
        {
            throw Error($"Expected '{{', got {open.Kind}");
        }

        while (true)
        {
            var token = _reader.PeekToken();
            if (token.Kind == ClausewitzTokenKind.CloseBrace)
            {
                _reader.ReadToken();
                return;
            }

            if (token.Kind == ClausewitzTokenKind.End)
            {
                throw Error("Unclosed '{'");
            }

            if (token.Kind == ClausewitzTokenKind.OpenBrace)
            {
                if (onUnkeyedObject is null)
                {
                    Skip();
                }
                else
                {
                    onUnkeyedObject();
                }

                continue;
            }

            if (!token.IsScalar)
            {
                throw Error($"Unexpected {token.Kind} inside object");
            }

            _reader.ReadToken();
            var next = _reader.PeekToken();
            if (next.IsOperator)
            {
                ReadEquals();
                onMember(token.Text);
            }
            else
            {
                onUnkeyedScalar?.Invoke(token.Text);
            }
        }
    }

    public void ReadDatabase(Action<int, ClausewitzNode> onEntry) =>
        ReadDatabaseEntries(id => onEntry(id, Value()));

    public void ReadDatabaseEntries(Action<int> onEntry)
    {
        ReadObject(key =>
        {
            if (key != "database")
            {
                Skip();
                return;
            }

            ReadObject(idText =>
            {
                if (IsNone())
                {
                    Skip();
                    return;
                }

                onEntry(ParseInt(idText));
            });
        });
    }

    public string ReadScalar()
    {
        var token = _reader.ReadToken();
        if (!token.IsScalar)
        {
            throw Error($"Expected scalar, got {token.Kind}");
        }

        return token.Text;
    }

    public int ReadInt() => ParseInt(ReadScalar());

    public double ReadDouble() => ParseDouble(ReadScalar());

    public bool ReadYesNo()
    {
        var text = ReadScalar();
        if (text is "yes" or "YES")
        {
            return true;
        }

        if (text is "no" or "NO")
        {
            return false;
        }

        throw Error($"Expected yes or no, got '{text}'");
    }

    public int CountScalars()
    {
        var count = 0;
        ReadObject(_ => Skip(), _ => count++);
        return count;
    }

    public bool TryParseInt(string text, out int value) =>
        int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out value);

    public int ParseInt(string text)
    {
        if (!TryParseInt(text, out var value))
        {
            throw Error($"Expected integer, got '{text}'");
        }

        return value;
    }

    public double ParseDouble(string text)
    {
        if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value))
        {
            throw Error($"Expected number, got '{text}'");
        }

        return value;
    }

    public ClausewitzParseException Error(string message) => new(message, _reader.Line, _reader.Column);

    private void ReadEquals()
    {
        var op = _reader.ReadToken();
        if (op.Kind != ClausewitzTokenKind.Equals)
        {
            throw Error($"Expected '=', got {op.Kind}");
        }
    }
}

internal static class Eu5Nodes
{
    public static bool TryGet(this ClausewitzNode node, string key, out ClausewitzNode value)
    {
        value = null!;
        if (node.Kind != ClausewitzNodeKind.Object)
        {
            return false;
        }

        foreach (var pair in node.Pairs)
        {
            if (pair.Key == key)
            {
                value = pair.Value;
                return true;
            }
        }

        return false;
    }

    public static string? OptScalar(this ClausewitzNode node, string key, Eu5SnapshotParse parse)
    {
        if (!node.TryGet(key, out var child))
        {
            return null;
        }

        if (child.Kind != ClausewitzNodeKind.Scalar)
        {
            throw parse.Error($"Expected scalar for '{key}', got {child.Kind}");
        }

        return child.Scalar;
    }

    public static int? OptInt(this ClausewitzNode node, string key, Eu5SnapshotParse parse)
    {
        var text = node.OptScalar(key, parse);
        return text is null ? null : parse.ParseInt(text);
    }

    public static double? OptDouble(this ClausewitzNode node, string key, Eu5SnapshotParse parse)
    {
        var text = node.OptScalar(key, parse);
        return text is null ? null : parse.ParseDouble(text);
    }

    public static bool? OptYesNo(this ClausewitzNode node, string key, Eu5SnapshotParse parse)
    {
        var text = node.OptScalar(key, parse);
        if (text is null)
        {
            return null;
        }

        if (text is "yes" or "YES")
        {
            return true;
        }

        if (text is "no" or "NO")
        {
            return false;
        }

        throw parse.Error($"Expected yes or no for '{key}', got '{text}'");
    }

    public static IEnumerable<ClausewitzNode> Children(this ClausewitzNode node)
    {
        if (node.Kind == ClausewitzNodeKind.Array)
        {
            return node.Items;
        }

        if (node.Kind == ClausewitzNodeKind.Object)
        {
            return node.Pairs.Select(pair => pair.Value);
        }

        return [];
    }

    public static IReadOnlyList<Eu5NamedAmount> NamedAmounts(this ClausewitzNode node, Eu5SnapshotParse parse)
    {
        if (node.Kind != ClausewitzNodeKind.Object)
        {
            throw parse.Error($"Expected object of amounts, got {node.Kind}");
        }

        var list = new List<Eu5NamedAmount>();
        foreach (var pair in node.Pairs)
        {
            if (pair.Key is null)
            {
                continue;
            }

            if (pair.Value.Kind != ClausewitzNodeKind.Scalar)
            {
                throw parse.Error($"Expected number for '{pair.Key}', got {pair.Value.Kind}");
            }

            list.Add(new Eu5NamedAmount(pair.Key, parse.ParseDouble(pair.Value.Scalar)));
        }

        return list;
    }
}
