using System.Globalization;
using ParadoxHelper.Eu5.Install;
using ParadoxHelper.Eu5.Runtime;
using ParadoxHelper.Eu5.Snapshot;

namespace ParadoxHelper.Eu5.Analysis;

/// <summary>Export production from goods produced in the building's own market, ranked by the monthly gain for the whole country.</summary>
public sealed record Eu5ProductionReport(
    string? NoProduction,
    IReadOnlyList<string> Warnings,
    IReadOnlyList<Eu5ProductionOption> Options,
    IReadOnlyList<Eu5ProductionOption> UnverifiedOptions,
    Eu5ProductionModel? Model);

/// <param name="Action"><c>build</c>, <c>upgrade</c> or <c>changeMethod</c>.</param>
/// <param name="Gain">Estimated monthly gain for the whole country after the export. Production efficiency modifiers are not included.</param>
/// <param name="OwnAvailable">Own-market production left after current demand and export commitments.</param>
/// <param name="PlayerShare">Share of the reconstructed local production that comes from the player's locations; omitted when it cannot be reconstructed.</param>
public sealed record Eu5ProductionOption(
    string Good,
    string Building,
    string Location,
    string Market,
    string Action,
    int Levels,
    string Method,
    IReadOnlyList<Eu5ProductionInput> Inputs,
    double Output,
    Eu5ExportQuote Export,
    double Gain,
    double ProductionProfit,
    IReadOnlyList<string> Unverified,
    IReadOnlyList<string> Risks);

public sealed record Eu5ProductionInput(string Good, double Amount, double OwnAvailable, double? PlayerShare, double Price);

public sealed record Eu5ProductionModel(IReadOnlyList<string> Limits);

/// <summary>Finds export production on own resources. Formulas and evidence: docs/eu5-save-format.md, "Export production".</summary>
public static class Eu5BestExportProduction
{
    private const int MaxOptions = 8;
    private const int MaxUnverified = 3;
    private const int SettlingMonths = 12;

    private static readonly string[] Limits =
    [
        "Gain is for the whole country. The split between treasury and estates is not predicted.",
        "Own resources are goods produced in the market where the building stands, after current demand and export commitments. Goods that reach the market only through imports do not count.",
        "The profit formula uses employment, market access, market prices and 1% production efficiency per building level. Other production-efficiency modifiers are left out, so the gain is an estimate.",
        "The player share of a shared market is reconstructed from owned locations and is an estimate.",
        "Construction gold cost and payback are not shown: the gold spent in saves is not a fixed multiple of the base price.",
        "Each option is an alternative: options that share inputs, workers or trade capacity lower each other's gain.",
        "A local sale does not qualify. The new output needs an export route under the same rules as a new trade."
    ];

    /// <exception cref="Eu5InstallException">The installed game is missing or does not match the save.</exception>
    public static Eu5ProductionReport Compute(Eu5SaveWorld loaded, Eu5GameFiles files)
    {
        if (loaded.World.Trade is not { } trade)
            return new("This save has no data on trade routes.", [], [], [], null);
        if (loaded.World.Production is not { } production)
            return new("This save has no data on buildings.", [], [], [], null);
        var install = files.Locate();
        var map = files.GetMap(install);
        map.RequireSameMap(loaded.World);
        var rules = files.GetProductionRules(install);
        var goods = files.GetTradeRules(install);
        var names = files.GetCountryNames(install);
        return new Calculation(loaded, trade, production, rules, goods, map, names, files).Report(
            loaded.World.GameCodeHash is { } hash && files.IsBuild(install, hash));
    }

    private sealed class Calculation
    {
        private readonly Eu5SaveWorld loaded;
        private readonly Eu5TradeData trade;
        private readonly Eu5ProductionData production;
        private readonly Eu5ProductionRules rules;
        private readonly Eu5TradeRules goods;
        private readonly Eu5MapCatalog map;
        private readonly IReadOnlyDictionary<string, string> names;
        private readonly Eu5GameFiles files;
        private readonly int player;
        private readonly HashSet<string> advances;
        private readonly Dictionary<int, Eu5ProductionLocation> locations;
        private readonly Dictionary<int, string> locationNames;
        private readonly ILookup<int, Eu5ProductionBuilding> buildings;
        private readonly Dictionary<int, Eu5TradeMarket> markets;
        private readonly Dictionary<(int Market, string Good), double?> shares = [];
        private Eu5BestTrades.Eu5ExportSearch? exports;

