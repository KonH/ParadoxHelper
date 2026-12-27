using System.Text;
using ParadoxHelper.Eu5.Clausewitz;

namespace ParadoxHelper.Eu5.Tests.Clausewitz;

public sealed class ClausewitzReaderTests
{
    [Fact]
    public void Reads_unquoted_scalar()
    {
        var tokens = ReadAll("yes");
        Assert.Equal(ClausewitzTokenKind.Unquoted, tokens[0].Kind);
        Assert.Equal("yes", tokens[0].Text);
        Assert.Equal(ClausewitzTokenKind.End, tokens[1].Kind);
    }

    [Fact]
    public void Reads_quoted_string_with_escapes()
    {
        using var reader = FromString("x=\"a\\\"b\\\\c\"");
        Assert.Equal("x", reader.ReadToken().Text);
        Assert.Equal(ClausewitzTokenKind.Equals, reader.ReadToken().Kind);
        Assert.Equal("a\"b\\c", reader.ReadValue().Scalar);
    }

    [Fact]
    public void Reads_multiline_quoted_string()
    {
        using var reader = FromString("flag=\"NOV={\n\tpattern=\\\"x.dds\\\"\n}\"");
        Assert.Equal("flag", reader.ReadToken().Text);
        Assert.Equal(ClausewitzTokenKind.Equals, reader.ReadToken().Kind);
        Assert.Equal("NOV={\n\tpattern=\"x.dds\"\n}", reader.ReadValue().Scalar);
    }

    [Theory]
    [InlineData("=", ClausewitzTokenKind.Equals)]
    [InlineData("<", ClausewitzTokenKind.Less)]
    [InlineData(">", ClausewitzTokenKind.Greater)]
    [InlineData("<=", ClausewitzTokenKind.LessOrEqual)]
    [InlineData(">=", ClausewitzTokenKind.GreaterOrEqual)]
    [InlineData("!=", ClausewitzTokenKind.NotEqual)]
    [InlineData("?=", ClausewitzTokenKind.QuestionEquals)]
    public void Reads_operator(string source, ClausewitzTokenKind kind)
    {
        var tokens = ReadAll($"a{source}1");
        Assert.Equal(ClausewitzTokenKind.Unquoted, tokens[0].Kind);
        Assert.Equal(kind, tokens[1].Kind);
        Assert.Equal(source, tokens[1].Text);
        Assert.Equal("1", tokens[2].Text);
    }

    [Fact]
    public void Reads_braces()
    {
        var tokens = ReadAll("{ }");
        Assert.Equal(ClausewitzTokenKind.OpenBrace, tokens[0].Kind);
        Assert.Equal(ClausewitzTokenKind.CloseBrace, tokens[1].Kind);
    }

    [Fact]
    public void Skips_hash_comments()
    {
        var tokens = ReadAll("a=1 # comment\nb=2");
        Assert.Equal(["a", "=", "1", "b", "=", "2"], tokens.Where(t => t.Kind != ClausewitzTokenKind.End).Select(t => t.Text));
    }

    [Fact]
    public void Reads_header_then_key_object()
    {
        using var reader = FromString("SAV0300\nmetadata={\n\tversion=\"1.4.7\"\n}\n");
        var header = reader.ReadToken();
        Assert.Equal("SAV0300", header.Text);
        Assert.Equal("metadata", reader.ReadToken().Text);
        Assert.Equal(ClausewitzTokenKind.Equals, reader.ReadToken().Kind);
        var metadata = reader.ReadValue();
        Assert.Equal(ClausewitzNodeKind.Object, metadata.Kind);
        Assert.Equal("1.4.7", metadata.Get("version").Scalar);
    }

    [Fact]
    public void Reads_empty_block_as_object()
    {
        var node = ReadValue("{}");
        Assert.Equal(ClausewitzNodeKind.Object, node.Kind);
        Assert.Empty(node.Pairs);
    }

