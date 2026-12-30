using ParadoxHelper.Eu5.Install;
using ParadoxHelper.Eu5.Runtime;
using ParadoxHelper.Eu5.Snapshot;

namespace ParadoxHelper.Eu5.Analysis;

/// <summary>Saved great power facts, plus area projections when the installed game matches the save.</summary>
/// <param name="PointsVersusWeakest">Player points minus those of the weakest great power.</param>
/// <param name="AreasUnavailable">Why there is no area projection.</param>
public sealed record Eu5GreatPowerReport(
    Eu5GreatPowerStanding Player,
    int GreatPowerCount,
    Eu5GreatPowerStanding? WeakestGreatPower,
    int? PointsVersusWeakest,
    string? OverlordTag,
    Eu5GreatPowerAreas? Areas,
    string? AreasUnavailable);

public sealed record Eu5GreatPowerStanding(string Tag, bool GreatPower, int Points, int? Rank);

/// <param name="StartPoints">Saved points, or for a subject the points its land would give after independence.</param>
/// <param name="PointsAboveGreatPower">Start points minus the great power threshold; negative when points are missing.</param>
/// <param name="PointsWithAllCandidates">Start points plus every candidate area. Below a threshold, there is no route to it in the regions in reach.</param>
/// <param name="FewestLocationsRoute">Cheapest candidate areas, by number of locations, that reach the threshold; null when it is reached or cannot be.</param>
public sealed record Eu5GreatPowerAreas(
    int GreatPowerThreshold,
    int RegionalPowerThreshold,
    int StartPoints,
    int PointsAboveGreatPower,
    int PointsWithAllCandidates,
    Eu5GreatPowerCheck Check,
    IReadOnlyList<string> Warnings,
    IReadOnlyList<Eu5CountedArea> Counted,
    IReadOnlyList<Eu5CandidateArea> Candidates,
    int CandidatesOmitted,
    Eu5AreaRoute? RegionalPowerRoute,
    Eu5AreaRoute? FewestLocationsRoute);

/// <summary>How well the recomputed points of independent countries match the points in the save.</summary>
public sealed record Eu5GreatPowerCheck(bool SameGameBuild, int CountriesCompared, int CountriesExact, int LargestDifference, int PlayerRecomputedPoints);

/// <param name="Spare">Locations that can be lost before the area stops counting, with land of subjects counted in full.</param>
/// <param name="SpareWithoutSubjects">The same for own land only; negative when the area counts only because of subjects.</param>
public sealed record Eu5CountedArea(string Area, string Region, int Points, int Owned, int HeldBySubjects, int Needed, int Spare, int SpareWithoutSubjects);

/// <param name="Missing">Locations still needed under direct ownership.</param>
/// <param name="MissingIfSubjectsCount">Locations still needed when land of subjects counts in full.</param>
public sealed record Eu5CandidateArea(string Area, string Region, int Points, int Owned, int HeldBySubjects, int Needed, int Missing, int MissingIfSubjectsCount, IReadOnlyList<Eu5AreaHolder> Holders);

/// <param name="Tag">Null for land without an owner.</param>
/// <param name="Locations">Location keys; null when there are too many to list.</param>
public sealed record Eu5AreaHolder(string? Tag, int Count, string? Relation, string? OverlordTag, IReadOnlyList<string>? Locations);

public sealed record Eu5AreaRoute(int TargetPoints, int ProjectedPoints, int Locations, IReadOnlyList<string> Areas);

public static class Eu5GreatPower
{
    private const int MaxCandidates = 12;
    private const int MaxListedLocations = 10;
    private const int MaxAreaPoints = 20;
    // The checked saves of two game versions match for 84% of countries or more; the game refreshes points less often than land.
    private const double MinimumExactShare = 0.75;

