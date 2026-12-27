namespace ParadoxHelper.Eu5.Snapshot;

public sealed record Eu5Snapshot(
    int SchemaVersion,
    Eu5SnapshotMetadata Metadata,
    Eu5PlayerCountry Player,
    Eu5Diplomacy Diplomacy,
    IReadOnlyList<Eu5War> Wars,
    IReadOnlyList<Eu5Estate> Estates,
    Eu5Market? Market,
    IReadOnlyList<Eu5CountrySummary> OtherCountries);

public sealed record Eu5SnapshotMetadata(
    string Date,
    string GameVersion,
    string PlaythroughName,
    string PlaythroughId,
    string SaveLabel,
    string PlayerTag,
    string PlayerName,
    bool Ironman);

public sealed record Eu5PlayerCountry(
    string Tag,
    string Name,
    int CountryId,
    string? GovernmentType,
    IReadOnlyList<string> GovernmentReforms,
    Eu5Ruler? Ruler,
    string? Religion,
    string? Culture,
    double? Treasury,
    double? Income,
    double? Expenses,
    IReadOnlyList<Eu5NamedAmount> ExpenseBreakdown,
    double? Debt,
    int LoanCount,
    double? Stability,
    double? Prestige,
    double? Legitimacy,
    double? RepublicanTradition,
    double? Manpower,
    double? MaxManpower,
    double? Sailors,
    double? MaxSailors,
    double? ExpectedArmySize,
    double? ExpectedNavySize,
    int ArmyStackCount,
    int SubunitCount,
    int LocationCount,
    double? Population,
    double? WarExhaustion,
    double? Inflation,
    bool GreatPower,
    int? GreatPowerRank);

public sealed record Eu5Ruler(
    int CharacterId,
    string FirstName,
    string LastName);

public sealed record Eu5NamedAmount(string Name, double Amount);

public sealed record Eu5Diplomacy(
    IReadOnlyList<Eu5TaggedCountry> Allies,
    IReadOnlyList<Eu5Subject> Subjects,
    Eu5TaggedCountry? Overlord,
    IReadOnlyList<Eu5TaggedCountry> Rivals,
    IReadOnlyList<Eu5Relation> Relations);

public sealed record Eu5TaggedCountry(string Tag, string Name, int CountryId);

public sealed record Eu5Subject(string Tag, string Name, int CountryId, string SubjectType);

public sealed record Eu5Relation(
    string Tag,
    string Name,
    int CountryId,
    string? Disposition,
    double Opinion);

public sealed record Eu5War(
    string Name,
    string? OriginalAttackerTag,
    IReadOnlyList<Eu5WarParticipant> Participants);

public sealed record Eu5WarParticipant(
    string Tag,
    string Name,
    int CountryId,
    string? Side,
    string? Status,
    double? Participation);

public sealed record Eu5Estate(
    string Type,
    double Satisfaction,
    double? WealthImpact,
    double? Gold,
    bool Exists);

public sealed record Eu5Market(
    int MarketId,
    int? CenterLocationId,
    double? Price,
    double? Population,
    IReadOnlyList<Eu5NamedAmount> ProducedGoods);

public sealed record Eu5CountrySummary(
    string Tag,
    string Name,
    int CountryId,
    double? Treasury,
    double? Population,
    double? ExpectedArmySize,
    double? ExpectedNavySize,
    int LocationCount,
    bool Rival,
    bool Neighbor);