    [Fact]
    public void Reads_scalar_array()
    {
        var node = ReadValue("{ 1 2 3 }");
        Assert.Equal(ClausewitzNodeKind.Array, node.Kind);
        Assert.Equal(["1", "2", "3"], node.Items.Select(i => i.Scalar));
    }

    [Fact]
    public void Reads_object_array()
    {
        var node = ReadValue("{ { a=1 } { a=2 } }");
        Assert.Equal(ClausewitzNodeKind.Array, node.Kind);
        Assert.Equal(2, node.Items.Count);
        Assert.Equal("1", node.Items[0].Get("a").Scalar);
        Assert.Equal("2", node.Items[1].Get("a").Scalar);
    }

    [Fact]
    public void Reads_mixed_block()
    {
        var node = ReadValue("{ 1 bar=2 3 }");
        Assert.Equal(ClausewitzNodeKind.Object, node.Kind);
        Assert.Equal(3, node.Pairs.Count);
        Assert.Null(node.Pairs[0].Key);
        Assert.Equal("1", node.Pairs[0].Value.Scalar);
        Assert.Equal("bar", node.Pairs[1].Key);
        Assert.Equal("2", node.Pairs[1].Value.Scalar);
        Assert.Equal("3", node.Pairs[2].Value.Scalar);
        Assert.Equal("2", node.Get("bar").Scalar);
    }

    [Fact]
    public void Reads_repeated_keys()
    {
        var node = ReadValue("{ foo=1 foo=2 }");
        Assert.Equal(2, node.Pairs.Count);
        Assert.Equal("1", node.Get("foo").Scalar);
        Assert.Equal(["1", "2"], node.Pairs.Where(p => p.Key == "foo").Select(p => p.Value.Scalar));
    }

    [Fact]
    public void Reads_block_used_as_key()
    {
        var node = ReadValue("{ { a=1 }={ 1 2 } { b=2 }=yes }");
        Assert.Equal(ClausewitzNodeKind.Object, node.Kind);
        Assert.Equal(2, node.Pairs.Count);

        Assert.Null(node.Pairs[0].Key);
        Assert.Equal("1", node.Pairs[0].KeyNode!.Get("a").Scalar);
        Assert.Equal(["1", "2"], node.Pairs[0].Value.Items.Select(i => i.Scalar));

        Assert.Null(node.Pairs[1].Key);
        Assert.Equal("2", node.Pairs[1].KeyNode!.Get("b").Scalar);
        Assert.Equal("yes", node.Pairs[1].Value.Scalar);
    }

    [Fact]
    public void Reads_block_key_mixed_with_scalar_keys()
    {
        var node = ReadValue("{ foo=1 { a=1 }={ 1 2 } bar=2 }");
        Assert.Equal(ClausewitzNodeKind.Object, node.Kind);
        Assert.Equal(3, node.Pairs.Count);
        Assert.Equal("1", node.Get("foo").Scalar);
        Assert.Null(node.Pairs[1].Key);
        Assert.Equal("1", node.Pairs[1].KeyNode!.Get("a").Scalar);
        Assert.Equal(["1", "2"], node.Pairs[1].Value.Items.Select(i => i.Scalar));
        Assert.Equal("2", node.Get("bar").Scalar);
    }

    [Fact]
    public void ReadObject_dispatches_members_unkeyed_scalars_and_objects()
    {
        using var reader = FromString("{ a=1 2 { x=3 } b=4 }");
        var members = new List<string>();
        var scalars = new List<string>();
        var objects = 0;
        reader.ReadObject(
            key =>
            {
                members.Add(key + "=" + reader.ReadValue().Scalar);
            },
            scalar => scalars.Add(scalar),
            () =>
            {
                objects++;
                Assert.Equal("3", reader.ReadValue().Get("x").Scalar);
            });
        Assert.Equal(["a=1", "b=4"], members);
        Assert.Equal(["2"], scalars);
        Assert.Equal(1, objects);
    }

