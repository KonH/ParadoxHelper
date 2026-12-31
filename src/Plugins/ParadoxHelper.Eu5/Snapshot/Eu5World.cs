namespace ParadoxHelper.Eu5.Snapshot;

/// <summary>World-wide data that analysis needs and an agent never reads directly; cached next to the snapshot of the same save.</summary>
/// <param name="GameCodeHash">Commit hash of the game build that wrote the save.</param>
/// <param name="HasPlayset">The save records a mod playset.</param>
/// <param name="Diplomacy">Who fights with and against whom.</param>
/// <param name="Levies">Null when the save has no population data.</param>
/// <param name="Trade">Null when the save has no trade paths.</param>
/// <param name="LocationNames">Every location in id order, first id 1. Empty when the save has no such list.</param>
public sealed record Eu5World(
    int SchemaVersion,
    bool HasPlayset,
    IReadOnlyList<string> LocationNames,
    IReadOnlyList<Eu5WorldLocation> Locations,
    IReadOnlyList<Eu5WorldCountry> Countries,
    IReadOnlyList<Eu5Dependency> Dependencies,
    Eu5WorldDiplomacy Diplomacy,
    string? GameCodeHash = null,
    Eu5LevyData? Levies = null,
    Eu5TradeData? Trade = null,
    Eu5ProductionData? Production = null);

/// <param name="PossibleTax">Tax base without control losses; 0 when the save has no value.</param>
public sealed record Eu5WorldLocation(int Id, double PossibleTax, int? OwnerId = null);

/// <param name="NameKey">Localization key of the country name.</param>
/// <param name="Manpower">People; null without currency data.</param>
/// <param name="GreatPowerPoints">0 when the save has no value: the game leaves zero out.</param>
public sealed record Eu5WorldCountry(int Id, string Tag, bool GreatPower, bool RegionalPower, int GreatPowerPoints, int? GreatPowerRank = null, double? Manpower = null, string? NameKey = null);

public sealed record Eu5Dependency(int OverlordId, int SubjectId, string Type);

/// <param name="PlayerLastWars">Ended wars of the player, the last one per opponent.</param>
/// <param name="Countries">Only countries that have such facts.</param>
public sealed record Eu5WorldDiplomacy(
    IReadOnlyList<Eu5WorldRelation> Relations,
    IReadOnlyList<Eu5WorldOrganization> Organizations,
    IReadOnlyList<Eu5CasusBelli> CasusBelli,
    IReadOnlyList<Eu5WorldWar> Wars,
    IReadOnlyList<Eu5LastWar> PlayerLastWars,
    IReadOnlyList<Eu5CountryFacts> Countries);

/// <summary>What the war rules of the game can ask about a country.</summary>
/// <param name="Modifiers">Names of timed modifiers.</param>
public sealed record Eu5CountryFacts(int CountryId, IReadOnlyList<string> Variables, IReadOnlyList<string> Modifiers, IReadOnlyList<string> Reforms);

/// <summary>A scripted relation such as <c>alliance</c>; in a one-way relation the first country is the giver.</summary>
public sealed record Eu5WorldRelation(string Type, int FirstId, int SecondId);

/// <param name="Policies">Active policies of its laws, the oldest first.</param>
/// <param name="Statuses">Members by special status, such as <c>free_city</c>.</param>
/// <param name="TargetId">The country a coalition is against.</param>
/// <param name="LeaderId">Null when the organization has no leader now.</param>
public sealed record Eu5WorldOrganization(
    string Type,
    IReadOnlyList<int> MemberIds,
    IReadOnlyList<string> Policies,
    IReadOnlyDictionary<string, IReadOnlyList<int>> Statuses,
    IReadOnlyList<string> Variables,
    IReadOnlyList<string> Modifiers,
    int? TargetId = null,
    int? LeaderId = null);

public sealed record Eu5CasusBelli(string Type, int HolderId, int TargetId, string? Expires = null);

/// <summary>Active participants of a running war.</summary>
/// <param name="RevolterId">The active instigator of a civil war.</param>
public sealed record Eu5WorldWar(IReadOnlyList<int> AttackerIds, IReadOnlyList<int> DefenderIds, int? RevolterId = null);

public sealed record Eu5LastWar(int CountryId, string Date);

/// <summary>What the save says about army levies; the rules to turn it into troops come from the installed game.</summary>
/// <param name="SourceNames">Things that can modify levies, as <c>game folder/name</c>.</param>
public sealed record Eu5LevyData(IReadOnlyList<string> EnabledDlcs, IReadOnlyList<string> SourceNames, IReadOnlyList<Eu5LevyCountry> Countries);

/// <summary>Levy inputs of a country with populated locations.</summary>
/// <param name="Sources">Indexes into <see cref="Eu5LevyData.SourceNames"/>.</param>
/// <param name="ScaledSources">Sources that apply in part or several times.</param>
public sealed record Eu5LevyCountry(
    int CountryId,
    string? GovernmentType,
    IReadOnlyList<int> Sources,
    IReadOnlyList<Eu5NamedAmount> ScaledSources,
    IReadOnlyList<Eu5NamedAmount> EstateSatisfaction,
    IReadOnlyList<Eu5LevyPops> Pops);

/// <summary>Pops that follow the same levy rules. Sizes are thousands of people multiplied by the control of their location.</summary>
/// <param name="Accepted">Primary or accepted culture.</param>
/// <param name="Count">Number of pops in the group.</param>
/// <param name="Ready">The part of <paramref name="Size"/> that can be raised now.</param>
public sealed record Eu5LevyPops(string Type, string? Estate, string? Culture, bool Accepted, int Count, double Size, double Ready);
