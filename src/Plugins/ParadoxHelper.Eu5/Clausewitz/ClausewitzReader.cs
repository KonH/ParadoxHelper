using System.Diagnostics;
using System.Text;

namespace ParadoxHelper.Eu5.Clausewitz;

public sealed class ClausewitzReader : IDisposable
{
    private const int BufferSize = 64 * 1024;
    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    private readonly TextReader _reader;
    private readonly bool _ownsReader;
    private readonly char[] _buffer = new char[BufferSize];
    private readonly StringBuilder _text = new(256);

    private int _bufferLength;
    private int _bufferIndex;
    private int _line = 1;
    private int _column = 1;
    private bool _hasLookahead;
    private ClausewitzToken _lookahead;
    private bool _disposed;

    public ClausewitzReader(Stream stream, bool leaveOpen = false)
    {
        ArgumentNullException.ThrowIfNull(stream);
        _reader = new StreamReader(stream, Utf8, detectEncodingFromByteOrderMarks: true, BufferSize, leaveOpen);
        _ownsReader = true;
    }

    public ClausewitzReader(TextReader textReader, bool leaveOpen = false)
    {
        ArgumentNullException.ThrowIfNull(textReader);
        _reader = textReader;
        _ownsReader = !leaveOpen;
    }

    /// <summary>
    /// Accepts comparison operators between a key and its value and keeps them in <see cref="ClausewitzPair.Operator"/>.
    /// Game scripts use them; saves do not, so there they are an error.
    /// </summary>
    public bool AllowComparisons { get; init; }

    public int Line => _line;
    public int Column => _column;

    public ClausewitzToken PeekToken()
    {
        EnsureLookahead();
        return _lookahead;
    }

    public ClausewitzToken ReadToken()
    {
        EnsureLookahead();
        _hasLookahead = false;
        return _lookahead;
    }

    /// <summary>
    /// Skips the next value. Nested blocks are skipped by brace and quote balance only; inner tokens are not validated.
    /// </summary>
    public void SkipValue()
    {
        if (_hasLookahead)
        {
            var token = ReadToken();
            switch (token.Kind)
            {
                case ClausewitzTokenKind.Unquoted:
                case ClausewitzTokenKind.Quoted:
                    return;
                case ClausewitzTokenKind.OpenBrace:
                    SkipRestOfBlock();
                    return;
                case ClausewitzTokenKind.End:
                    throw new ClausewitzParseException("Unexpected end of input while skipping a value", token.Line, token.Column);
                default:
                    throw new ClausewitzParseException($"Unexpected {token.Kind} at start of value", token.Line, token.Column);
            }
        }

        SkipWhitespaceAndComments();
        var line = _line;
        var column = _column;
        var c = PeekChar();
        if (c < 0)
        {
            throw new ClausewitzParseException("Unexpected end of input while skipping a value", line, column);
        }

        if (c == '"')
        {
            SkipQuoted();
            return;
        }

        if (c == '{')
        {
            ReadChar();
            SkipRestOfBlock();
            return;
        }

        if (IsUnquotedStop(c))
        {
            throw new ClausewitzParseException($"Unexpected '{(char)c}' at start of value", line, column);
        }

        while (true)
        {
            c = PeekChar();
            if (c < 0 || IsUnquotedStop(c))
            {
                break;
            }

            ReadChar();
        }
    }

    public ClausewitzNode ReadValue()
    {
        var token = ReadToken();
        return token.Kind switch
        {
            ClausewitzTokenKind.Unquoted or ClausewitzTokenKind.Quoted => ClausewitzNode.CreateScalar(token.Text),
            ClausewitzTokenKind.OpenBrace => ReadBlockContents(),
            ClausewitzTokenKind.End => throw Error("Unexpected end of input while reading a value"),
            _ => throw new ClausewitzParseException($"Unexpected {token.Kind} while reading a value", token.Line, token.Column)
        };
    }