    public static Eu5GreatPowerReport Compute(Eu5SaveWorld loaded, Eu5GameFiles files)
    {
        var (snapshot, world) = (loaded.Save.Snapshot, loaded.World);
        var player = world.Countries.Single(country => country.Id == snapshot.Player.CountryId);
        var greatPowers = world.Countries.Where(country => country.GreatPower).ToArray();
        if (greatPowers.FirstOrDefault(country => country.GreatPowerPoints == 0) is { } unknown)
            throw new InvalidDataException($"The save marks {unknown.Tag} as a great power but has no points for it. The save format may have changed.");
        var weakest = greatPowers.OrderBy(country => country.GreatPowerPoints).ThenByDescending(country => country.GreatPowerRank).FirstOrDefault();
        Eu5GreatPowerAreas? areas = null;
        string? unavailable = null;
        try { areas = ComputeAreas(snapshot, world, player, files); }
        catch (Eu5InstallException exception) { unavailable = exception.Message; }
        return new(Standing(player), greatPowers.Length, weakest is null ? null : Standing(weakest),
            player.GreatPowerPoints - weakest?.GreatPowerPoints, snapshot.Diplomacy.Overlord?.Tag, areas, unavailable);
    }

    private static Eu5GreatPowerStanding Standing(Eu5WorldCountry country) =>
        new(country.Tag, country.GreatPower, country.GreatPowerPoints, country.GreatPowerRank);

    private static Eu5GreatPowerAreas ComputeAreas(Eu5Snapshot snapshot, Eu5World world, Eu5WorldCountry player, Eu5GameFiles files)
    {
        var install = files.Locate();
        var map = files.GetMap(install);
        map.RequireSameMap(world);
        var rules = map.GreatPower;
        var countries = world.Countries.ToDictionary(country => country.Id);
        var overlords = world.Dependencies.ToLookup(link => link.SubjectId, link => link.OverlordId);
        var holdings = Holdings(world, map);
        var points = holdings.ToDictionary(area => area.Area, _ => 0);
        var taxes = holdings.Select(area => area.PossibleTax).Where(tax => tax > 0).Order().ToArray();
        if (taxes.Length == 0)
            throw new Eu5InstallException("The save has no tax base for any area, so area points cannot be computed.");
        var median = (taxes[(taxes.Length - 1) / 2] + taxes[taxes.Length / 2]) / 2;
        foreach (var area in holdings)
            points[area.Area] = (int)Math.Clamp(Math.Round(area.PossibleTax / (median / rules.AreaWealthDivisor)), 1, MaxAreaPoints);

        var totals = new Dictionary<int, int>();
        foreach (var area in holdings)
        foreach (var id in Controlled(area.Owners, overlords).Where(pair => pair.Value >= Needed(area.Area)).Select(pair => pair.Key))
            totals[id] = totals.GetValueOrDefault(id) + points[area.Area];

        var landed = world.Locations.Select(location => location.OwnerId).ToHashSet();
        var compared = world.Countries.Where(country => landed.Contains(country.Id) && !overlords.Contains(country.Id)
            && (country.GreatPowerPoints > 0 || totals.ContainsKey(country.Id))).ToArray();
        var differences = compared.Select(country => Math.Abs(country.GreatPowerPoints - totals.GetValueOrDefault(country.Id))).ToArray();
        var check = new Eu5GreatPowerCheck(world.GameCodeHash is { } hash && files.IsBuild(install, hash), compared.Length,
            differences.Count(difference => difference == 0), differences.DefaultIfEmpty().Max(), totals.GetValueOrDefault(player.Id));
        RequireMatchingRules(world, rules, check);
        var isSubject = overlords.Contains(player.Id);
        var start = isSubject ? check.PlayerRecomputedPoints : player.GreatPowerPoints;

        var counted = new List<Eu5CountedArea>();
        var open = new List<(Holding Area, int Owned, int Subjects)>();
        foreach (var area in holdings)
        {
            var owned = area.Owners.GetValueOrDefault(player.Id);
            var subjects = Controlled(area.Owners, overlords).GetValueOrDefault(player.Id) - owned;
            var needed = Needed(area.Area);
            if (owned + subjects >= needed)
                counted.Add(new(area.Area.Name, area.Area.Region, points[area.Area], owned, subjects, needed, owned + subjects - needed, owned - needed));
            else
                open.Add((area, owned, subjects));
        }

        // The save has no adjacency, so reach is approximated by the regions where the country or its subjects hold land.
        var regions = holdings.Where(area => Controlled(area.Owners, overlords).ContainsKey(player.Id)).Select(area => area.Area.Region).ToHashSet();
        var candidates = open.Where(item => regions.Contains(item.Area.Area.Region))
            .Select(item => new Eu5CandidateArea(item.Area.Area.Name, item.Area.Area.Region, points[item.Area.Area], item.Owned, item.Subjects,
                Needed(item.Area.Area), Needed(item.Area.Area) - item.Owned, Needed(item.Area.Area) - item.Owned - item.Subjects, Holders(item.Area, snapshot, player.Id, countries, overlords, map)))
            .OrderByDescending(area => (double)area.Points / area.Missing).ThenBy(area => area.Missing).ThenBy(area => area.Area, StringComparer.Ordinal)
            .ToArray();
        var regional = Route(rules.RegionalPowerPoints, start, candidates);
        var great = Route(rules.GreatPowerPoints, start, candidates);
        var inRoutes = new[] { regional, great }.SelectMany(route => route?.Areas ?? []).ToHashSet();
        var shown = candidates.Where((area, index) => index < MaxCandidates || inRoutes.Contains(area.Area)).ToArray();
        return new(rules.GreatPowerPoints, rules.RegionalPowerPoints, start, start - rules.GreatPowerPoints, start + candidates.Sum(area => area.Points), check,
            Warnings(snapshot, world, check, player, isSubject, counted), counted.OrderByDescending(area => area.Points).ThenBy(area => area.Spare).ToArray(),
            shown, candidates.Length - shown.Length, regional, great);
    }

