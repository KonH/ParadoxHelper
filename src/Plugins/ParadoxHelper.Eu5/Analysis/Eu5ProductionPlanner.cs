using System.Globalization;
using ParadoxHelper.Eu5.Install;
using ParadoxHelper.Eu5.Runtime;
using ParadoxHelper.Eu5.Snapshot;

namespace ParadoxHelper.Eu5.Analysis;

/// <summary>A legal build, upgrade or method change that adds output, before its inputs and export are checked.</summary>
/// <param name="TotalOutput">Output of the building after the change.</param>
/// <param name="NewOutput">Goods per month that need an export route.</param>
/// <param name="Extra">Input demand after the change minus the current one.</param>
internal sealed record Eu5ProductionCandidate(
    Eu5ProductionLocation Location,
    string Site,
    Eu5BuildingType Building,
    string Action,
    int Levels,
    string Method,
    Eu5ProductionBuilding? Current,
    string Output,
    double TotalOutput,
    double NewOutput,
    IReadOnlyDictionary<string, double> Inputs,
    IReadOnlyDictionary<string, double> Extra,
    string? DroppedGood,
    double DroppedOutput,
    IReadOnlyList<string> Unverified);

/// <summary>Buildings, recipes, prices and building profit that the production scenarios share.</summary>
internal sealed class Eu5ProductionPlanner
{
    private const int MaxOptions = 8;
    private const int MaxUnverified = 3;
    private const int SettlingMonths = 12;

    private readonly Eu5SaveWorld loaded;
    private readonly Eu5TradeData trade;
    private readonly Eu5ProductionData production;
    private readonly Eu5ProductionRules rules;
    private readonly Eu5TradeRules goods;
    private readonly Eu5MapCatalog map;
    private readonly IReadOnlyDictionary<string, string> names;
    private readonly bool sameBuild;
    private readonly int player;
    private readonly HashSet<string> advances;
    private readonly Dictionary<int, Eu5ProductionLocation> locations;
    private readonly Dictionary<int, string> locationNames;
    private readonly ILookup<int, Eu5ProductionBuilding> buildings;
    private readonly Dictionary<int, Eu5TradeMarket> markets;
    private readonly Dictionary<(int Market, string Good), double?> shares = [];

    private Eu5ProductionPlanner(Eu5SaveWorld loaded, Eu5TradeData trade, Eu5ProductionData production, Eu5GameFiles files)
    {
        var install = files.Locate();
        map = files.GetMap(install);
        map.RequireSameMap(loaded.World);
        rules = files.GetProductionRules(install);
        goods = files.GetTradeRules(install);
        names = files.GetCountryNames(install);
        sameBuild = loaded.World.GameCodeHash is { } hash && files.IsBuild(install, hash);
        Routes = Eu5BestTrades.OpenRoutes(loaded, files, trade);
        (this.loaded, this.trade, this.production) = (loaded, trade, production);
        player = loaded.Save.Snapshot.Player.CountryId;
        advances = production.Advances.ToHashSet(StringComparer.Ordinal);
        locations = production.Locations.ToDictionary(location => location.Id);
        locationNames = map.LocationNames.Select((name, index) => (Id: index + 1, Name: name)).ToDictionary(pair => pair.Id, pair => pair.Name);
        buildings = production.Buildings.ToLookup(building => building.LocationId);
        markets = trade.Markets.ToDictionary(market => market.Id);
    }

    /// <exception cref="Eu5InstallException">The installed game is missing or does not match the save.</exception>
    public static Eu5ProductionPlanner? Open(Eu5SaveWorld loaded, Eu5GameFiles files, out string? missing)
    {
        missing = loaded.World.Trade is null ? "This save has no data on trade routes."
            : loaded.World.Production is null ? "This save has no data on buildings."
            : null;
        return missing is null ? new(loaded, loaded.World.Trade!, loaded.World.Production!, files) : null;
    }

    public Eu5BestTrades.Eu5RouteSearch Routes { get; }