    [Fact]
    public void SkipValue_skips_nested_block_without_building_nodes()
    {
        using var reader = FromString("a={ nested={ 1 2 { 3 } } } b=ok");
        Assert.Equal("a", reader.ReadToken().Text);
        Assert.Equal(ClausewitzTokenKind.Equals, reader.ReadToken().Kind);
        reader.SkipValue();
        Assert.Equal("b", reader.ReadToken().Text);
        Assert.Equal(ClausewitzTokenKind.Equals, reader.ReadToken().Kind);
        Assert.Equal("ok", reader.ReadValue().Scalar);
    }

    [Fact]
    public void SkipValue_skips_quoted_string_containing_braces()
    {
        using var reader = FromString("flag=\"{\n}\" next=1");
        Assert.Equal("flag", reader.ReadToken().Text);
        reader.ReadToken();
        reader.SkipValue();
        Assert.Equal("next", reader.ReadToken().Text);
    }

    [Fact]
    public void Unclosed_block_reports_line_and_column()
    {
        var ex = Assert.Throws<ClausewitzParseException>(() => ReadValue("{\n\ta=1"));
        Assert.Equal(2, ex.Line);
        Assert.Equal(5, ex.Column);
        Assert.Contains("line 2", ex.Message);
        Assert.Contains("column 5", ex.Message);
    }

    [Fact]
    public void Missing_value_after_equals_reports_close_brace()
    {
        var ex = Assert.Throws<ClausewitzParseException>(() => ReadValue("{ a = }"));
        Assert.Equal(1, ex.Line);
        Assert.Equal(7, ex.Column);
        Assert.Contains("CloseBrace", ex.Message);
    }

    [Fact]
    public void Unclosed_quoted_string_reports_line_and_column()
    {
        var ex = Assert.Throws<ClausewitzParseException>(() => ReadAll("\"abc"));
        Assert.Equal(1, ex.Line);
        Assert.Contains("line 1", ex.Message);
        Assert.Contains("column", ex.Message);
    }

    [Fact]
    public void Unexpected_bang_reports_position()
    {
        var ex = Assert.Throws<ClausewitzParseException>(() => ReadAll("a!b"));
        Assert.Equal(1, ex.Line);
        Assert.Equal(2, ex.Column);
    }

    [Fact]
    public void SkipValue_skips_quoted_scalar_and_continues()
    {
        using var reader = FromString("dna=\"aaa\\\"bbb\" next=1");
        Assert.Equal("dna", reader.ReadToken().Text);
        Assert.Equal(ClausewitzTokenKind.Equals, reader.ReadToken().Kind);
        reader.SkipValue();
        Assert.Equal("next", reader.ReadToken().Text);
        Assert.Equal(ClausewitzTokenKind.Equals, reader.ReadToken().Kind);
        Assert.Equal("1", reader.ReadValue().Scalar);
    }

    [Fact]
    public void SkipValue_skips_nested_block()
    {
        using var reader = FromString("a={ inner={ x=1 } y=\"z\" } b=2");
        Assert.Equal("a", reader.ReadToken().Text);
        Assert.Equal(ClausewitzTokenKind.Equals, reader.ReadToken().Kind);
        reader.SkipValue();
        Assert.Equal("b", reader.ReadToken().Text);
    }

    [Fact]
    public void SkipValue_skips_unquoted_scalar_on_fast_path()
    {
        using var reader = FromString("a=novgorod b=2");
        Assert.Equal("a", reader.ReadToken().Text);
        Assert.Equal(ClausewitzTokenKind.Equals, reader.ReadToken().Kind);
        reader.SkipValue();
        Assert.Equal("b", reader.ReadToken().Text);
        Assert.Equal(ClausewitzTokenKind.Equals, reader.ReadToken().Kind);
        Assert.Equal("2", reader.ReadValue().Scalar);
    }

    [Fact]
    public void SkipValue_skips_comment_before_value()
    {
        using var reader = FromString("a=# c\n  9\nb=1");
        Assert.Equal("a", reader.ReadToken().Text);
        Assert.Equal(ClausewitzTokenKind.Equals, reader.ReadToken().Kind);
        reader.SkipValue();
        Assert.Equal("b", reader.ReadToken().Text);
    }

