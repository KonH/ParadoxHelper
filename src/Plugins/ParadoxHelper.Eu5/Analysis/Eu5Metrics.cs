using ParadoxHelper.Eu5.Snapshot;

namespace ParadoxHelper.Eu5.Analysis;

/// <summary>Named metric read from a snapshot. <see cref="Read"/> returns null when the snapshot lacks the data.</summary>
/// <param name="Approximate">The value is an estimate and must be shown as one.</param>
public sealed record Eu5MetricDefinition(string Id, string Title, Func<Eu5Snapshot, double?> Read, bool Approximate = false)
{
    /// <summary>Why <see cref="Read"/> returned null; the default says that the value is missing from the save.</summary>
    public Func<Eu5Snapshot, string>? WhyUnavailable { get; init; }

    internal string Reason(Eu5Snapshot snapshot) =>
        WhyUnavailable?.Invoke(snapshot) ?? $"{Title.ToLowerInvariant()} is missing from the save";
}

/// <summary>Fixed metric set used by goals, health rules, the dashboard and save comparison. Documented in docs/eu5-goals.md.</summary>
public static class Eu5Metrics
{
    public static IReadOnlyList<Eu5MetricDefinition> All { get; } =
    [
        new("treasury", "Treasury", s => s.Player.Finances.Treasury),
        new("income", "Monthly income", s => s.Player.Finances.Income),
        new("expenses", "Monthly expenses", s => s.Player.Finances.Expenses),
        new("balance", "Monthly balance", s => s.Player.Finances.Income - s.Player.Finances.Expenses)
            { WhyUnavailable = s => MissingInputs(s, "income", "expenses") },
        new("debt", "Debt", s => s.Player.Finances.Debt) { WhyUnavailable = _ => NoLoanData },
        new("loanCount", "Loans", s => s.Player.Finances.LoanCount) { WhyUnavailable = _ => NoLoanData },
        new("inflation", "Inflation", s => s.Player.Finances.Inflation),
        new("stability", "Stability", s => s.Player.Stability),
        new("prestige", "Prestige", s => s.Player.Prestige),
        new("governmentPower", "Government power", s => s.Player.Government.GovernmentPower),
        new("manpower", "Manpower", s => s.Player.Military.Manpower),
        new("maxManpower", "Max manpower", s => s.Player.Military.MaxManpower),
        new("regularTroops", "Regular army", s => s.Player.Military.Army?.Regulars),
        new("leviesAvailable", "Levies available to raise", s => s.Player.Military.Levies?.Available, Approximate: true)
            { WhyUnavailable = NoLevies },
        new("leviesMaximum", "Maximum levies", s => s.Player.Military.Levies?.Maximum, Approximate: true)
            { WhyUnavailable = NoLevies },
        new("sailors", "Sailors", s => s.Player.Military.Sailors),
        new("maxSailors", "Max sailors", s => s.Player.Military.MaxSailors),
        new("expectedArmySize", "Expected army size", s => s.Player.Military.ExpectedArmySize),
        new("expectedNavySize", "Expected navy size", s => s.Player.Military.ExpectedNavySize),
        new("warExhaustion", "War exhaustion", s => s.Player.Military.WarExhaustion),
        new("activeWars", "Active wars", s => s.Wars.Count),
        new("allies", "Allies", s => s.Diplomacy.Allies.Count),
        new("subjects", "Subjects", s => s.Diplomacy.Subjects.Count),
        new("rivals", "Rivals", s => s.Diplomacy.Rivals.Count),
        new("population", "Population", s => s.Player.Population),
        new("locationCount", "Locations", s => s.Player.LocationCount),
        new("lowestEstateSatisfaction", "Lowest estate satisfaction", LowestEstate)
            { WhyUnavailable = _ => "no estate has a recorded satisfaction" },
    ];

    private const string NoLoanData = "the save has no loan data";

    private static readonly Dictionary<string, Eu5MetricDefinition> ById = All.ToDictionary(m => m.Id, StringComparer.Ordinal);

    public static bool IsKnown(string id) => ById.ContainsKey(id);

    public static Eu5MetricDefinition Get(string id) => ById.TryGetValue(id, out var metric)
        ? metric : throw new ArgumentException($"Unknown EU5 metric '{id}'.", nameof(id));

    /// <summary>Why <paramref name="id"/> has no value; null when it has one.</summary>
    public static string? UnavailableReason(string id, Eu5Snapshot snapshot)
    {
        var metric = Get(id);
        return metric.Read(snapshot) is null ? metric.Reason(snapshot) : null;
    }

    public static IReadOnlyDictionary<string, double?> Compute(Eu5Snapshot snapshot) =>
        All.ToDictionary(m => m.Id, m => m.Read(snapshot), StringComparer.Ordinal);

    private static string NoLevies(Eu5Snapshot snapshot) =>
        snapshot.Player.Military.Levies?.Unavailable ?? "levies were not estimated for this save";

    private static string MissingInputs(Eu5Snapshot snapshot, params string[] ids)
    {
        var missing = ids.Select(Get).Where(m => m.Read(snapshot) is null).Select(m => m.Title.ToLowerInvariant()).ToArray();
        return $"{string.Join(" and ", missing)} {(missing.Length == 1 ? "is" : "are")} missing from the save";
    }

    private static double? LowestEstate(Eu5Snapshot snapshot)
    {
        double? min = null;
        foreach (var estate in snapshot.Estates)
            if (estate.Satisfaction is { } value && (min is null || value < min)) min = value;
        return min;
    }
}
