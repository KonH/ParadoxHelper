using ParadoxHelper.Eu5.Clausewitz;

namespace ParadoxHelper.Eu5.Snapshot;

internal sealed class Eu5ClausewitzScan
{
    private readonly ClausewitzReader _reader;

    public Eu5ClausewitzScan(ClausewitzReader reader)
    {
        _reader = reader;
    }

    public int Line => _reader.Line;
    public int Column => _reader.Column;

    public void SkipSavHeader()
    {
        var peek = _reader.PeekToken();
        if (peek.IsScalar && peek.Text.StartsWith("SAV", StringComparison.Ordinal))
        {
            _reader.ReadToken();
        }
    }

    public bool TryReadTopLevelKey(out string key)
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
        ExpectOperator();
        return true;
    }

    public void SkipValue() => _reader.SkipValue();

    public void ExpectOperator()
    {
        var op = _reader.ReadToken();
        if (!op.IsOperator)
        {
            throw Error($"Expected '=', got {op.Kind}");
        }
    }

    public bool IsNoneValue()
    {
        var peek = _reader.PeekToken();
        return peek.Kind == ClausewitzTokenKind.Unquoted && peek.Text == "none";
    }

    public void ReadObject(
        Action<string> onMember,
        Action<string>? onUnkeyedScalar = null,
        Action? onUnkeyedObject = null)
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
                    SkipValue();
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
                _reader.ReadToken();
                onMember(token.Text);
            }
            else
            {
                onUnkeyedScalar?.Invoke(token.Text);
            }
        }
    }

    public bool NextIsObject() => _reader.PeekToken().Kind == ClausewitzTokenKind.OpenBrace;

    public string? ReadOptionalScalar()
    {
        if (NextIsObject())
        {
            SkipValue();
            return null;
        }

        return ReadScalar();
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

    public string ReadScalarOrNamedObject()
    {
        if (!NextIsObject())
        {
            return ReadScalar();
        }

        var name = "";
        ReadObject(key =>
        {
            if (key == "name" && !NextIsObject())
            {
                name = ReadScalar();
            }
            else
            {
                SkipValue();
            }
        });
        return name;
    }

    public bool TryParseInt(string text, out int value) =>
        int.TryParse(text, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out value);

    public bool TryParseDouble(string text, out double value) =>
        double.TryParse(text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out value);

    public int? ReadIntOrNull()
    {
        if (NextIsObject())
        {
            SkipValue();
            return null;
        }

        var text = ReadScalar();
        return TryParseInt(text, out var value) ? value : null;
    }

    public double? ReadDoubleOrNull()
    {
        if (NextIsObject())
        {
            SkipValue();
            return null;
        }

        var text = ReadScalar();
        return TryParseDouble(text, out var value) ? value : null;
    }

    public int ReadInt()
    {
        var value = ReadIntOrNull();
        if (value is null)
        {
            throw Error("Expected integer");
        }

        return value.Value;
    }

    public double ReadDouble()
    {
        var value = ReadDoubleOrNull();
        if (value is null)
        {
            throw Error("Expected number");
        }

        return value.Value;
    }

    public bool ReadYesNo()
    {
        if (NextIsObject())
        {
            SkipValue();
            return false;
        }

        var text = ReadScalar();
        return text is "yes" or "YES" or "true";
    }

    public int CountUnkeyedScalarsInObject()
    {
        var count = 0;
        ReadObject(_ => SkipValue(), _ => count++);
        return count;
    }

    public List<Eu5NamedAmount> ReadNamedAmounts()
    {
        var list = new List<Eu5NamedAmount>();
        ReadObject(key =>
        {
            var amount = ReadDoubleOrNull();
            if (amount is { } value)
            {
                list.Add(new Eu5NamedAmount(key, value));
            }
            else
            {
                SkipValue();
            }
        });
        return list;
    }

    public Dictionary<int, string> ReadIntToScalarMap()
    {
        var map = new Dictionary<int, string>();
        ReadObject(key =>
        {
            if (TryParseInt(key, out var id))
            {
                map[id] = ReadScalar();
            }
            else
            {
                SkipValue();
            }
        });
        return map;
    }

    public ClausewitzParseException Error(string message) => new(message, _reader.Line, _reader.Column);
}