    public void ReadObject(Action<string> onMember, Action<string>? onUnkeyedScalar = null, Action? onUnkeyedObject = null)
    {
        ArgumentNullException.ThrowIfNull(onMember);
        var open = ReadToken();
        if (open.Kind != ClausewitzTokenKind.OpenBrace)
        {
            throw new ClausewitzParseException($"Expected '{{', got {open.Kind}", open.Line, open.Column);
        }

        while (true)
        {
            var token = PeekToken();
            if (token.Kind == ClausewitzTokenKind.CloseBrace)
            {
                ReadToken();
                return;
            }

            if (token.Kind == ClausewitzTokenKind.End)
            {
                throw new ClausewitzParseException("Unclosed '{'", token.Line, token.Column);
            }

            if (token.Kind == ClausewitzTokenKind.OpenBrace)
            {
                if (onUnkeyedObject is null)
                {
                    SkipValue();
                    var after = PeekToken();
                    if (after.IsOperator)
                    {
                        ConsumeOperator(after);
                        SkipValue();
                    }
                }
                else
                {
                    onUnkeyedObject();
                }

                continue;
            }

            if (!token.IsScalar)
            {
                throw new ClausewitzParseException($"Unexpected {token.Kind} inside object", token.Line, token.Column);
            }

            ReadToken();
            var next = PeekToken();
            if (next.IsOperator)
            {
                ConsumeOperator(next);
                onMember(token.Text);
            }
            else
            {
                onUnkeyedScalar?.Invoke(token.Text);
            }
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        if (_ownsReader)
        {
            _reader.Dispose();
        }
    }

    private ClausewitzNode ReadBlockContents()
    {
        var members = new List<ClausewitzPair>();
        var keyed = false;
        var unkeyed = false;

        while (true)
        {
            var token = ReadToken();
            if (token.Kind == ClausewitzTokenKind.CloseBrace)
            {
                break;
            }

            if (token.Kind == ClausewitzTokenKind.End)
            {
                throw new ClausewitzParseException("Unclosed '{'", token.Line, token.Column);
            }

            if (token.Kind == ClausewitzTokenKind.OpenBrace)
            {
                var nested = ReadBlockContents();
                var after = PeekToken();
                if (after.IsOperator)
                {
                    var op = ConsumeOperator(after);
                    members.Add(new ClausewitzPair(nested, ReadValue(), op));
                    keyed = true;
                }
                else
                {
                    members.Add(new ClausewitzPair(key: null, nested));
                    unkeyed = true;
                }

                continue;
            }

            if (!token.IsScalar)
            {
                throw new ClausewitzParseException($"Unexpected {token.Kind} inside block", token.Line, token.Column);
            }

            var next = PeekToken();
            if (next.IsOperator)
            {
                var op = ConsumeOperator(next);
                members.Add(new ClausewitzPair(token.Text, ReadValue(), op));
                keyed = true;
            }
            else
            {
                members.Add(new ClausewitzPair(key: null, ClausewitzNode.CreateScalar(token.Text)));
                unkeyed = true;
            }
        }

        if (members.Count == 0 || keyed && !unkeyed)
        {
            return ClausewitzNode.CreateObject(members);
        }

        if (unkeyed && !keyed)
        {
            var items = new ClausewitzNode[members.Count];
            for (var i = 0; i < members.Count; i++)
            {
                items[i] = members[i].Value;
            }

            return ClausewitzNode.CreateArray(items);
        }

        return ClausewitzNode.CreateObject(members);
    }

    private void EnsureLookahead()
    {
        if (_hasLookahead)
        {
            return;
        }

        _lookahead = ScanToken();
        _hasLookahead = true;
    }

    private ClausewitzToken ScanToken()
    {
        SkipWhitespaceAndComments();
        var line = _line;
        var column = _column;
        var c = PeekChar();
        if (c < 0)
        {
            return new ClausewitzToken(ClausewitzTokenKind.End, "", line, column);
        }

        return c switch
        {
            '{' => ConsumeSimple(ClausewitzTokenKind.OpenBrace, "{", line, column),
            '}' => ConsumeSimple(ClausewitzTokenKind.CloseBrace, "}", line, column),
            '"' => new ClausewitzToken(ClausewitzTokenKind.Quoted, ReadQuoted(), line, column),
            '=' => ConsumeSimple(ClausewitzTokenKind.Equals, "=", line, column),
            '<' => ReadLess(line, column),
            '>' => ReadGreater(line, column),
            '!' => ReadNotEqual(line, column),
            '?' => ReadQuestionEquals(line, column),
            _ => new ClausewitzToken(ClausewitzTokenKind.Unquoted, ReadUnquoted(), line, column)
        };
    }

    private ClausewitzToken ConsumeSimple(ClausewitzTokenKind kind, string text, int line, int column)
    {
        ReadChar();
        return new ClausewitzToken(kind, text, line, column);
    }

    private ClausewitzToken ReadLess(int line, int column)
    {
        ReadChar();
        if (PeekChar() == '=')
        {
            ReadChar();
            return new ClausewitzToken(ClausewitzTokenKind.LessOrEqual, "<=", line, column);
        }

        return new ClausewitzToken(ClausewitzTokenKind.Less, "<", line, column);
    }

    private ClausewitzToken ReadGreater(int line, int column)
    {
        ReadChar();
        if (PeekChar() == '=')
        {
            ReadChar();
            return new ClausewitzToken(ClausewitzTokenKind.GreaterOrEqual, ">=", line, column);
        }

        return new ClausewitzToken(ClausewitzTokenKind.Greater, ">", line, column);
    }

    private ClausewitzToken ReadNotEqual(int line, int column)
    {
        ReadChar();
        if (PeekChar() != '=')
        {
            throw new ClausewitzParseException("Unexpected '!'", line, column);
        }

        ReadChar();
        return new ClausewitzToken(ClausewitzTokenKind.NotEqual, "!=", line, column);
    }

    private ClausewitzToken ReadQuestionEquals(int line, int column)
    {
        ReadChar();
        if (PeekChar() != '=')
        {
            throw new ClausewitzParseException("Unexpected '?'", line, column);
        }

        ReadChar();
        return new ClausewitzToken(ClausewitzTokenKind.QuestionEquals, "?=", line, column);
    }

    private string ReadQuoted()
    {
        ReadChar();
        _text.Clear();
        while (true)
        {
            var c = ReadChar();
            if (c < 0)
            {
                throw Error("Unclosed quoted string");
            }

            if (c == '"')
            {
                return _text.ToString();
            }

            if (c == '\\')
            {
                var escaped = ReadChar();
                if (escaped < 0)
                {
                    throw Error("Unclosed quoted string");
                }

                _text.Append((char)escaped);
                continue;
            }

            _text.Append((char)c);
        }
    }

    private string ReadUnquoted()
    {
        _text.Clear();
        while (true)
        {
            var c = PeekChar();
            if (c < 0 || IsUnquotedStop(c))
            {
                break;
            }

            _text.Append((char)ReadChar());
        }

        Debug.Assert(_text.Length > 0);
        return _text.ToString();
    }

    private ClausewitzTokenKind ConsumeOperator(ClausewitzToken op)
    {
        if (op.Kind != ClausewitzTokenKind.Equals && !AllowComparisons)
        {
            throw new ClausewitzParseException($"Unexpected {op.Kind} inside block", op.Line, op.Column);
        }

        ReadToken();
        return op.Kind;
    }

    private void SkipRestOfBlock()
    {
        var depth = 1;
        while (depth > 0)
        {
            var c = PeekChar();
            if (c < 0)
            {
                throw Error("Unclosed '{'");
            }

            if (c == '"')
            {
                SkipQuoted();
                continue;
            }

            if (c == '#')
            {
                SkipComment();
                continue;
            }

            ReadChar();
            if (c == '{')
            {
                depth++;
            }
            else if (c == '}')
            {
                depth--;
            }
        }
    }

    private void SkipQuoted()
    {
        ReadChar();
        while (true)
        {
            var c = ReadChar();
            if (c < 0)
            {
                throw Error("Unclosed quoted string");
            }

            if (c == '\\')
            {
                if (ReadChar() < 0)
                {
                    throw Error("Unclosed quoted string");
                }

                continue;
            }

            if (c == '"')
            {
                return;
            }
        }
    }

    private void SkipWhitespaceAndComments()
    {
        while (true)
        {
            var c = PeekChar();
            if (c < 0)
            {
                return;
            }

            if (c is ' ' or '\t' or '\r' or '\n')
            {
                ReadChar();
                continue;
            }

            if (c == '#')
            {
                SkipComment();
                continue;
            }

            return;
        }
    }

    private void SkipComment()
    {
        ReadChar();
        while (true)
        {
            var c = PeekChar();
            if (c < 0 || c == '\n')
            {
                return;
            }

            ReadChar();
        }
    }

    private int PeekChar()
    {
        if (_bufferIndex >= _bufferLength)
        {
            Fill();
        }

        if (_bufferIndex >= _bufferLength)
        {
            return -1;
        }

        return _buffer[_bufferIndex];
    }

    private int ReadChar()
    {
        var c = PeekChar();
        if (c < 0)
        {
            return -1;
        }

        _bufferIndex++;
        if (c == '\n')
        {
            _line++;
            _column = 1;
        }
        else
        {
            _column++;
        }

        return c;
    }

    private void Fill()
    {
        _bufferLength = _reader.Read(_buffer, 0, _buffer.Length);
        _bufferIndex = 0;
    }

    private ClausewitzParseException Error(string message) => new(message, _line, _column);

    private static bool IsUnquotedStop(int c) =>
        c is ' ' or '\t' or '\r' or '\n' or '{' or '}' or '"' or '#' or '=' or '<' or '>' or '!' or '?';
}
