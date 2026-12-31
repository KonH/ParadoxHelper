using ParadoxHelper.Eu5.Clausewitz;

namespace ParadoxHelper.Eu5.Snapshot;

public sealed partial class Eu5SnapshotExtractor
{
    private static readonly HashSet<string> BuildingFields =
    [
        "type", "level", "employed", "location", "owner", "last_months_profit", "establishment_progress",
        "upkeep", "open", "subsidized", "employment_requirement", "employment_requirement_status", "pop"
    ];

    private static void ReadBuildings(Eu5SnapshotParse parse, State state) => parse.ReadLargeDatabaseEntries(_ =>
    {
        string? type = null;
        int? location = null, owner = null, level = null;
        double employed = 0;
        double? profit = null;
        var open = true;
        var methods = new List<Eu5ProductionMethodUse>();
        parse.ReadObject(field =>
        {
            switch (field)
            {
                case "type":
                    type = parse.ReadScalar();
                    break;
                case "level":
                    level = parse.ReadInt();
                    break;
                case "employed":
                    employed = parse.ReadDouble();
                    break;
                case "location":
                    location = parse.ReadInt();
                    break;
                case "owner":
                    owner = parse.ReadInt();
                    break;
                case "last_months_profit":
                    profit = parse.ReadDouble();
                    break;
                case "open":
                    open = parse.ReadYesNo();
                    break;
                default:
                    if (BuildingFields.Contains(field))
                    {
                        parse.Skip();
                        break;
                    }

                    var input = 1d;
                    parse.ReadObject(member =>
                    {
                        if (member == "input")
                            input = parse.ReadDouble();
                        else
                            parse.Skip();
                    });
                    methods.Add(new(state.Shared(field), input));
                    break;
            }
        });
        if (type is null || location is null || owner is null)
            return;
        state.Buildings.Add(new(location.Value, owner.Value, state.Shared(type), level ?? 1, employed, open, methods, profit));
    });

    private static void ReadPopStats(Eu5SnapshotParse parse, Dictionary<string, double> unemployed, ref double population, ref double rgo)
    {
        var people = 0d;
        var workers = 0d;
        parse.ReadObject(type =>
        {
            var idle = 0d;
            var size = 0d;
            var rgoHere = 0d;
            parse.ReadObject(field =>
            {
                switch (field)
                {
                    case "unemployed":
                        idle = parse.ReadDouble();
                        break;
                    case "population_ratio":
                        size = parse.ReadDouble();
                        break;
                    case "employed_in_rgo":
                        rgoHere = parse.ReadDouble();
                        break;
                    default:
                        parse.Skip();
                        break;
                }
            });
            unemployed[type] = idle;
            people += size;
            if (type is "laborers" or "slaves")
                workers += rgoHere;
        });
        population = people;
        rgo = workers;
    }

    private static Eu5ProductionData? BuildProduction(State state)
    {
        if (state.PlayedCountryId is not { } player)
            return null;
        var markets = state.ProductionLocations.Where(location => location.OwnerId == player).Select(location => location.MarketId).ToHashSet();
        if (markets.Count == 0)
            return new(state.Advances.GetValueOrDefault(player) ?? [], [], []);
        var locations = state.ProductionLocations.Where(location => markets.Contains(location.MarketId)).ToArray();
        var ids = locations.Select(location => location.Id).ToHashSet();
        return new(
            state.Advances.GetValueOrDefault(player) ?? [],
            locations,
            state.Buildings.Where(building => ids.Contains(building.LocationId)).ToArray());
    }
}