    public Eu5TradeMarket Market(int id) => markets[id];

    public bool OwnsLocations => production.Locations.Any(location => location.OwnerId == player);

    public List<string> Warnings()
    {
        var warnings = new List<string>();
        if (!sameBuild)
            warnings.Add($"The installed game is not known to be the build that wrote this save ({loaded.Save.Snapshot.Metadata.GameVersion}). The map is compatible, but the production rules come from the installed build.");
        if (MonthOf(loaded.Save.Snapshot.Metadata.Date) - MonthOf(trade.StartDate) < SettlingMonths)
            warnings.Add("The game is in its first year: building profits and prices can be far from a settled month, so these options are unreliable.");
        warnings.Add("Production efficiency modifiers of the country, location and goods are not in the save as totals, so the gain is an estimate.");
        return warnings;
    }

    /// <summary>The best verified option of each good, and better unverified ones.</summary>
    public static (T[] Open, T[] Unverified) Rank<T>(IReadOnlyCollection<T> options, Func<T, string> good, Func<T, double> gain, Func<T, bool> verified)
    {
        var open = options.Where(verified).GroupBy(good).Select(group => group.MaxBy(gain)!)
            .OrderByDescending(gain).Take(MaxOptions).ToArray();
        var doubtful = options.Where(option => !verified(option)).GroupBy(good).Select(group => group.MaxBy(gain)!)
            .Where(option => open.Length == 0 || gain(option) > gain(open[0])).OrderByDescending(gain).Take(MaxUnverified).ToArray();
        return (open, doubtful);
    }

    public IEnumerable<Eu5ProductionCandidate> Candidates()
    {
        foreach (var location in production.Locations.Where(location => location.OwnerId == player))
            foreach (var building in rules.Buildings.Values.Where(building => Producing(building) && !building.Foreign))
            {
                if (!building.Ranks.Contains(location.Rank) || !rules.Unlocked(building.Unlocks, advances))
                    continue;
                if (building.ObsoleteBy is { } newer && rules.Unlocked(rules.Buildings.GetValueOrDefault(newer)?.Unlocks ?? [], advances))
                    continue;
                var standing = buildings[location.Id].Where(item => item.OwnerId == player && item.Type == building.Key).ToArray();
                var existing = standing.Where(item => item.Open).ToArray();
                var (cap, capUnknown) = rules.Cap(building, location);
                var site = locationNames.GetValueOrDefault(location.Id, location.Id.ToString(CultureInfo.InvariantCulture));
                var potential = rules.LocationAllows(building.Potential, location, site, good => Produced(location.MarketId, good));
                var allow = building.Allow is null ? true : rules.LocationAllows(building.Allow, location, site, good => Produced(location.MarketId, good));
                foreach (var methods in Combos(building))
                {
                    if (standing.Length == 0 && Try(location, site, building, methods, "build", 1, 0, potential, allow, cap, capUnknown) is { } built)
                        yield return built;
                    foreach (var current in existing)
                    {
                        if (current.Level < cap && Same(current, methods)
                            && Try(location, site, building, methods, "upgrade", current.Level + 1, current.Level, potential, allow, cap, capUnknown, current) is { } upgraded)
                            yield return upgraded;
                        if (!Same(current, methods)
                            && Try(location, site, building, methods, "changeMethod", current.Level, current.Level, true, true, cap, capUnknown, current) is { } changed)
                            yield return changed;
                    }
                }
            }
    }

