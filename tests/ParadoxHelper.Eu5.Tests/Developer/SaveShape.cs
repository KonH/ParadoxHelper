using System.Globalization;
using ParadoxHelper.Eu5.Clausewitz;

namespace ParadoxHelper.Eu5.Tests.Developer;

/// <summary>
/// Key structure of a melted save: which keys exist and whether each holds a scalar or a block.
/// Numeric ids become "#", keys under <see cref="DataKeyedPaths"/> become "*", unkeyed list items become "[]".
/// A scalar "none" is an empty database slot and records nothing.
/// </summary>
internal sealed class SaveShape
{
    public static readonly IReadOnlySet<string> DataKeyedPaths = new HashSet<string>(StringComparer.Ordinal)
    {
        "countries/database/#/last_month_produced",
        "countries/database/#/researched_advances",
        "countries/database/#/government/implemented_laws",
        "countries/database/#/last_month_maintenance",
        "international_organization_manager/database/#/implemented_laws",
        "international_organization_manager/database/#/countries_with_special_status_v2",
        "market_manager/database/#/goods",
        "war_manager/database/#/all/[]/all_history/[]/joined/score",
    };

    public bool Scalar { get; private set; }
    public bool Block { get; private set; }
    public Dictionary<string, SaveShape> Children { get; } = new(StringComparer.Ordinal);

    /// <summary>Reads the shape of a melted save. With a <paramref name="guide"/>, keys absent from it are skipped unread.</summary>
    public static SaveShape Read(TextReader text, SaveShape? guide = null)
    {
        using var reader = new ClausewitzReader(text, leaveOpen: true);
        var header = reader.ReadToken();
        if (!header.Text.StartsWith("SAV", StringComparison.Ordinal))
            throw new InvalidDataException($"Expected SAV header, got '{header.Text}'.");
        var root = new SaveShape { Block = true };
        while (reader.PeekToken().Kind != ClausewitzTokenKind.End)
        {
            var key = reader.ReadToken();
            if (!key.IsScalar || !reader.ReadToken().IsOperator)
                throw new ClausewitzParseException("Expected top-level key and operator", key.Line, key.Column);
            root.ReadMember(reader, key.Text, "", guide);
        }

        return root;
    }

    /// <summary>Lists reference keys missing from <paramref name="actual"/> and kinds the reference does not know.</summary>
    public static List<string> Compare(SaveShape reference, SaveShape actual, IReadOnlySet<string> optionalPaths)
    {
        var problems = new List<string>();
        Compare(reference, actual, "", optionalPaths, problems);
        return problems;
    }

    private static void Compare(SaveShape reference, SaveShape actual, string path, IReadOnlySet<string> optionalPaths, List<string> problems)
    {
        foreach (var (key, expected) in reference.Children)
        {
            var childPath = path.Length == 0 ? key : $"{path}/{key}";
            if (!actual.Children.TryGetValue(key, out var found) || !found.Scalar && !found.Block)
            {
                if (!optionalPaths.Contains(childPath))
                    problems.Add($"missing {childPath}");
                continue;
            }

            if (found.Scalar && !expected.Scalar)
                problems.Add($"{childPath} is a scalar, reference has a block");
            if (found.Block && !expected.Block)
                problems.Add($"{childPath} is a block, reference has a scalar");
            if (found.Block && expected.Block)
                Compare(expected, found, childPath, optionalPaths, problems);
        }
    }

    private void ReadMember(ClausewitzReader reader, string key, string path, SaveShape? guide)
    {
        var normalized = Normalize(path, key);
        var childGuide = guide?.Children.GetValueOrDefault(normalized);
        if (guide is not null && childGuide is null)
        {
            reader.SkipValue();
            return;
        }

        var childPath = path.Length == 0 ? normalized : $"{path}/{normalized}";
        var token = reader.PeekToken();
        if (token.Kind != ClausewitzTokenKind.OpenBrace)
        {
            if (reader.ReadToken().Text != "none")
                Child(normalized).Scalar = true;
            return;
        }

        var child = Child(normalized);
        child.Block = true;
        if (childGuide is { Children.Count: 0 })
        {
            reader.SkipValue();
            return;
        }

        reader.ReadObject(
            member => child.ReadMember(reader, member, childPath, childGuide),
            onUnkeyedScalar: _ =>
            {
                if (childGuide is null || childGuide.Children.ContainsKey("[]"))
                    child.Child("[]").Scalar = true;
            },
            onUnkeyedObject: () => child.ReadMember(reader, "[]", childPath, childGuide));
    }

    private SaveShape Child(string key)
    {
        if (!Children.TryGetValue(key, out var child))
            Children[key] = child = new SaveShape();
        return child;
    }

    private static string Normalize(string path, string key)
    {
        if (long.TryParse(key, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out _))
            return "#";
        return DataKeyedPaths.Contains(path) ? "*" : key;
    }
}
