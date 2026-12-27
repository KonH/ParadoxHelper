namespace ParadoxHelper.Eu5.Snapshot;

public sealed record Eu5Snapshot(
    int SchemaVersion,
    Eu5SnapshotMetadata Metadata,
    Eu5PlayerCountry Player,
    Eu5Diplomacy Diplomacy,
    IReadOnlyList<Eu5War> Wars,
    IReadOnlyList<Eu5Estate> Estates,
    Eu5Market? Market = null,
    IReadOnlyList<Eu5CountrySummary> OtherCountries = null!);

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
    string? Religion = null,
    string? Culture = null,
    int LocationCount = 0,
    double? Population = null,
    double? Stability = null,
    double? Prestige = null,
    bool GreatPower = false,
    int? GreatPowerRank = null,
    IReadOnlyList<Eu5NamedAmount> ProducedGoods = null!);

public sealed record Eu5Government(
    string? Type = null,
    IReadOnlyList<string> Reforms = null!,
    Eu5Ruler? Ruler = null,
    Eu5Ruler? Regent = null,
    double? GovernmentPower = null);

public sealed record Eu5Ruler(int CharacterId, string? FirstName = null, string? LastName = null);

public sealed record Eu5Finances(
    double? Treasury = null,
    double? Income = null,
    double? Expenses = null,
    IReadOnlyList<Eu5NamedAmount> IncomeBreakdown = null!,
    IReadOnlyList<Eu5NamedAmount> MaintenanceBreakdown = null!,
    double? Debt = null,
    int LoanCount = 0,
    double? Inflation = null);

public sealed record Eu5Military(
    double? Manpower = null,
    double? MaxManpower = null,
    double? Sailors = null,
    double? MaxSailors = null,
    double? ExpectedArmySize = null,
    double? ExpectedNavySize = null,
    int UnitCount = 0,
    int SubunitCount = 0,
    double? WarExhaustion = null);

public sealed record Eu5NamedAmount(string Name, double Amount);

public sealed record Eu5Diplomacy(
    IReadOnlyList<Eu5TaggedCountry> Allies,
    IReadOnlyList<Eu5Subject> Subjects,
    Eu5TaggedCountry? Overlord = null,
    IReadOnlyList<Eu5TaggedCountry> Rivals = null!,
    IReadOnlyList<Eu5Relation> Relations = null!);

public sealed record Eu5Subject(string Tag, int CountryId, string SubjectType);

public sealed record Eu5TaggedCountry(string Tag, int CountryId);

public sealed record Eu5Relation(string Tag, int CountryId, string? Disposition = null, double? TimedOpinion = null);

public sealed record Eu5War(
    string Name,
    string? OriginalAttackerTag = null,
    string? OriginalDefenderTag = null,
    double? AttackerScore = null,
    double? DefenderScore = null,
    IReadOnlyList<Eu5WarParticipant> Participants = null!);

public sealed record Eu5WarParticipant(
    string Tag,
    int CountryId,
    string? Side = null,
    string? Status = null,
    IReadOnlyList<Eu5NamedAmount> Score = null!,
    double? Participation = null);

public sealed record Eu5Estate(
    string Type,
    double? Satisfaction = null,
    double? WealthImpact = null,
    double? Gold = null,
    bool? Exists = null);

public sealed record Eu5Market(
    int MarketId,
    int? CenterLocationId = null,
    double? FoodPrice = null,
    double? Population = null,
    IReadOnlyList<Eu5GoodPrice> Goods = null!);

public sealed record Eu5GoodPrice(string Name, double Price, double? Supply = null, double? Demand = null);

public sealed record Eu5CountrySummary(
    string Tag,
    int CountryId,
    double? Treasury = null,
    double? Population = null,
    double? ExpectedArmySize = null,
    double? ExpectedNavySize = null,
    int LocationCount = 0,
    bool Rival = false,
    bool AtWar = false);