    private Eu5ProductionCandidate? Try(Eu5ProductionLocation location, string site, Eu5BuildingType building, Eu5ProductionMethod[] methods,
        string action, int levels, int previous, bool? potential, bool? allow, int cap, bool capUnknown, Eu5ProductionBuilding? current = null)
    {
        var unverified = new List<string>();
        if (potential is null || allow is null)
            unverified.Add("A location requirement of this building cannot be checked from the save and the map.");
        else if (potential == false || allow == false)
            return null;
        if (capUnknown)
            unverified.Add("The level cap uses a rule that is only partly evaluated.");
        if (levels > cap)
            return null;
        if (methods.Any(method => rules.MethodAllows(method, advances) is null))
            unverified.Add("A production method has a condition that is not evaluated.");
        if (methods.Any(method => rules.MethodAllows(method, advances) == false))
            return null;

        var workers = building.Employment * (action == "changeMethod" ? 0 : 1);
        if (workers > 0 && location.Unemployed.GetValueOrDefault(building.PopType) + 1e-9 < workers)
            return null;

        var produced = methods.Select(method => method.Output).Where(good => good is not null).Distinct(StringComparer.Ordinal).ToArray();
        if (produced is not [var outputGood] || outputGood is null)
            return null;
        var access = location.MarketAccess;
        // New levels are assumed fully staffed: the installed build opens buildings at full throughput.
        var throughput = current is null ? access * levels
            : action == "upgrade" ? current.Employed / Math.Max(building.Employment, 1e-9) * access + access
            : current.Employed / Math.Max(building.Employment, 1e-9) * access;
        double Share(Eu5ProductionMethod method) => action == "upgrade" && current is not null
            ? current.Methods.FirstOrDefault(use => use.Method == method.Key)?.Input ?? 1
            : 1;
        var output = methods.Sum(method => method.Quantity * Share(method)) * throughput * (1 + rules.LevelBonus * levels);
        var oldGood = current is null ? null : CurrentGood(current);
        var oldOutput = current is null ? 0 : CurrentOutput(current, building) * (1 + rules.LevelBonus * previous);
        var newOutput = oldGood == outputGood ? output - oldOutput : output;
        if (newOutput <= 1e-6)
            return null;

        var inputs = methods.SelectMany(method => method.Inputs.Select(pair => (pair.Key, Amount: pair.Value * Share(method)))).GroupBy(pair => pair.Key).ToDictionary(group => group.Key, group => group.Sum(pair => pair.Amount) * throughput);
        var oldThroughput = current is null ? 0 : current.Employed / Math.Max(building.Employment, 1e-9) * access;
        var oldInputs = current is null ? new Dictionary<string, double>() : CurrentInputs(current, building, oldThroughput);
        var extra = inputs.Keys.Union(oldInputs.Keys).ToDictionary(good => good, good => inputs.GetValueOrDefault(good) - oldInputs.GetValueOrDefault(good));
        return new(location, site, building, action, levels, string.Join(", ", methods.Select(method => method.Key)), current, outputGood, output, newOutput,
            inputs, extra, oldGood == outputGood ? null : oldGood, oldGood == outputGood ? 0 : oldOutput, unverified);
    }

    public double ProfitNow(Eu5ProductionCandidate candidate)
    {
        if (candidate.Current is not { } current)
            return 0;
        var (location, building) = (candidate.Location, candidate.Building);
        var throughput = current.Employed / Math.Max(building.Employment, 1e-9) * location.MarketAccess;
        var revenue = 0d;
        var cost = 0d;
        foreach (var use in current.Methods)
        {
            if (!rules.Methods.TryGetValue(use.Method, out var method))
                continue;
            if (method.Output is { } good)
                revenue += method.Quantity * use.Input * throughput * (1 + rules.LevelBonus * current.Level) * Price(location.MarketId, good);
            cost += method.Inputs.Sum(pair => pair.Value * use.Input * throughput * Price(location.MarketId, pair.Key));
        }

        return revenue - cost;
    }

    private string? CurrentGood(Eu5ProductionBuilding current) =>
        current.Methods.Select(use => rules.Methods.GetValueOrDefault(use.Method)?.Output).FirstOrDefault(good => good is not null);

    private double CurrentOutput(Eu5ProductionBuilding current, Eu5BuildingType building)
    {
        var throughput = current.Employed / Math.Max(building.Employment, 1e-9) * locations[current.LocationId].MarketAccess;
        return current.Methods.Sum(use => rules.Methods.TryGetValue(use.Method, out var method) && method.Output is not null ? method.Quantity * use.Input * throughput : 0);
    }

