using ParadoxHelper.Eu5.Snapshot;

namespace ParadoxHelper.Eu5.Analysis;

/// <summary>What an extension plugin adds to EU5. Public classes need a parameterless constructor.</summary>
public interface IEu5GoalExtension
{
    /// <summary>Metrics that the goals of this extension check in addition to the built-in ones.</summary>
    IReadOnlyList<Eu5MetricDefinition> Metrics { get; }

    IReadOnlyList<Eu5Goal> Goals { get; }
}

/// <summary>Every metric of a catalog read from one snapshot.</summary>
/// <param name="Unavailable">Why a metric has no value; null when it has one.</param>
/// <param name="Errors">Extension metrics that failed.</param>
public sealed record Eu5MetricReadings(
    IReadOnlyDictionary<string, double?> Values,
    IReadOnlyDictionary<string, string?> Unavailable,
    IReadOnlyList<string> Errors);

/// <summary>Built-in goals and metrics plus those of the loaded extensions. Immutable.</summary>
public sealed class Eu5Catalog
{
    private readonly IReadOnlyList<(string Extension, Eu5MetricDefinition Metric)> added;

    private Eu5Catalog(IReadOnlyList<Eu5Goal> goals, IReadOnlyList<(string, Eu5MetricDefinition)> added)
    {
        Goals = goals;
        this.added = added;
    }

    public static Eu5Catalog BuiltIn => new(Eu5Rules.Goals, []);

    public IReadOnlyList<Eu5Goal> Goals { get; }

    public IReadOnlyList<Eu5MetricDefinition> ExtensionMetrics => added.Select(item => item.Metric).ToArray();

    /// <summary>Returns a catalog with everything the extension adds; any invalid part rejects the whole extension.</summary>
    /// <param name="playbooks">Advisor playbooks that a goal may name.</param>
    /// <exception cref="InvalidDataException">The extension is invalid.</exception>
    public Eu5Catalog With(string extensionId, IReadOnlyList<IEu5GoalExtension> parts, IReadOnlySet<string> playbooks)
    {
        var metrics = parts.SelectMany(part => Items(part.Metrics, "Metrics")).ToArray();
        var goals = parts.SelectMany(part => Items(part.Goals, "Goals"))
            .Select(goal => goal with { Checks = Items(goal.Checks, $"checks of goal '{goal.Id}'") }).ToArray();
        if (goals.Length == 0) throw Invalid("The extension adds no goals.");

        var takenMetrics = Eu5Metrics.All.Concat(ExtensionMetrics).Select(metric => metric.Id).ToHashSet(StringComparer.Ordinal);
        var ownMetrics = new HashSet<string>(StringComparer.Ordinal);
        foreach (var metric in metrics)
        {
            Text(metric.Id, "A metric has no id.");
            var context = $"Metric '{metric.Id}'";
            Text(metric.Title, $"{context} has no title.");
            if (metric.Read is null) throw Invalid($"{context} has no Read function.");
            if (takenMetrics.Contains(metric.Id) || !ownMetrics.Add(metric.Id)) throw Invalid($"Duplicate metric id '{metric.Id}'.");
        }

        var takenGoals = Goals.Select(goal => goal.Id).ToHashSet(StringComparer.Ordinal);
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var goal in goals)
        {
            Text(goal.Id, "A goal has no id.");
            var context = $"Goal '{goal.Id}'";
            if (takenGoals.Contains(goal.Id) || !ids.Add(goal.Id)) throw Invalid($"Duplicate goal id '{goal.Id}'.");
            Text(goal.Title, $"{context} has no title.");
            Text(goal.Description, $"{context} has no description.");
            Text(goal.Playbook, $"{context} has no playbook.");
            if (!playbooks.Contains(goal.Playbook))
                throw Invalid($"{context} uses unknown playbook '{goal.Playbook}'. Use: {string.Join(", ", playbooks.Order(StringComparer.Ordinal))}.");
            if (goal.Advice is not null) Text(goal.Advice, $"{context} has blank advice.");
            if (goal.Checks.Count == 0) throw Invalid($"{context} has no checks.");
            foreach (var check in goal.Checks)
            {
                Text(check.Id, $"{context} has a check without an id.");
                var rule = $"Check '{check.Id}'";
                if (!ids.Add(check.Id)) throw Invalid($"Duplicate id '{check.Id}' of a check.");
                Text(check.Title, $"{rule} has no title.");
                Text(check.Tip, $"{rule} has no tip.");
                Text(check.Metric, $"{rule} has no metric.");
                // Only built-in and own metrics, so that the load order of extensions cannot break a goal.
                if (!Eu5Metrics.IsKnown(check.Metric) && !ownMetrics.Contains(check.Metric))
                    throw Invalid($"{rule} uses unknown metric '{check.Metric}'.");
                if (!Enum.IsDefined(check.Comparison)) throw Invalid($"{rule} has an unknown comparison.");
                if (!double.IsFinite(check.Value)) throw Invalid($"{rule} value must be a finite number.");
                if (check.Severity is not null) throw Invalid($"{rule} must not have a severity.");
            }
        }

        return new([.. Goals, .. goals], [.. added, .. metrics.Select(metric => (extensionId, metric))]);
    }

    /// <summary>A failing extension metric has no value and is reported; built-in metrics are not affected.</summary>
    public Eu5MetricReadings Read(Eu5Snapshot snapshot)
    {
        var values = Eu5Metrics.All.ToDictionary(m => m.Id, m => m.Read(snapshot), StringComparer.Ordinal);
        var unavailable = Eu5Metrics.All.ToDictionary(m => m.Id, m => Eu5Metrics.UnavailableReason(m.Id, snapshot), StringComparer.Ordinal);
        var errors = new List<string>();
        foreach (var (extension, metric) in added)
        {
            try
            {
                var value = metric.Read(snapshot);
                if (value is { } number && !double.IsFinite(number))
                    throw new InvalidDataException($"The value {number} is not a finite number.");
                values[metric.Id] = value;
                unavailable[metric.Id] = value is null ? metric.Reason(snapshot) : null;
            }
            // Extension code, possibly built against another version of the app.
            catch (Exception exception)
            {
                values[metric.Id] = null;
                unavailable[metric.Id] = $"extension '{extension}' failed";
                errors.Add($"Extension '{extension}', metric '{metric.Id}': {exception.Message}");
            }
        }

        return new(values, unavailable, errors);
    }

    private static T[] Items<T>(IReadOnlyList<T>? items, string name) where T : class
    {
        var copy = items?.ToArray() ?? throw Invalid($"{name} is null.");
        return copy.Any(item => item is null) ? throw Invalid($"{name} contains null.") : copy;
    }

    private static void Text(string? value, string error)
    {
        if (string.IsNullOrWhiteSpace(value)) throw Invalid(error);
    }

    private static InvalidDataException Invalid(string message) => new(message);
}
