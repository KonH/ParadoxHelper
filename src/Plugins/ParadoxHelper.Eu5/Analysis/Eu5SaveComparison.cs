using ParadoxHelper.Eu5.Runtime;
using ParadoxHelper.Eu5.Snapshot;

namespace ParadoxHelper.Eu5.Analysis;

public sealed record Eu5MetricChange(string Metric, double Before, double After)
{
    public double Change => After - Before;
}

public sealed record Eu5ListChange(IReadOnlyList<string> Added, IReadOnlyList<string> Removed);

public sealed record Eu5SaveComparisonResult(
    Eu5SaveSnapshot Older,
    Eu5SaveSnapshot Newer,
    IReadOnlyList<Eu5MetricChange> Metrics,
    Eu5ListChange Wars,
    Eu5ListChange Allies,
    Eu5ListChange Subjects,
    Eu5ListChange Rivals);

public static class Eu5SaveComparison
{
    /// <summary>Compared metrics, in output order. A metric is omitted when either save lacks it.</summary>
    public static IReadOnlyList<string> MetricIds { get; } =
    [
        "treasury", "income", "expenses", "debt", "stability", "prestige", "manpower", "sailors", "population",
        "regularTroops", "leviesAvailable",
        "locationCount", "expectedArmySize", "expectedNavySize", "warExhaustion", "inflation"
    ];

    /// <summary>Compares two save file names, or previous versus latest when both are null.</summary>
    public static Eu5SaveComparisonResult Compare(Eu5SnapshotService snapshots, string? olderSave, string? newerSave)
    {
        if ((olderSave is null) != (newerSave is null))
            throw new ArgumentException("Provide both olderSave and newerSave, or neither for previous versus latest.");
        if (olderSave is null)
        {
            var recent = snapshots.ListRecentSaves();
            if (recent.Count < 2) throw new InvalidOperationException("At least two EU5 saves are required. Create another manual save.");
            olderSave = recent[1].FileName;
            newerSave = recent[0].FileName;
        }
        return Compare(snapshots.LoadSave(olderSave), snapshots.LoadSave(newerSave!));
    }

    public static Eu5SaveComparisonResult Compare(Eu5SaveSnapshot older, Eu5SaveSnapshot newer)
    {
        if (older.Save.LastWriteTimeUtc > newer.Save.LastWriteTimeUtc)
            (older, newer) = (newer, older);
        if (older.Snapshot.Metadata.PlaythroughId != newer.Snapshot.Metadata.PlaythroughId
            || older.Snapshot.Player.Tag != newer.Snapshot.Player.Tag)
            throw new InvalidOperationException("Choose saves from the same playthrough and player country.");
        var before = older.Snapshot;
        var after = newer.Snapshot;
        var metrics = MetricIds.Select(Eu5Metrics.Get)
            .Select(metric => (metric.Id, Before: metric.Read(before), After: metric.Read(after)))
            .Where(row => row.Before is not null && row.After is not null)
            .Select(row => new Eu5MetricChange(row.Id, row.Before!.Value, row.After!.Value)).ToArray();
        return new(older, newer, metrics,
            Changes(before.Wars.Select(WarKey), after.Wars.Select(WarKey)),
            Changes(before.Diplomacy.Allies.Select(row => row.Tag), after.Diplomacy.Allies.Select(row => row.Tag)),
            Changes(before.Diplomacy.Subjects.Select(SubjectKey), after.Diplomacy.Subjects.Select(SubjectKey)),
            Changes(before.Diplomacy.Rivals.Select(row => row.Tag), after.Diplomacy.Rivals.Select(row => row.Tag)));
    }

    private static string SubjectKey(Eu5Subject subject) => $"{subject.Tag}:{subject.SubjectType}";

    private static string WarKey(Eu5War war) =>
        $"{war.Name}:{war.OriginalAttackerTag}:{war.OriginalDefenderTag}:{string.Join(',', war.Participants.Select(row => row.Tag).Order(StringComparer.Ordinal))}";

    private static Eu5ListChange Changes(IEnumerable<string> before, IEnumerable<string> after)
    {
        var first = before.ToArray();
        var second = after.ToArray();
        return new(second.Except(first).Order(StringComparer.Ordinal).ToArray(), first.Except(second).Order(StringComparer.Ordinal).ToArray());
    }
}
