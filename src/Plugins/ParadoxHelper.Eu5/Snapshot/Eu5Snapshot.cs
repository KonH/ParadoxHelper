namespace ParadoxHelper.Eu5.Snapshot;

/// <summary>
/// Player and world facts of one save. Populations, manpower, sailors and troops are people; the save stores thousands.
/// </summary>
public sealed record Eu5Snapshot(
    int SchemaVersion,
    Eu5SnapshotMetadata Metadata,
    Eu5PlayerCountry Player,
    Eu5Diplomacy Diplomacy,
    IReadOnlyList<Eu5War> Wars,
    IReadOnlyList<Eu5Estate> Estates,
    IReadOnlyList<Eu5CountrySummary> OtherCountries,
    Eu5Market? Market = null);

public sealed record Eu5SnapshotMetadata(
    string Date,
    string GameVersion,
    string PlaythroughName,
    string PlaythroughId,
    string SaveLabel,
    string PlayerName,
    bool? Ironman = null);

public sealed record Eu5PlayerCountry(
    string Tag,
    int CountryId,
    Eu5Government Government,
    Eu5Finances Finances,
    Eu5Military Military,
    int LocationCount,
    bool GreatPower,
    IReadOnlyList<Eu5NamedAmount> ProducedGoods,
    string? Religion = null,
    string? Culture = null,
    double? Population = null,
    double? Stability = null,
    double? Prestige = null,
    int? GreatPowerRank = null);

public sealed record Eu5Government(
    IReadOnlyList<string> Reforms,
    string? Type = null,
    Eu5Ruler? Ruler = null,
    Eu5Ruler? Regent = null,
    double? GovernmentPower = null);

public sealed record Eu5Ruler(int CharacterId, string? FirstName = null, string? LastName = null);

public sealed record Eu5Finances(
    IReadOnlyList<Eu5NamedAmount> IncomeBreakdown,
    IReadOnlyList<Eu5NamedAmount> MaintenanceBreakdown,
    int? LoanCount = null,
    double? Treasury = null,
    double? Income = null,
    double? Expenses = null,
    double? Debt = null,
    double? Inflation = null);

public sealed record Eu5Military(
    int UnitCount,
    int SubunitCount,
    double? Manpower = null,
    double? MaxManpower = null,
    double? Sailors = null,
    double? MaxSailors = null,
    double? ExpectedArmySize = null,
    double? ExpectedNavySize = null,
    double? WarExhaustion = null,
    Eu5Army? Army = null,
    Eu5LevyEstimate? Levies = null);

/// <summary>Current strength of land regiments, without prisoners of war, and the levies on their way.</summary>
/// <param name="Regulars">Standing army: neither levies nor mercenaries.</param>
/// <param name="Mercenaries">Hired mercenaries, counted for the country that commands them.</param>
/// <param name="LeviesBeingRaised">Ordered but not in the field yet; neither <paramref name="RaisedLevies"/> nor available levies include them.</param>
public sealed record Eu5Army(double Regulars, double RaisedLevies, double Mercenaries, double LeviesBeingRaised = 0);

/// <summary>
/// Army levies a country can still raise, computed with the rules of the installed game each time a save is loaded, so it is not cached.
/// </summary>
/// <param name="Available">Can be raised now.</param>
/// <param name="Maximum">With every province recovered and controlled, and every estate willing.</param>
/// <param name="Unavailable">Why there is no estimate.</param>
public sealed record Eu5LevyEstimate(double? Available = null, double? Maximum = null, string? Unavailable = null);

public sealed record Eu5NamedAmount(string Name, double Amount);

public sealed record Eu5Diplomacy(
    IReadOnlyList<Eu5TaggedCountry> Allies,
    IReadOnlyList<Eu5Subject> Subjects,
    IReadOnlyList<Eu5TaggedCountry> Rivals,
    IReadOnlyList<Eu5Relation> Relations,
    Eu5TaggedCountry? Overlord = null);

public sealed record Eu5Subject(string Tag, int CountryId, string SubjectType);

public sealed record Eu5TaggedCountry(string Tag, int CountryId);

public sealed record Eu5Relation(string Tag, int CountryId, string? Disposition = null, double? TimedOpinion = null);

public sealed record Eu5War(
    string Name,
    IReadOnlyList<Eu5WarParticipant> Participants,
    string? OriginalAttackerTag = null,
    string? OriginalDefenderTag = null,
    double? AttackerScore = null,
    double? DefenderScore = null);

public sealed record Eu5WarParticipant(
    string Tag,
    int CountryId,
    IReadOnlyList<Eu5NamedAmount> Score,
    string? Side = null,
    string? Status = null,
    double? Participation = null);

public sealed record Eu5Estate(
    string Type,
    double? Satisfaction = null,
    double? WealthImpact = null,
    double? Gold = null,
    bool? Exists = null);

public sealed record Eu5Market(
    int MarketId,
    IReadOnlyList<Eu5GoodPrice> Goods,
    int? CenterLocationId = null,
    double? FoodPrice = null,
    double? Population = null);

public sealed record Eu5GoodPrice(string Name, double Price, double? Supply = null, double? Demand = null);

public sealed record Eu5CountrySummary(
    string Tag,
    int CountryId,
    int LocationCount,
    bool Rival,
    bool AtWar,
    double? Treasury = null,
    double? Population = null,
    double? ExpectedArmySize = null,
    double? ExpectedNavySize = null,
    Eu5Army? Army = null,
    Eu5LevyEstimate? Levies = null);