    /// <summary>The installed rules must explain the status and points that the game itself saved.</summary>
    private static void RequireMatchingRules(Eu5World world, Eu5GreatPowerRules rules, Eu5GreatPowerCheck check)
    {
        if (world.Countries.FirstOrDefault(country => country.GreatPower != country.GreatPowerPoints >= rules.GreatPowerPoints
                || country.RegionalPower != (country.GreatPowerPoints >= rules.RegionalPowerPoints && !country.GreatPower)) is { } wrong)
            throw new Eu5InstallException($"The great power thresholds of the installed game ({rules.GreatPowerPoints} and {rules.RegionalPowerPoints}) do not explain this save: {wrong.Tag} has {wrong.GreatPowerPoints} points.");
        if (check.CountriesCompared == 0 || check.CountriesExact < check.CountriesCompared * MinimumExactShare)
            throw new Eu5InstallException($"The great power area rule does not explain this save: only {check.CountriesExact} of {check.CountriesCompared} countries match their saved points.");
    }

    private static List<string> Warnings(Eu5Snapshot snapshot, Eu5World world, Eu5GreatPowerCheck check, Eu5WorldCountry player, bool isSubject, List<Eu5CountedArea> counted)
    {
        var warnings = new List<string>();
        if (isSubject)
            warnings.Add($"The country is a subject and has no points of its own. The projection starts from the {check.PlayerRecomputedPoints} points its land would give after independence.");
        else if (check.PlayerRecomputedPoints != player.GreatPowerPoints)
            warnings.Add($"Recomputed points of the player are {check.PlayerRecomputedPoints}, the save has {player.GreatPowerPoints}. Area points can be off by the difference.");
        if (world.GameCodeHash is null)
            warnings.Add("The save does not say which game build wrote it, so the installed rules may differ from it.");
        else if (!check.SameGameBuild)
            warnings.Add($"The installed game is not the build that wrote this save ({snapshot.Metadata.GameVersion}). The locations are the same, but areas, thresholds and the area rule come from the installed build.");
        if (check.CountriesExact < check.CountriesCompared)
            warnings.Add($"{check.CountriesCompared - check.CountriesExact} of {check.CountriesCompared} countries differ from their saved points, by up to {check.LargestDifference}.");
        if (counted.Any(area => area.HeldBySubjects > 0))
            warnings.Add("Some counted areas include land of subjects, counted in full. The game says subjects count at a reduced rate; the exact rate is not confirmed.");
        return warnings;
    }

