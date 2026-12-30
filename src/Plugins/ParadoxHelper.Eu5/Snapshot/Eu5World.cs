namespace ParadoxHelper.Eu5.Snapshot;

/// <summary>World-wide data that analysis needs and an agent never reads directly; cached next to the snapshot of the same save.</summary>
/// <param name="GameCodeHash">Commit hash of the game build that wrote the save.</param>
/// <param name="HasPlayset">The save records a mod playset.</param>
/// <param name="LocationNames">Every location in id order, first id 1. Empty when the save has no such list.</param>
public sealed record Eu5World(
    int SchemaVersion,
    bool HasPlayset,
    IReadOnlyList<string> LocationNames,
    IReadOnlyList<Eu5WorldLocation> Locations,
    IReadOnlyList<Eu5WorldCountry> Countries,
    IReadOnlyList<Eu5Dependency> Dependencies,
    string? GameCodeHash = null);

/// <param name="PossibleTax">Tax base without control losses; 0 when the save has no value.</param>
public sealed record Eu5WorldLocation(int Id, double PossibleTax, int? OwnerId = null);

/// <param name="GreatPowerPoints">0 when the save has no value: the game leaves zero out.</param>
public sealed record Eu5WorldCountry(int Id, string Tag, bool GreatPower, bool RegionalPower, int GreatPowerPoints, int? GreatPowerRank = null);

public sealed record Eu5Dependency(int OverlordId, int SubjectId);