    private Dictionary<string, double> CurrentInputs(Eu5ProductionBuilding current, Eu5BuildingType building, double throughput) =>
        current.Methods.SelectMany(use => rules.Methods.TryGetValue(use.Method, out var method) ? method.Inputs.Select(pair => (pair.Key, pair.Value * use.Input * throughput)) : [])
            .GroupBy(pair => pair.Key).ToDictionary(group => group.Key, group => group.Sum(pair => pair.Item2));

    public Eu5TradeMarket Adjust(Eu5ProductionCandidate candidate)
    {
        var (marketId, output, produced, extra) = (candidate.Location.MarketId, candidate.Output, candidate.NewOutput, candidate.Extra);
        var (dropped, lost) = (candidate.DroppedGood, candidate.DroppedOutput);
        var market = markets[marketId];
        var list = market.Goods.ToList();
        void Touch(string good, double supply, double demand)
        {
            var index = list.FindIndex(item => item.Good == good);
            var current = index >= 0 ? list[index] : new Eu5MarketGood(good);
            var supplied = new Dictionary<string, double>(current.Supply ?? new Dictionary<string, double>()) { ["Production"] = (current.Supply?.GetValueOrDefault("Production") ?? 0) + supply };
            var demanded = new Dictionary<string, double>(current.Demand ?? new Dictionary<string, double>()) { ["Building"] = (current.Demand?.GetValueOrDefault("Building") ?? 0) + demand };
            var next = current with { Supply = supplied, Demand = demanded, Possible = Math.Max(0, current.Possible + supply - demand), AllowedExport = current.AllowedExport + Math.Max(0, supply) };
            var price = current.Price ?? goods.Goods.GetValueOrDefault(good)?.BasePrice ?? 1;
            next = next with { Price = ShiftPrice(good, price, WeightedSupply(current), WeightedDemand(marketId, current), WeightedSupply(next), WeightedDemand(marketId, next)) };
            if (index >= 0) list[index] = next; else list.Add(next);
        }

        Touch(output, produced, 0);
        if (dropped is not null && lost > 0)
            Touch(dropped, -lost, 0);
        foreach (var (good, amount) in extra.Where(pair => Math.Abs(pair.Value) > 1e-6))
            Touch(good, 0, amount);
        return market with { Goods = list };
    }

    public double OwnAvailable(int market, string good)
    {
        var stock = Stock(market, good);
        var produced = stock?.Supply?.GetValueOrDefault("Production") ?? 0;
        var demand = stock?.Demand?.Values.Sum() ?? 0;
        return Math.Max(0, produced - demand);
    }

    private bool Produced(int market, string good) => (Stock(market, good)?.Supply?.GetValueOrDefault("Production") ?? 0) > 0;

    public double? PlayerShare(int market, string good)
    {
        if (shares.TryGetValue((market, good), out var cached))
            return cached;
        double own = 0, all = 0;
        foreach (var location in production.Locations.Where(location => location.MarketId == market))
        {
            var amount = location.RawMaterial == good ? location.RgoWorkers : 0;
            foreach (var building in buildings[location.Id].Where(building => building.Open))
            {
                if (!rules.Buildings.TryGetValue(building.Type, out var type) || type.Employment <= 0)
                    continue;
                var throughput = building.Employed / type.Employment * location.MarketAccess;
                amount += building.Methods.Sum(use => rules.Methods.TryGetValue(use.Method, out var method) && method.Output == good ? method.Quantity * use.Input * throughput * (1 + rules.LevelBonus * building.Level) : 0);
            }

            all += amount;
            if (location.OwnerId == player)
                own += amount;
        }

        return shares[(market, good)] = all > 0 ? Math.Round(own / all, 2) : null;
    }

    public double Price(int market, string good) => Stock(market, good)?.Price ?? goods.Goods.GetValueOrDefault(good)?.BasePrice ?? 1;