        public Calculation(Eu5SaveWorld loaded, Eu5TradeData trade, Eu5ProductionData production, Eu5ProductionRules rules, Eu5TradeRules goods, Eu5MapCatalog map, IReadOnlyDictionary<string, string> names, Eu5GameFiles files)
        {
            this.files = files;
            this.loaded = loaded;
            this.trade = trade;
            this.production = production;
            this.rules = rules;
            this.goods = goods;
            this.map = map;
            this.names = names;
            player = loaded.Save.Snapshot.Player.CountryId;
            advances = production.Advances.ToHashSet(StringComparer.Ordinal);
            locations = production.Locations.ToDictionary(location => location.Id);
            locationNames = map.LocationNames.Select((name, index) => (Id: index + 1, Name: name)).ToDictionary(pair => pair.Id, pair => pair.Name);
            buildings = production.Buildings.ToLookup(building => building.LocationId);
            markets = trade.Markets.ToDictionary(market => market.Id);
        }

        public Eu5ProductionReport Report(bool sameBuild)
        {
            var warnings = new List<string>();
            if (!sameBuild)
                warnings.Add($"The installed game is not known to be the build that wrote this save ({loaded.Save.Snapshot.Metadata.GameVersion}). The map is compatible, but the production rules come from the installed build.");
            if (MonthOf(loaded.Save.Snapshot.Metadata.Date) - MonthOf(trade.StartDate) < SettlingMonths)
                warnings.Add("The game is in its first year: building profits and prices can be far from a settled month, so these options are unreliable.");
            warnings.Add("Production efficiency modifiers of the country, location and goods are not in the save as totals, so the gain is an estimate.");

            var options = new List<Eu5ProductionOption>();
            exports = Eu5BestTrades.OpenExport(loaded, files, trade);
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
                    if (standing.Length == 0)
                        Try(options, location, building, methods, "build", 1, 0, potential, allow, cap, capUnknown);
                    foreach (var current in existing)
                    {
                        if (current.Level < cap && Same(current, methods))
                            Try(options, location, building, methods, "upgrade", current.Level + 1, current.Level, potential, allow, cap, capUnknown, current);
                        if (!Same(current, methods))
                            Try(options, location, building, methods, "changeMethod", current.Level, current.Level, true, true, cap, capUnknown, current);
                    }
                }
            }

