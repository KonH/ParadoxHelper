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
        if (IsNone())
        {
            Skip();
            return;
        }

        _reader.ReadObject(onMember, onUnkeyedScalar, onUnkeyedObject);
    }

    public void ReadDatabase(Action<int, ClausewitzNode> onEntry) =>
        ReadDatabaseEntries(id => onEntry(id, Value()));

    public void ReadDatabaseEntries(Action<int> onEntry) => ReadDatabaseRows(idText => onEntry(ParseInt(idText)));

    /// <summary>For databases with ids above <see cref="int.MaxValue"/>, such as pops and regiments.</summary>
    public void ReadLargeDatabaseEntries(Action<uint> onEntry) => ReadDatabaseRows(idText => onEntry(ParseId(idText)));

    private void ReadDatabaseRows(Action<string> onEntry)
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

                onEntry(idText);
            });
        });
    }

    /// <summary>
    /// Like <see cref="ReadDatabase"/>, for totals where a skipped entry would give a wrong sum.
    /// Returns whether a <c>database</c> block is written.
    /// </summary>
    public bool ReadStrictDatabase(string manager, Action<ClausewitzNode> onEntry)
    {
        if (IsNone())
        {
            Skip();
            return false;
        }

        var seen = false;
        var found = false;
        void Reject() => throw Error($"{manager} database has an unkeyed entry");
        _reader.ReadObject(key =>
        {
            if (key != "database")
            {
                Skip();
                return;
            }

            if (seen)
            {
                throw Error($"{manager} has more than one database");
            }

            seen = true;
            if (IsNone())
            {
                Skip();
                return;
            }

            found = true;
            var ids = new HashSet<int>();
            _reader.ReadObject(idText =>
            {
                if (!TryParseInt(idText, out var id))
                {
                    throw Error($"{manager} entry id '{idText}' is not an integer");
                }

                if (!ids.Add(id))
                {
                    throw Error($"{manager} entry {id} appears more than once");
                }

                if (IsNone())
                {
                    Skip();
                    return;
                }

                var node = Value();
                if (node.Kind != ClausewitzNodeKind.Object)
                {
                    throw Error($"{manager} entry {idText} is not an object");
                }

                var fields = new HashSet<string?>();
                foreach (var pair in node.Pairs)
                {
                    if (pair.Key is null || !fields.Add(pair.Key))
                    {
                        throw Error($"{manager} entry {id} has an unkeyed or duplicate field '{pair.Key}'");
                    }
                }

                onEntry(node);
            }, _ => Reject(), Reject);
        }, _ => Reject(), Reject);
        return found;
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

    public uint ParseId(string text) =>
        uint.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var value) ? value : throw Error($"Expected id, got '{text}'");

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

    /// <summary>
    /// For numbers the game writes only when they are not zero: in a written block, a missing key is 0.
    /// See docs/eu5-save-format.md for the evidence.
    /// </summary>
    public static double NonZeroDouble(this ClausewitzNode node, string key, Eu5SnapshotParse parse) =>
        node.OptDouble(key, parse) ?? 0;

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