    public double PriceAfterDemand(int market, string good, double demand)
    {
        var stock = Stock(market, good);
        var price = Price(market, good);
        if (stock is null)
            return price;
        var supply = WeightedSupply(stock);
        var used = WeightedDemand(market, stock);
        return ShiftPrice(good, price, supply, used, supply, used + demand);
    }

    private double ShiftPrice(string good, double price, double oldSupply, double oldDemand, double newSupply, double newDemand)
    {
        var previous = PriceTarget(good, oldSupply, oldDemand);
        return previous == 0 ? price : price * PriceTarget(good, newSupply, newDemand) / previous;
    }

    private double PriceTarget(string good, double supply, double demand)
    {
        var age = goods.Ages[trade.Age];
        var offset = goods.Defines.PriceOffset;
        (supply, demand) = (supply + offset, Math.Max(0, demand) + offset);
        return goods.Goods[good].BasePrice * Math.Clamp((demand + age.Stability * supply) / (supply + age.Stability * demand), age.Stability, age.Maximum);
    }

    private double WeightedSupply(Eu5MarketGood stock) => (stock.Supply ?? new Dictionary<string, double>()).Sum(part => part.Value * part.Key switch
    {
        "Trade" => goods.Defines.TradeSupplyWeight,
        "BurgherTrades" => goods.Defines.BurgherSupplyWeight,
        _ => 1
    });

    private double WeightedDemand(int market, Eu5MarketGood stock)
    {
        var impact = Routes.DemandImpact(market);
        return (stock.Demand ?? new Dictionary<string, double>()).Sum(part => part.Value * part.Key switch
        {
            "Trade" => goods.Defines.TradeDemandWeight * impact,
            "BurgherTrades" => goods.Defines.BurgherDemandWeight * impact,
            _ => 1
        });
    }

    private Eu5MarketGood? Stock(int market, string good) => trade.Markets.FirstOrDefault(item => item.Id == market)?.Goods.FirstOrDefault(item => item.Good == good);

    public string MarketName(int id)
    {
        var market = trade.Markets.First(item => item.Id == id);
        var key = map.LocationNames[market.CenterId - 1];
        return names.GetValueOrDefault(key, key);
    }

    public string Name(string good) => goods.Goods.GetValueOrDefault(good)?.Name ?? good;

    private bool Producing(Eu5BuildingType building) => building.Slots.SelectMany(slot => slot).Any(method => rules.Methods.GetValueOrDefault(method)?.Output is not null);

    private IEnumerable<Eu5ProductionMethod[]> Combos(Eu5BuildingType building)
    {
        var slots = building.Slots.Select(slot => slot.Where(method => rules.Methods.ContainsKey(method)).ToArray()).Where(slot => slot.Length > 0).ToArray();
        if (slots.Length == 0)
            yield break;
        IEnumerable<Eu5ProductionMethod[]> Walk(int index, List<Eu5ProductionMethod> chosen)
        {
            if (index == slots.Length)
            {
                yield return chosen.ToArray();
                yield break;
            }

            foreach (var name in slots[index])
            {
                chosen.Add(rules.Methods[name]);
                foreach (var combo in Walk(index + 1, chosen))
                    yield return combo;
                chosen.RemoveAt(chosen.Count - 1);
            }
        }

        foreach (var combo in Walk(0, []))
            if (combo.Any(method => method.Output is not null))
                yield return combo;
    }

    private static bool Same(Eu5ProductionBuilding current, Eu5ProductionMethod[] methods) =>
        current.Methods.Select(method => method.Method).Order(StringComparer.Ordinal).SequenceEqual(methods.Select(method => method.Key).Order(StringComparer.Ordinal));

    private static int MonthOf(string date) => date.Split('.') is [var year, var month, _, ..]
        ? int.Parse(year, CultureInfo.InvariantCulture) * 12 + int.Parse(month, CultureInfo.InvariantCulture)
        : throw new InvalidDataException($"Expected a date, got '{date}'.");

    public static double Round(double value) => Math.Round(value, 2) + 0d;
}