    private sealed record Holding(Eu5MapArea Area, double PossibleTax, Dictionary<int, int> Owners, IReadOnlyList<Eu5WorldLocation> Locations);

    private static Holding[] Holdings(Eu5World world, Eu5MapCatalog map)
    {
        var locations = world.Locations.ToDictionary(location => location.Id);
        return map.Areas.Select(area =>
        {
            var present = area.LocationIds.Select(id => locations.GetValueOrDefault(id) ?? new(id, 0)).ToArray();
            var owners = present.Where(location => location.OwnerId is not null).GroupBy(location => location.OwnerId!.Value)
                .ToDictionary(group => group.Key, group => group.Count());
            return new Holding(area, present.Sum(location => location.PossibleTax), owners, present);
        }).ToArray();
    }

    private static int Needed(Eu5MapArea area) => (area.LocationIds.Count * 2 + 2) / 3;

    /// <summary>
    /// Locations per country, with those of direct and indirect subjects added in full. The game text says "reduced rate",
    /// but full weight is the only one of the tested weights that reproduces every country of the 1.4.10 sample save.
    /// </summary>
    private static Dictionary<int, int> Controlled(Dictionary<int, int> owners, ILookup<int, int> overlords)
    {
        var controlled = new Dictionary<int, int>();
        foreach (var (owner, count) in owners)
        foreach (var id in WithOverlords(owner, overlords))
            controlled[id] = controlled.GetValueOrDefault(id) + count;
        return controlled;
    }

    private static HashSet<int> WithOverlords(int country, ILookup<int, int> overlords)
    {
        var seen = new HashSet<int> { country };
        var queue = new Queue<int>(seen);
        while (queue.TryDequeue(out var current))
        foreach (var overlord in overlords[current])
            if (seen.Add(overlord))
                queue.Enqueue(overlord);
        return seen;
    }

    private static Eu5AreaHolder[] Holders(Holding area, Eu5Snapshot snapshot, int playerId, Dictionary<int, Eu5WorldCountry> countries,
        ILookup<int, int> overlords, Eu5MapCatalog map) => area.Locations.Where(location => location.OwnerId != playerId)
        .GroupBy(location => location.OwnerId).OrderByDescending(group => group.Count())
        .Select(group => new Eu5AreaHolder(group.Key is { } id ? countries[id].Tag : null, group.Count(),
            group.Key is { } owner ? Relation(owner, snapshot, playerId, overlords) : "unowned",
            group.Key is { } subject && overlords[subject].Any() ? countries[overlords[subject].First()].Tag : null,
            group.Count() <= MaxListedLocations ? group.Select(location => map.LocationNames[location.Id - 1]).ToArray() : null)).ToArray();

    private static string? Relation(int owner, Eu5Snapshot snapshot, int playerId, ILookup<int, int> overlords) =>
        WithOverlords(owner, overlords).Contains(playerId) ? "subject"
        : snapshot.Diplomacy.Overlord?.CountryId == owner ? "overlord"
        : snapshot.OtherCountries.Any(country => country.CountryId == owner && country.AtWar) ? "atWar"
        : snapshot.Diplomacy.Allies.Any(country => country.CountryId == owner) ? "ally"
        : snapshot.Diplomacy.Rivals.Any(country => country.CountryId == owner) ? "rival" : null;

    private static Eu5AreaRoute? Route(int target, int points, IReadOnlyList<Eu5CandidateArea> candidates)
    {
        var gap = target - points;
        if (gap <= 0)
            return null;
        var best = new (int Locations, Eu5CandidateArea[] Areas)?[gap + 1];
        best[0] = (0, []);
        foreach (var area in candidates)
        for (var from = gap - 1; from >= 0; from--)
        {
            if (best[from] is not { } current)
                continue;
            var to = Math.Min(gap, from + area.Points);
            if (best[to] is not { } known || current.Locations + area.Missing < known.Locations)
                best[to] = (current.Locations + area.Missing, [.. current.Areas, area]);
        }

        return best[gap] is { } route
            ? new(target, points + route.Areas.Sum(area => area.Points), route.Locations, route.Areas.Select(area => area.Area).ToArray())
            : null;
    }
}
