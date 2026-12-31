namespace ParadoxHelper.Eu5.Snapshot;

/// <summary>Locations, buildings and advances that production advice needs. Rules come from the installed game.</summary>
public sealed record Eu5ProductionData(
    IReadOnlyList<string> Advances,
    IReadOnlyList<Eu5ProductionLocation> Locations,
    IReadOnlyList<Eu5ProductionBuilding> Buildings);

/// <param name="Population">Sum of pop <c>population_ratio</c>, the scale used by building caps.</param>
/// <param name="Unemployed">Unemployed pops by type, in the same units as <c>employment_size</c>.</param>
/// <param name="RgoWorkers">Laborers and slaves employed in the raw-material gathering.</param>
public sealed record Eu5ProductionLocation(
    int Id,
    int MarketId,
    string Rank,
    double Development,
    double Population,
    double MarketAccess,
    double MaxRawMaterialWorkers,
    IReadOnlyDictionary<string, double> Unemployed,
    double RgoWorkers,
    int? OwnerId = null,
    string? RawMaterial = null,
    int? Province = null);

/// <param name="Methods">Active production methods and the share of their inputs the building received.</param>
/// <param name="Open">False when the save marks the building closed.</param>
public sealed record Eu5ProductionBuilding(
    int LocationId,
    int OwnerId,
    string Type,
    int Level,
    double Employed,
    bool Open,
    IReadOnlyList<Eu5ProductionMethodUse> Methods,
    double? LastMonthProfit = null);

public sealed record Eu5ProductionMethodUse(string Method, double Input);
