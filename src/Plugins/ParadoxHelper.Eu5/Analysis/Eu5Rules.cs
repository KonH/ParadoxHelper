using System.Globalization;
using System.Text.Json;

namespace ParadoxHelper.Eu5.Analysis;

public enum Eu5Comparison { Lt, Le, Gt, Ge, Eq }

public enum Eu5Severity { Info, Warning, Critical }

public enum Eu5RuleOutcome { Passed, Failed, Unknown }

/// <summary>A check that passes when <c>metric comparison value</c> holds. Health rules always have a severity; goal checks never do.</summary>
public sealed record Eu5Rule(string Id, string Title, string Metric, Eu5Comparison Comparison, double Value, string Tip,
    Eu5Severity? Severity = null)
{
    public string ConditionText => $"{Eu5Metrics.Get(Metric).Title} {Symbol(Comparison)} {Value.ToString(CultureInfo.InvariantCulture)}";

    public Eu5RuleResult Evaluate(IReadOnlyDictionary<string, double?> metrics)
    {
        if (!metrics.TryGetValue(Metric, out var actual))
            throw new ArgumentException($"Metric '{Metric}' is not in the computed metric set.", nameof(metrics));
        if (actual is not { } value) return new(this, Eu5RuleOutcome.Unknown, null);
        var passed = Comparison switch
        {
            Eu5Comparison.Lt => value < Value,
            Eu5Comparison.Le => value <= Value,
            Eu5Comparison.Gt => value > Value,
            Eu5Comparison.Ge => value >= Value,
            Eu5Comparison.Eq => value == Value,
            _ => throw new InvalidOperationException($"Unsupported comparison {Comparison}.")
        };
        return new(this, passed ? Eu5RuleOutcome.Passed : Eu5RuleOutcome.Failed, value);
    }

    private static string Symbol(Eu5Comparison comparison) => comparison switch
    {
        Eu5Comparison.Lt => "<", Eu5Comparison.Le => "≤", Eu5Comparison.Gt => ">", Eu5Comparison.Ge => "≥", _ => "="
    };
}

public sealed record Eu5RuleResult(Eu5Rule Rule, Eu5RuleOutcome Outcome, double? Actual);

/// <summary>A goal is a checklist of rules plus the advisor playbook that covers it.</summary>
public sealed record Eu5Goal(string Id, string Title, string Description, string Playbook, IReadOnlyList<Eu5Rule> Checks);

/// <summary>Loads goal and health rules from JSON. Rules are data: see docs/eu5-goals.md.</summary>
public static class Eu5Rules
{
    private static readonly Lazy<IReadOnlyList<Eu5Goal>> EmbeddedGoals = new(() => ParseGoals(ReadEmbedded("goals.json")));
    private static readonly Lazy<IReadOnlyList<Eu5Rule>> EmbeddedHealth = new(() => ParseHealth(ReadEmbedded("health.json")));

    public static IReadOnlyList<Eu5Goal> Goals => EmbeddedGoals.Value;
    public static IReadOnlyList<Eu5Rule> Health => EmbeddedHealth.Value;

    public static IReadOnlyList<string> EmbeddedFiles { get; } = ["goals.json", "health.json"];

    public static string ReadEmbedded(string fileName)
    {
        var name = $"ParadoxHelper.Eu5.Analysis.{fileName}";
        using var stream = typeof(Eu5Rules).Assembly.GetManifestResourceStream(name)
            ?? throw new InvalidOperationException($"Embedded EU5 rule file '{name}' is missing.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    public static IReadOnlyList<Eu5Goal> ParseGoals(string json) => Parse(json, "goals", (root, ids) =>
        ReadArray(root, "goals", "root").Select(goal =>
        {
            var id = ReadString(goal, "id", "goal");
            var context = $"goal '{id}'";
            Allow(goal, context, "id", "title", "description", "playbook", "checks");
            Unique(ids, id, context);
            var checks = ReadArray(goal, "checks", context).Select(check => Rule(check, ids, health: false)).ToArray();
            if (checks.Length == 0) throw Invalid($"{context} has no checks.");
            return new Eu5Goal(id, ReadString(goal, "title", context), ReadString(goal, "description", context),
                ReadString(goal, "playbook", context), checks);
        }).ToArray());

    public static IReadOnlyList<Eu5Rule> ParseHealth(string json) => Parse(json, "rules", (root, ids) =>
        ReadArray(root, "rules", "root").Select(rule => Rule(rule, ids, health: true)).ToArray());

    private static T Parse<T>(string json, string rootField, Func<JsonElement, HashSet<string>, T> read)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object) throw Invalid("Rule file root must be an object.");
        Allow(root, "root", rootField);
        return read(root, new HashSet<string>(StringComparer.Ordinal));
    }

    private static Eu5Rule Rule(JsonElement rule, HashSet<string> ids, bool health)
    {
        var id = ReadString(rule, "id", "rule");
        var context = $"rule '{id}'";
        if (health) Allow(rule, context, "id", "title", "metric", "comparison", "value", "severity", "tip");
        else Allow(rule, context, "id", "title", "metric", "comparison", "value", "tip");
        Unique(ids, id, context);
        var metric = ReadString(rule, "metric", context);
        if (!Eu5Metrics.IsKnown(metric)) throw Invalid($"{context} uses unknown metric '{metric}'.");
        var value = ReadField(rule, "value", context);
        if (value.ValueKind != JsonValueKind.Number) throw Invalid($"{context} field 'value' must be a number.");
        return new Eu5Rule(id, ReadString(rule, "title", context), metric, ReadEnum<Eu5Comparison>(rule, "comparison", context),
            value.GetDouble(), ReadString(rule, "tip", context), health ? ReadEnum<Eu5Severity>(rule, "severity", context) : null);
    }

    private static TEnum ReadEnum<TEnum>(JsonElement element, string name, string context) where TEnum : struct, Enum
    {
        var text = ReadString(element, name, context);
        foreach (var value in System.Enum.GetValues<TEnum>())
            if (value.ToString().ToLowerInvariant() == text) return value;
        throw Invalid($"{context} has unknown {name} '{text}'. Use: {string.Join(", ", System.Enum.GetNames<TEnum>().Select(n => n.ToLowerInvariant()))}.");
    }

    private static IEnumerable<JsonElement> ReadArray(JsonElement element, string name, string context)
    {
        var value = ReadField(element, name, context);
        if (value.ValueKind != JsonValueKind.Array) throw Invalid($"{context} field '{name}' must be an array.");
        return value.EnumerateArray().Select(item => item.ValueKind == JsonValueKind.Object ? item
            : throw Invalid($"{context} field '{name}' must contain objects."));
    }

    private static string ReadString(JsonElement element, string name, string context)
    {
        var value = ReadField(element, name, context);
        return value.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(value.GetString())
            ? value.GetString()! : throw Invalid($"{context} field '{name}' must be a non-empty string.");
    }

    private static JsonElement ReadField(JsonElement element, string name, string context) =>
        element.TryGetProperty(name, out var value) ? value : throw Invalid($"{context} is missing field '{name}'.");

    private static void Allow(JsonElement element, string context, params string[] names)
    {
        foreach (var property in element.EnumerateObject())
            if (!names.Contains(property.Name, StringComparer.Ordinal))
                throw Invalid($"{context} has unknown field '{property.Name}'.");
    }

    private static void Unique(HashSet<string> ids, string id, string context)
    {
        if (!ids.Add(id)) throw Invalid($"Duplicate id in {context}.");
    }

    private static InvalidDataException Invalid(string message) => new($"EU5 rules: {message}");
}
