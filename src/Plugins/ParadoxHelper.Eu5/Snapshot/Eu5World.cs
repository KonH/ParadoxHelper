namespace ParadoxHelper.Eu5.Snapshot;

/// <summary>World-wide data that analysis needs and an agent never reads directly; cached next to the snapshot of the same save.</summary>
/// <param name="GameCodeHash">Commit hash of the game build that wrote the save.</param>
/// <param name="HasPlayset">The save records a mod playset.</param>
/// <param name="Levies">Null when the save has no population data.</param>
/// <param name="LocationNames">Every location in id order, first id 1. Empty when the save has no such list.</param>
public sealed record Eu5World(
    int SchemaVersion,
    bool HasPlayset,
    IReadOnlyList<string> LocationNames,
    IReadOnlyList<Eu5WorldLocation> Locations,
    IReadOnlyList<Eu5WorldCountry> Countries,
    IReadOnlyList<Eu5Dependency> Dependencies,
    string? GameCodeHash = null,
    Eu5LevyData? Levies = null);

/// <param name="PossibleTax">Tax base without control losses; 0 when the save has no value.</param>
public sealed record Eu5WorldLocation(int Id, double PossibleTax, int? OwnerId = null);

/// <param name="GreatPowerPoints">0 when the save has no value: the game leaves zero out.</param>
public sealed record Eu5WorldCountry(int Id, string Tag, bool GreatPower, bool RegionalPower, int GreatPowerPoints, int? GreatPowerRank = null);

public sealed record Eu5Dependency(int OverlordId, int SubjectId);

/// <summary>What the save says about army levies; the rules to turn it into troops come from the installed game.</summary>
/// <param name="SourceNames">Things that can modify levies, as <c>game folder/name</c>.</param>
public sealed record Eu5LevyData(IReadOnlyList<string> EnabledDlcs, IReadOnlyList<string> SourceNames, IReadOnlyList<Eu5LevyCountry> Countries);

/// <summary>Levy inputs of a country with populated locations.</summary>
/// <param name="Sources">Indexes into <see cref="Eu5LevyData.SourceNames"/>.</param>
/// <param name="ScaledSources">Sources that apply in part or several times.</param>
/// <param name="BeingRaised">Levies on their way to the army, in thousands of people.</param>
public sealed record Eu5LevyCountry(
    int CountryId,
    string? GovernmentType,
    IReadOnlyList<int> Sources,
    IReadOnlyList<Eu5NamedAmount> ScaledSources,
    IReadOnlyList<Eu5NamedAmount> EstateSatisfaction,
    IReadOnlyList<Eu5LevyPops> Pops,
    double BeingRaised);

/// <summary>Pops that follow the same levy rules. Sizes are thousands of people multiplied by the control of their location.</summary>
/// <param name="Accepted">Primary or accepted culture.</param>
/// <param name="Count">Number of pops in the group.</param>
/// <param name="Ready">The part of <paramref name="Size"/> that can be raised now.</param>
public sealed record Eu5LevyPops(string Type, string? Estate, string? Culture, bool Accepted, int Count, double Size, double Ready);