            static bool Verified(Eu5ProductionOption option) => option.Unverified.Count == 0 && option.Export.Access == "open";
            var open = options.Where(Verified).GroupBy(option => option.Good).Select(group => group.MaxBy(option => option.Gain)!)
                .OrderByDescending(option => option.Gain).Take(MaxOptions).ToArray();
            var doubtful = options.Where(option => !Verified(option)).GroupBy(option => option.Good).Select(group => group.MaxBy(option => option.Gain)!)
                .Where(option => open.Length == 0 || option.Gain > open[0].Gain).OrderByDescending(option => option.Gain).Take(MaxUnverified).ToArray();
            var none = open.Length + doubtful.Length > 0 ? null
                : production.Locations.All(location => location.OwnerId != player) ? "The country owns no location in a market."
                : "No legal building can turn own-market resources into a good that has a profitable export route.";
            return new(none, warnings, open, doubtful, new(Limits));
        }

        private void Try(List<Eu5ProductionOption> options, Eu5ProductionLocation location, Eu5BuildingType building, Eu5ProductionMethod[] methods,
            string action, int levels, int previous, bool? potential, bool? allow, int cap, bool capUnknown, Eu5ProductionBuilding? current = null)
        {
            var unverified = new List<string>();
            if (potential is null || allow is null)
                unverified.Add("A location requirement of this building cannot be checked from the save and the map.");
            else if (potential == false || allow == false)
                return;
            if (capUnknown)
                unverified.Add("The level cap uses a rule that is only partly evaluated.");
            if (levels > cap)
                return;
            if (methods.Any(method => rules.MethodAllows(method, advances) is null))
                unverified.Add("A production method has a condition that is not evaluated.");
            if (methods.Any(method => rules.MethodAllows(method, advances) == false))
                return;

            var workers = building.Employment * (action == "changeMethod" ? 0 : 1);
            if (workers > 0 && location.Unemployed.GetValueOrDefault(building.PopType) + 1e-9 < workers)
                return;

            var produced = methods.Select(method => method.Output).Where(good => good is not null).Distinct(StringComparer.Ordinal).ToArray();
            if (produced is not [var outputGood] || outputGood is null)
                return;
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
                return;

            var inputs = methods.SelectMany(method => method.Inputs.Select(pair => (pair.Key, Amount: pair.Value * Share(method)))).GroupBy(pair => pair.Key).ToDictionary(group => group.Key, group => group.Sum(pair => pair.Amount) * throughput);
            var oldThroughput = current is null ? 0 : current.Employed / Math.Max(building.Employment, 1e-9) * access;
            var oldInputs = current is null ? new Dictionary<string, double>() : CurrentInputs(current, building, oldThroughput);
            var extra = inputs.Keys.Union(oldInputs.Keys).ToDictionary(good => good, good => inputs.GetValueOrDefault(good) - oldInputs.GetValueOrDefault(good));
            var inputRows = new List<Eu5ProductionInput>();
            foreach (var (good, amount) in extra.Where(pair => pair.Value > 1e-6))
            {
                var own = OwnAvailable(location.MarketId, good);
                if (own + 1e-9 < amount)
                    return;
                inputRows.Add(new(Name(good), Round(amount), Round(own), PlayerShare(location.MarketId, good), Round(Price(location.MarketId, good))));
            }

            exports!.ReplaceMarket(Adjust(location.MarketId, outputGood, newOutput, extra, oldGood == outputGood ? null : oldGood, oldGood == outputGood ? 0 : oldOutput));
            var export = exports.Best(location.MarketId, outputGood, newOutput);
            exports.ReplaceMarket(markets[location.MarketId]);
            if (export is null || export.Volume + 0.01 < newOutput)
                return;

            var after = AfterPrices(location.MarketId, extra, outputGood, export.BuyPriceAfter);
            var productionProfit = output * after.GetValueOrDefault(outputGood, export.BuyPriceAfter) - inputs.Sum(pair => pair.Value * after.GetValueOrDefault(pair.Key, Price(location.MarketId, pair.Key)));
            var oldProfit = current is null ? 0 : ProfitNow(location, building, current);
            var gain = productionProfit + export.Gain - oldProfit;
            if (gain <= 0)
                return;
            options.Add(new(Name(outputGood), building.Key, locationNames.GetValueOrDefault(location.Id, location.Id.ToString(CultureInfo.InvariantCulture)),
                MarketName(location.MarketId), action, levels, string.Join(", ", methods.Select(method => method.Key)), inputRows, Round(newOutput), export, Round(gain), Round(productionProfit - oldProfit),
                unverified, [.. export.Risks, .. export.Replaces is null ? [] : new[] { "The export replaces current trades of that market." }]));
        }

        private Dictionary<string, double> AfterPrices(int market, Dictionary<string, double> extra, string outputGood, double outputAfter)
        {
            var prices = extra.Where(pair => pair.Value > 1e-6).ToDictionary(pair => pair.Key, pair => PriceAfterDemand(market, pair.Key, pair.Value));
            prices[outputGood] = outputAfter;
            return prices;
        }

        private double ProfitNow(Eu5ProductionLocation location, Eu5BuildingType building, Eu5ProductionBuilding current)
        {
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

        private Eu5TradeMarket Adjust(int marketId, string output, double produced, Dictionary<string, double> extra, string? dropped, double lost)
        {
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

        private double OwnAvailable(int market, string good)
        {
            var stock = Stock(market, good);
            var produced = stock?.Supply?.GetValueOrDefault("Production") ?? 0;
            var demand = stock?.Demand?.Values.Sum() ?? 0;
            return Math.Max(0, produced - demand);
        }

        private bool Produced(int market, string good) => (Stock(market, good)?.Supply?.GetValueOrDefault("Production") ?? 0) > 0;

        private double? PlayerShare(int market, string good)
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

        private double Price(int market, string good) => Stock(market, good)?.Price ?? goods.Goods.GetValueOrDefault(good)?.BasePrice ?? 1;

        private double PriceAfterDemand(int market, string good, double demand)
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
            var impact = exports!.DemandImpact(market);
            return (stock.Demand ?? new Dictionary<string, double>()).Sum(part => part.Value * part.Key switch
            {
                "Trade" => goods.Defines.TradeDemandWeight * impact,
                "BurgherTrades" => goods.Defines.BurgherDemandWeight * impact,
                _ => 1
            });
        }

        private Eu5MarketGood? Stock(int market, string good) => trade.Markets.FirstOrDefault(item => item.Id == market)?.Goods.FirstOrDefault(item => item.Good == good);

        private string MarketName(int id)
        {
            var market = trade.Markets.First(item => item.Id == id);
            var key = map.LocationNames[market.CenterId - 1];
            return names.GetValueOrDefault(key, key);
        }

        private string Name(string good) => goods.Goods.GetValueOrDefault(good)?.Name ?? good;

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
    }

    private static int MonthOf(string date) => date.Split('.') is [var year, var month, _, ..]
        ? int.Parse(year, CultureInfo.InvariantCulture) * 12 + int.Parse(month, CultureInfo.InvariantCulture)
        : throw new InvalidDataException($"Expected a date, got '{date}'.");

    private static double Round(double value) => Math.Round(value, 2) + 0d;
}