    [Fact]
    public void SkipValue_after_PeekToken_skips_quoted_and_block()
    {
        using var reader = FromString("a=\"dna\" b={ x=1 } c=ok");
        Assert.Equal("a", reader.ReadToken().Text);
        reader.ReadToken();
        Assert.Equal(ClausewitzTokenKind.Quoted, reader.PeekToken().Kind);
        reader.SkipValue();
        Assert.Equal("b", reader.ReadToken().Text);
        reader.ReadToken();
        Assert.Equal(ClausewitzTokenKind.OpenBrace, reader.PeekToken().Kind);
        reader.SkipValue();
        Assert.Equal("c", reader.ReadToken().Text);
    }

    [Fact]
    public void SkipValue_on_close_brace_reports_position()
    {
        using var reader = FromString("a=}");
        Assert.Equal("a", reader.ReadToken().Text);
        reader.ReadToken();
        var ex = Assert.Throws<ClausewitzParseException>(() => reader.SkipValue());
        Assert.Equal(1, ex.Line);
        Assert.Equal(3, ex.Column);
    }

    [Fact]
    public void SkipValue_at_eof_reports_position()
    {
        using var reader = FromString("a=");
        Assert.Equal("a", reader.ReadToken().Text);
        reader.ReadToken();
        var ex = Assert.Throws<ClausewitzParseException>(() => reader.SkipValue());
        Assert.Equal(1, ex.Line);
        Assert.Contains("end of input", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void SkipValue_ignores_comment_containing_brace()
    {
        using var reader = FromString("a={ x=1 # }\n y=2 } b=ok");
        Assert.Equal("a", reader.ReadToken().Text);
        Assert.Equal(ClausewitzTokenKind.Equals, reader.ReadToken().Kind);
        reader.SkipValue();
        Assert.Equal("b", reader.ReadToken().Text);
        Assert.Equal(ClausewitzTokenKind.Equals, reader.ReadToken().Kind);
        Assert.Equal("ok", reader.ReadValue().Scalar);
    }

    [Fact]
    public void SkipValue_skips_quoted_string_with_escaped_quote()
    {
        using var reader = FromString("flag=\"a\\\"}\" next=1");
        Assert.Equal("flag", reader.ReadToken().Text);
        reader.ReadToken();
        reader.SkipValue();
        Assert.Equal("next", reader.ReadToken().Text);
        Assert.Equal(ClausewitzTokenKind.Equals, reader.ReadToken().Kind);
        Assert.Equal("1", reader.ReadValue().Scalar);
    }

    [Fact]
    public void Invalid_utf8_throws()
    {
        using var stream = new MemoryStream([0x61, 0x3D, 0xFF, 0xFE]);
        using var reader = new ClausewitzReader(stream);
        Assert.Throws<DecoderFallbackException>(() =>
        {
            while (reader.ReadToken().Kind != ClausewitzTokenKind.End)
            {
            }
        });
    }

    [Fact]
    public void Non_equals_operator_inside_block_throws()
    {
        var ex = Assert.Throws<ClausewitzParseException>(() => ReadValue("{ a < 5 }"));
        Assert.Equal(1, ex.Line);
        Assert.Equal(5, ex.Column);
        Assert.Contains("Less", ex.Message);
    }

    [Fact]
    public void Scalar_throws_on_non_scalar_node()
    {
        var node = ReadValue("{ a=1 }");
        var ex = Assert.Throws<InvalidOperationException>(() => _ = node.Scalar);
        Assert.Contains("Object", ex.Message);
    }

    private static List<ClausewitzToken> ReadAll(string source)
    {
        using var reader = FromString(source);
        var tokens = new List<ClausewitzToken>();
        while (true)
        {
            var token = reader.ReadToken();
            tokens.Add(token);
            if (token.Kind == ClausewitzTokenKind.End)
            {
                return tokens;
            }
        }
    }

    private static ClausewitzNode ReadValue(string source)
    {
        using var reader = FromString(source);
        return reader.ReadValue();
    }

    private static ClausewitzReader FromString(string source) => new(new StringReader(source));
}
