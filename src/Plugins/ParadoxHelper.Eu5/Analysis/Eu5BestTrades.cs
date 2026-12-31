using System.Globalization;
using ParadoxHelper.Eu5.Install;
using ParadoxHelper.Eu5.Runtime;
using ParadoxHelper.Eu5.Snapshot;

namespace ParadoxHelper.Eu5.Analysis;

/// <summary>New trades between markets, ranked by the monthly profit they add for the whole country.</summary>
/// <param name="NoTrade">Why there is no route to suggest; null when there are routes.</param>
/// <param name="Routes">Alternatives, the largest <see cref="Eu5TradeOption.Gain"/> first, one per good. Each assumes that it is the only new trade.</param>
/// <param name="UnverifiedRoutes">Routes that may be closed to the player or cost an unknown tariff, and would gain more than the best of <paramref name="Routes"/>, or the best ones when it is empty.</param>
/// <param name="Excluded">Count of otherwise profitable routes that the player cannot use, by reason.</param>
public sealed record Eu5TradeReport(
    string? NoTrade,
    Eu5CurrentTrade? Current,
    IReadOnlyList<Eu5TradeCapacity> Markets,
    IReadOnlyList<string> Warnings,
    IReadOnlyList<Eu5TradeOption> Routes,
    IReadOnlyList<Eu5TradeOption> UnverifiedRoutes,
    IReadOnlyDictionary<string, int> Excluded,
    Eu5TradeModel? Model);

/// <param name="EstimatedProfit">Monthly profit of all current trades at current prices.</param>
/// <param name="CrownIncome">What the treasury received from trade last month, as recorded by the game; null when it recorded nothing.</param>
/// <param name="CapacityCheck">Share of current trades whose capacity use the model reproduces within 1%; null without trades.</param>
/// <param name="Losing">The current trades that lose the most at current prices.</param>
public sealed record Eu5CurrentTrade(int Trades, double EstimatedProfit, double? CrownIncome, double? CapacityCheck, IReadOnlyList<Eu5ExistingTrade> Losing);

/// <summary>A market where the player has trade capacity.</summary>
/// <param name="Idle">Capacity of trades that moved nothing. It is neither free nor taken for new trades.</param>
public sealed record Eu5TradeCapacity(string Market, double Capacity, double Free, double Idle, int Trades, double EstimatedProfit);

/// <param name="Capacity">Capacity taken from the trade, or assigned to it in <see cref="Eu5CurrentTrade.Losing"/>.</param>
/// <param name="Profit">Monthly profit of that capacity at current prices.</param>
public sealed record Eu5ExistingTrade(string Good, string From, string To, double Capacity, double Profit);

/// <summary>Current trades of one market that give up capacity, the least profitable first.</summary>
/// <param name="ProfitGivenUp">Monthly profit of that capacity. Losing trades count as 0: cancelling them needs no new trade.</param>
public sealed record Eu5ReplacedTrades(double Capacity, double ProfitGivenUp, IReadOnlyList<Eu5ExistingTrade> Trades);

/// <param name="Access"><c>open</c>, or <c>unverified</c> when <paramref name="Unverified"/> names what may close the route or a tariff of unknown cost.</param>
/// <param name="Direction"><c>export</c> when the capacity comes from <paramref name="From"/>, <c>import</c> when from <paramref name="To"/>.</param>
/// <param name="Volume">Goods per month that give the largest gain.</param>
/// <param name="Available">Goods per month that <paramref name="From"/> can still export.</param>
/// <param name="LimitedBy"><c>supply</c>, <c>capacity</c>, <c>tradeSize</c> at the largest size that the model considers, or <c>diminishingReturns</c> when a larger volume gains less because prices move or replaced trades earn more.</param>
/// <param name="CapacityPerUnit">Capacity that one unit needs; above the transport cost of the good beyond the trade range.</param>
/// <param name="Gain"><paramref name="Profit"/> minus the profit given up in <paramref name="Replaces"/>, plus <paramref name="EffectOnOwnTrades"/>.</param>
/// <param name="Profit">Monthly profit at the <see cref="Eu5TradePrice.After"/> prices: the worst case of the price effect when nothing else changes.</param>
/// <param name="ProfitAtCurrentPrices">Monthly profit of the same volume when prices do not move.</param>
/// <param name="EffectOnOwnTrades">Profit that current trades of this good in the same two markets lose through the price effect; 0 or negative.</param>
/// <param name="Replaces">Null when free capacity is enough.</param>
/// <param name="Volumes">The same route at other volumes.</param>
/// <param name="Risks">What can lower the profit.</param>
public sealed record Eu5TradeOption(
    string Good,
    string From,
    string To,
    string Access,
    IReadOnlyList<string> Unverified,
    string Direction,
    double Volume,
    double Available,
    string LimitedBy,
    double Capacity,
    double CapacityPerUnit,
    double Gain,
    double Profit,
    double ProfitAtCurrentPrices,
    double EffectOnOwnTrades,
    Eu5TradeBreakdown Breakdown,
    Eu5TradePrice BuyPrice,
    Eu5TradePrice SellPrice,
    Eu5ReplacedTrades? Replaces,
    IReadOnlyList<Eu5TradeVolume> Volumes,
    IReadOnlyList<string> Risks);

/// <summary>Parts of <see cref="Eu5TradeOption.Profit"/>. Costs are positive numbers.</summary>
public sealed record Eu5TradeBreakdown(double Buy, double Sell, double Maintenance, double Toll, double Tariff);

/// <param name="After">Price with the full effect of this trade when nothing else changes: a worst case, not a forecast.</param>
public sealed record Eu5TradePrice(double Now, double After);

public sealed record Eu5TradeVolume(double Volume, double Capacity, double Profit, double Gain);

/// <param name="TradeRange">Distance without extra capacity cost.</param>
/// <param name="NotModeled">Modifiers of the player that depend on conditions the model does not evaluate.</param>
public sealed record Eu5TradeModel(double TradeRange, IReadOnlyList<string> NotModeled, IReadOnlyList<string> Limits);

/// <summary>A new trade that brings an input to a market or exports produced goods, priced with the trade model.</summary>
/// <param name="BuyPriceNow">Price at <paramref name="From"/>, including any new production there.</param>
/// <param name="SellPriceNow">Price at <paramref name="To"/>, including any new demand there.</param>
public sealed record Eu5RouteQuote(
    string Good,
    string From,
    string To,
    string Access,
    IReadOnlyList<string> Unverified,
    string Direction,
    double Volume,
    double Capacity,
    double Gain,
    double Profit,
    double BuyPriceNow,
    double BuyPriceAfter,
    double SellPriceNow,
    double SellPriceAfter,
    Eu5ReplacedTrades? Replaces,
    string CapacityMarket,
    IReadOnlyList<string> Risks);

/// <summary>The route of a quote and what it does to the capacity and to current trades, unrounded.</summary>
/// <param name="Taken">Capacity that current trades give up, by trade.</param>
/// <param name="PriceEffects">Change in profit of the current trades that keep <c>Left</c> capacity next to this quote.</param>
internal sealed record Eu5CapacityUse(
    int MarketId,
    (int FromId, int ToId, string Good) Route,
    double Volume,
    double Capacity,
    IReadOnlyList<(int Trade, double Capacity)> Taken,
    IReadOnlyList<(int Trade, double Change, double Left)> PriceEffects);

/// <summary>Finds the best new trades. Formulas, evidence and accuracy: docs/eu5-save-format.md, "Trade".</summary>
public static class Eu5BestTrades
{
    private const int MaxRoutes = 8;
    private const int MaxUnverified = 3;
    private const int MaxLosing = 5;
    private const int Steps = 40;
    // About the largest single trade seen in real saves.
    private const int MaxCapacity = 50;
    // Capacity below this rounds to 0 in the output.
    private const double Negligible = 0.005;
    private const int SettlingMonths = 12;

    private static readonly string[] Limits =
    [
        "Profit is for the whole country. The split between treasury and estates is not predicted.",
        "The 'after' prices and the profit computed from them are a worst case of the price effect: the full effect of this trade when nothing else in the markets changes. In real saves prices moved far less, even after two years, so this effect alone is likely to cost less than shown.",
        "A backtest in one late Novgorod campaign valued the 8 best routes at the prices 11 to 23 months later, with the same volume and the same assumed price effect. 23 of 24 still gained, and their summed gain was 4-22% lower, or 21-61% lower without the single dominant route. The order among those 8 held only in part. The backtest cannot show how other countries react to the new trade.",
        "No trade larger than 50 capacity is considered, about the largest seen in saves.",
        "Modifiers from buildings, bureaucracies, parliament, town rights, ruler traits and gods are left out.",
        "Each route is an alternative: routes that share capacity, a good or a market lower each other's profit.",
        "Other countries may take the same goods first, especially where they have more merchant power.",
        "Routes the player already trades and the slave trade are not considered."
    ];

    /// <summary>Reusable route search. Replace a market after production changes its supply and demand.</summary>
    internal static Eu5RouteSearch OpenRoutes(Eu5SaveWorld loaded, Eu5GameFiles files, Eu5TradeData data)
    {
        var install = files.Locate();
        files.GetMap(install).RequireSameMap(loaded.World);
        return new(new Calculation(loaded.Save.Snapshot, loaded.World, data, files.GetTradeRules(install), files.GetCountryNames(install)));
    }

    /// <exception cref="Eu5InstallException">The installed game is missing or does not match the save.</exception>
    public static Eu5TradeReport Compute(Eu5SaveWorld loaded, Eu5GameFiles files)
    {
        if (loaded.World.Trade is not { } data)
            return new("This save has no data on trade routes.", null, [], [], [], [], new Dictionary<string, int>(), null);
        var install = files.Locate();
        files.GetMap(install).RequireSameMap(loaded.World);
        var sameBuild = loaded.World.GameCodeHash is { } hash && files.IsBuild(install, hash);
        return new Calculation(loaded.Save.Snapshot, loaded.World, data, files.GetTradeRules(install), files.GetCountryNames(install)).Report(sameBuild);
    }

    private sealed class Country(int id, Eu5TradeCountry data, Dictionary<string, double> modifiers, List<string> unknown)
    {
        public int Id => id;
        public Eu5TradeCountry Data => data;
        public List<string> Unknown => unknown;
        public double this[string key] => modifiers.GetValueOrDefault(key);
        public double Range => this["trade_range"] * (1 + this["trade_range_modifier"]);
        public bool Isolated => this["trade_isolation"] > 0;
    }

    /// <summary>Supply and demand weighted as in the price formula.</summary>
    private sealed record Stock(Eu5Good Good, double Price, double Supply, double Demand, double ExportWeight, double Target, double Available, double TemporaryShare = 0, string? TemporaryCause = null, double EventSupplyShare = 0, string? EventCause = null);

    private sealed record Market(Eu5TradeMarket Data, string Name, Country Owner, Dictionary<string, Stock> Goods);

    private sealed record Terms(Market From, Market To, Stock Source, Stock Target, bool Export, double CapacityPerUnit, double Discount, double Tariff, double ImportTariff, bool Toll)
    {
        public Existing[] Affected { get; init; } = [];
    }

    private readonly record struct Money(double Buy, double Sell, double Maintenance, double Toll, double Tariff)
    {
        public double Profit => Sell - Buy - Maintenance - Toll - Tariff;
    }

    private sealed record Existing(Eu5Trade Trade, Terms Terms, double Profit)
    {
        public int Id { get; init; }
        public double PerCapacity => Profit / Trade.Assigned;
        public double GivenUp => Math.Max(0, PerCapacity);
    }

    /// <summary>Capacity of one market: free first, then taken from the least profitable trades.</summary>
    private sealed class Budget(Market market, double capacity, double free, Existing[] trades, Existing[] replaceable)
    {
        public Market Market => market;
        public double Capacity => capacity;
        public double Free => free;
        public Existing[] Trades => trades;
        public double Total { get; } = free + replaceable.Sum(trade => trade.Trade.Assigned);
        public double Idle { get; } = trades.Where(trade => trade.Trade.Moved <= 0).Sum(trade => trade.Trade.Assigned);

        public double Cost(double needed)
        {
            var rest = needed - free;
            var cost = 0d;
            foreach (var trade in replaceable)
            {
                if (rest < Negligible)
                    break;
                var taken = Math.Min(rest, trade.Trade.Assigned);
                cost += taken * trade.GivenUp;
                rest -= taken;
            }

            return cost;
        }

        public IEnumerable<(Existing Trade, double Taken)> Taken(double needed)
        {
            var rest = needed - free;
            foreach (var trade in replaceable)
            {
                if (rest < Negligible)
                    yield break;
                var taken = Math.Min(rest, trade.Trade.Assigned);
                yield return (trade, taken);
                rest -= taken;
            }
        }
    }

    private sealed record Candidate(Budget Budget, Terms Terms, double Volume, string LimitedBy, double Maximum, double Gain, List<string> Unverified, List<string> Risks);

    /// <summary>Route quotes that reuse the trade model of one save. Holds let several quotes share the trade capacity.</summary>
    internal sealed class Eu5RouteSearch
    {
        private readonly Calculation calculation;

        internal Eu5RouteSearch(Calculation calculation)
        {
            this.calculation = calculation;
            // Current trades are valued at the saved prices, so before any market is replaced.
            calculation.IndexRoutes();
        }

        public void ReplaceMarket(Eu5TradeMarket market) => calculation.ReplaceMarket(market);

        /// <summary>Best export of exactly this volume.</summary>
        public Eu5RouteQuote? Export(int fromMarketId, string good, double volume, out Eu5CapacityUse? use) => calculation.BestExport(fromMarketId, good, volume, out use);

        /// <summary>Best import of this volume, or of the smallest trade when that is larger.</summary>
        public Eu5RouteQuote? Import(int toMarketId, string good, double volume, out Eu5CapacityUse? use) => calculation.BestImport(toMarketId, good, volume, out use);

        public void Hold(Eu5CapacityUse use) => calculation.Hold(use);

        /// <summary>
        /// The gains of quotes held in this order. A quote charges the price effect on current trades that a later quote may take;
        /// that part is already paid as the profit given up.
        /// </summary>
        public static IReadOnlyList<Eu5RouteQuote> Settle(IReadOnlyList<(Eu5RouteQuote Quote, Eu5CapacityUse Use)> held) =>
            held.Select((item, index) =>
            {
                var later = held.Skip(index + 1).SelectMany(other => other.Use.Taken).ToLookup(taken => taken.Trade, taken => taken.Capacity);
                var charged = Math.Min(0, item.Use.PriceEffects.Sum(effect => effect.Change));
                var due = Math.Min(0, item.Use.PriceEffects.Sum(effect => effect.Change * Math.Max(0, 1 - later[effect.Trade].Sum() / effect.Left)));
                return due == charged ? item.Quote : item.Quote with { Gain = Math.Round(item.Quote.Gain - charged + due, 2) + 0d };
            }).ToArray();

        /// <summary>The same route, volume and capacity market again, with the current markets and holds; null when it no longer fits.</summary>
        public Eu5RouteQuote? Repeat(Eu5CapacityUse route, out Eu5CapacityUse? use) => calculation.Repeat(route, out use);

        /// <summary>Releases all holds. Trades that bring <paramref name="inputs"/> to <paramref name="marketId"/> stay: replacing them would not add supply.</summary>
        public void Reset(int marketId = -1, IReadOnlyCollection<string>? inputs = null) => calculation.Reset(marketId, inputs);

        public double DemandImpact(int marketId) => calculation.DemandImpact(marketId);

        public bool HasCapacity => calculation.HasCapacity();
    }

    internal sealed class Calculation
    {
        private readonly Eu5Snapshot snapshot;
        private readonly Eu5World world;
        private readonly Eu5TradeData data;
        private readonly Eu5TradeRules rules;
        private readonly Eu5TradeDefines defines;
        private readonly Eu5AgePrices age;
        private readonly IReadOnlyDictionary<string, string> names;
        private readonly Dictionary<int, Eu5WorldCountry> worldCountries;
        private readonly Dictionary<int, Eu5TradeCountry> tradeCountries;
        private readonly Dictionary<int, Country> countries = [];
        private readonly Dictionary<int, Market> markets;
        private readonly Dictionary<int, Eu5Dependency> overlords;
        private readonly ILookup<int, Eu5WorldOrganization> memberships;
        private readonly Dictionary<int, IReadOnlyList<string>> variables;
        private readonly HashSet<(string Flag, int Giver)> granted = [];
        private readonly HashSet<int> enemies = [];
        private ILookup<int, Eu5TradeRoute> routesFrom = null!;
        private ILookup<int, Eu5TradeRoute> routesTo = null!;
        private Existing[] existingTrades = null!;
        private HashSet<(int FromId, int ToId, string Good)> traded = null!;
        private readonly Dictionary<int, double> heldCapacity = [];
        private readonly Dictionary<int, double> heldTakes = [];
        private int protectedMarket = -1;
        private IReadOnlyCollection<string> protectedGoods = [];
        private (ILookup<string, Existing> ByGood, Budget[] Budgets)? remaining;
        private readonly Country player;
        private bool outbid;

        public Calculation(Eu5Snapshot snapshot, Eu5World world, Eu5TradeData data, Eu5TradeRules rules, IReadOnlyDictionary<string, string> names)
        {
            (this.snapshot, this.world, this.data, this.rules, this.names) = (snapshot, world, data, rules, names);
            defines = rules.Defines;
            age = rules.Ages.GetValueOrDefault(data.Age) ?? throw new Eu5InstallException($"The installed game has no age '{data.Age}'.");
            worldCountries = world.Countries.ToDictionary(country => country.Id);
            tradeCountries = data.Countries.ToDictionary(country => country.CountryId);
            overlords = world.Dependencies.DistinctBy(link => link.SubjectId).ToDictionary(link => link.SubjectId);
            memberships = world.Diplomacy.Organizations.SelectMany(organization => organization.MemberIds.Select(id => (id, organization)))
                .ToLookup(pair => pair.id, pair => pair.organization);
            variables = world.Diplomacy.Countries.ToDictionary(facts => facts.CountryId, facts => facts.Variables);
            var id = snapshot.Player.CountryId;
            player = CountryOf(id);

            foreach (var relation in world.Diplomacy.Relations.Where(relation => relation.SecondId == id))
                granted.UnionWith((rules.Flags.GetValueOrDefault(relation.Type) ?? new HashSet<string>()).Select(flag => (flag, relation.FirstId)));
            foreach (var organization in world.Diplomacy.Organizations.Where(organization => organization.TargetId == id && rules.Has(organization.Type, Eu5TradeRules.Embargo)))
                granted.UnionWith(organization.MemberIds.Select(member => (Eu5TradeRules.Embargo, member)));
            foreach (var link in world.Dependencies)
            {
                if (link.SubjectId == id && rules.Has(link.Type, Eu5TradeRules.SubjectTariffExemption))
                    granted.Add((Eu5TradeRules.TariffExemption, link.OverlordId));
                if (link.OverlordId == id && rules.Has(link.Type, Eu5TradeRules.OverlordTariffExemption))
                    granted.Add((Eu5TradeRules.TariffExemption, link.SubjectId));
            }

            foreach (var war in world.Diplomacy.Wars)
                enemies.UnionWith(war.AttackerIds.Contains(id) ? war.DefenderIds : war.DefenderIds.Contains(id) ? war.AttackerIds : []);
            markets = data.Markets.ToDictionary(market => market.Id, MarketOf);
        }

        public void ReplaceMarket(Eu5TradeMarket market) => markets[market.Id] = MarketOf(market);

        public double DemandImpact(int marketId) => 1 + markets[marketId].Owner["export_impact_on_demand"];

        public bool HasCapacity() => (remaining ??= Remaining()).Budgets.Length > 0;

        public void Reset(int marketId, IReadOnlyCollection<string>? inputs)
        {
            heldCapacity.Clear();
            heldTakes.Clear();
            (protectedMarket, protectedGoods, remaining) = (marketId, inputs ?? [], null);
        }

        public void Hold(Eu5CapacityUse use)
        {
            heldCapacity[use.MarketId] = heldCapacity.GetValueOrDefault(use.MarketId) + use.Capacity;
            foreach (var (trade, capacity) in use.Taken)
                heldTakes[trade] = heldTakes.GetValueOrDefault(trade) + capacity;
            remaining = null;
        }

        public Eu5TradeReport Report(bool sameBuild)
        {
            var warnings = new List<string>();
            if (!sameBuild)
                warnings.Add($"The installed game is not known to be the build that wrote this save ({snapshot.Metadata.GameVersion}). The map is compatible, but the trade rules come from the installed build.");
            if (MonthOf(snapshot.Metadata.Date) - MonthOf(data.StartDate) < SettlingMonths)
                warnings.Add("The game is in its first year: prices can be far from where supply and demand lead them, so these routes are unreliable. Check again later before replacing trades.");
            if (data.Automated)
                warnings.Add("Trade is automated, so the game may change these trades by itself.");

            var routes = data.Routes.DistinctBy(route => (route.FromId, route.ToId)).ToDictionary(route => (route.FromId, route.ToId));
            var own = data.Trades.Where(trade => trade.OwnerId == player.Id && markets.ContainsKey(trade.FromId) && markets.ContainsKey(trade.ToId)).ToArray();
            var existing = own.Select(trade => ExistingOf(trade, routes.GetValueOrDefault((trade.FromId, trade.ToId)))).ToArray();
            if (own.Any(trade => !routes.ContainsKey((trade.FromId, trade.ToId))))
                warnings.Add("The save has no path for some current trades, so their estimated profit leaves out tolls.");
            if (existing.Any(trade => trade.Trade.Moved > 0 && trade.Terms.ImportTariff > 0))
                warnings.Add("Some current trades pay an import tariff whose cost is unknown, so their estimated profit is too high.");
            var byGood = existing.Where(trade => trade.Trade.Moved > 0 && trade.Trade.Assigned > 0).ToLookup(trade => trade.Trade.Good);
            var measured = own.Where(trade => trade.Moved > 0.1 && routes.ContainsKey((trade.FromId, trade.ToId))).ToArray();
            double? check = measured.Length == 0 ? null : Math.Round(measured.Count(trade =>
            {
                var transport = GoodOf(trade.Good).TransportCost;
                return Math.Abs(Multiplier(routes[(trade.FromId, trade.ToId)]) - trade.CapacityUsed / (trade.Moved * transport)) < 0.01;
            }) / (double)measured.Length, 2);
            if (check < 0.8)
                warnings.Add("The model reproduces the capacity use of fewer than 80% of the current trades, so capacity and profit are rough.");

            var byMarket = existing.ToLookup(trade => trade.Trade.CapacityMarketId);
            var budgets = markets.Values.SelectMany(market => market.Data.Merchants.Where(merchant => merchant.CountryId == player.Id && merchant.Capacity > 0)
                .Select(merchant =>
                {
                    var trades = byMarket[market.Data.Id].ToArray();
                    return new Budget(market, merchant.Capacity, Math.Max(0, merchant.Capacity - merchant.Used), trades,
                        trades.Where(trade => trade.Trade.Moved > 0 && trade.Trade.Assigned > 0 && !GoodOf(trade.Trade.Good).Slaves).OrderBy(trade => trade.PerCapacity).ToArray());
                })).ToArray();

            var current = new Eu5CurrentTrade(existing.Length, Round(existing.Sum(trade => trade.Profit)),
                snapshot.Player.Finances.IncomeBreakdown.FirstOrDefault(income => income.Name == "monthly_trade_balance") is { } crown ? Round(crown.Amount) : null,
                check, existing.Where(trade => trade.Trade.Moved > 0 && trade.Profit < 0).OrderBy(trade => trade.Profit).Take(MaxLosing)
                    .Select(trade => Describe(trade, trade.Trade.Assigned)).ToArray());
            if (Round(budgets.Sum(budget => budget.Idle)) is > 0 and var idle && idle >= 0.1 * budgets.Sum(budget => budget.Capacity))
                warnings.Add(string.Create(CultureInfo.InvariantCulture, $"{idle} capacity is assigned to trades that moved nothing, often because they were set up this month. It is not used for new trades; check again after the turn of the month."));
            var capacity = budgets.OrderByDescending(budget => budget.Capacity)
                .Select(budget => new Eu5TradeCapacity(budget.Market.Name, Round(budget.Capacity), Round(budget.Free), Round(budget.Idle), budget.Trades.Length, Round(budget.Trades.Sum(trade => trade.Profit)))).ToArray();
            var model = new Eu5TradeModel(Math.Round(player.Range), player.Unknown, Limits);

            var excluded = new SortedDictionary<string, int>(StringComparer.Ordinal);
            var traded = own.Select(trade => (trade.FromId, trade.ToId, trade.Good)).ToHashSet();
            var best = new Dictionary<(string Good, bool Unverified), Candidate>();
            foreach (var budget in budgets.Where(budget => budget.Total >= defines.MinimumCapacity))
            foreach (var route in routes.Values)
            {
                var export = route.FromId == budget.Market.Data.Id;
                if (!export && route.ToId != budget.Market.Data.Id)
                    continue;
                var (from, to) = (markets[route.FromId], markets[route.ToId]);
                var other = export ? to : from;
                var closed = !other.Data.Discovered ? "undiscovered" : Closed(from.Owner) ?? Closed(to.Owner);
                var multiplier = Multiplier(route);
                List<string>? doubts = null;
                foreach (var source in from.Goods.Values)
                {
                    var good = source.Good;
                    if (good.Slaves || source.Available * good.TransportCost * multiplier < defines.MinimumCapacity || traded.Contains((route.FromId, route.ToId, good.Key)))
                        continue;
                    var target = StockOf(to, good);
                    if (target.Price <= source.Price)
                        continue;
                    var terms = TermsOf(from, to, source, target, export, good.TransportCost * multiplier, route);
                    if (MoneyOf(terms, 1, terms.CapacityPerUnit, source.Price, target.Price).Profit <= 0)
                        continue;
                    if ((closed ?? Banned(from, to, good)) is { } reason)
                    {
                        excluded[reason] = excluded.GetValueOrDefault(reason) + 1;
                        continue;
                    }

                    doubts ??= Doubts(from, to, route);
                    var unverified = doubts;
                    if (good.Food > 0 && from.Data.Food <= 0)
                        unverified = [.. doubts, $"{from.Name} has no food in stock, which can stop exports of food."];
                    if (terms.ImportTariff > 0)
                        unverified = [.. unverified, $"{NameOf(to.Owner.Id)} charges an import tariff of {Percent(terms.ImportTariff)} on this good, whose cost is unknown and left out of the profit."];
                    var affected = byGood[good.Key].Where(trade => Touches(trade.Trade, route.FromId) || Touches(trade.Trade, route.ToId)).ToArray();
                    if (Choose(budget, affected.Length > 0 ? terms with { Affected = affected } : terms, unverified) is not { } candidate)
                        continue;
                    var key = (good.Key, unverified.Count > 0);
                    if (!best.TryGetValue(key, out var known) || candidate.Gain > known.Gain)
                        best[key] = candidate;
                }
            }

            var ranked = best.Values.OrderByDescending(candidate => candidate.Gain).ToArray();
            var open = ranked.Where(candidate => candidate.Unverified.Count == 0).Take(MaxRoutes).ToArray();
            var doubtful = ranked.Where(candidate => candidate.Unverified.Count > 0 && (open.Length == 0 || candidate.Gain > open[0].Gain)).Take(MaxUnverified).ToArray();
            var none = open.Length + doubtful.Length > 0 ? null
                : budgets.Length == 0 ? "The country has no trade capacity in any market, so it cannot set up trades."
                : budgets.All(budget => budget.Total < defines.MinimumCapacity)
                    ? budgets.Any(budget => budget.Idle >= defines.MinimumCapacity) ? "The trade capacity is assigned to trades that moved nothing, so it is unknown what they earn. Check again after the turn of the month."
                    : "There is too little trade capacity to set up a new trade."
                : outbid ? "No new trade would earn more than the trades that already use the capacity."
                : "No reachable market offers a profitable trade now.";
            return new(none, current, capacity, warnings, open.Select(Describe).ToArray(), doubtful.Select(Describe).ToArray(), excluded, model);
        }

        private Candidate? Choose(Budget budget, Terms terms, List<string> unverified)
        {
            var byCapacity = Math.Min(budget.Total, MaxCapacity) / terms.CapacityPerUnit;
            var maximum = Math.Min(terms.Source.Available, byCapacity);
            var minimum = defines.MinimumCapacity / terms.CapacityPerUnit;
            var (volume, gain) = (0d, 0d);
            void Try(double candidate)
            {
                if (candidate < minimum - 1e-9 || candidate > maximum + 1e-9)
                    return;
                var value = Gain(budget, terms, candidate);
                if (value > gain)
                    (volume, gain) = (candidate, value);
            }

            // Geometric steps also find small volumes in large markets.
            var ratio = Math.Pow(maximum / minimum, 1d / Steps);
            for (var step = 0; step <= Steps; step++)
                Try(step == Steps ? maximum : minimum * Math.Pow(ratio, step));
            Try(budget.Free / terms.CapacityPerUnit);
            if (volume == 0)
            {
                outbid = outbid || budget.Cost(defines.MinimumCapacity) > 0 && After(terms, minimum).Profit > 0;
                return null;
            }
            for (var width = volume * (ratio - 1); width > volume * 0.005; width /= 2)
            {
                var center = volume;
                Try(Math.Min(maximum, center + width));
                Try(Math.Max(minimum, center - width));
            }

            var risks = Risks(terms);
            if (terms.From.Owner != player && terms.To.Owner != terms.From.Owner && !granted.Contains((Eu5TradeRules.TariffExemption, terms.From.Owner.Id))
                && terms.From.Owner.Data.ExportTariffs?.GetValueOrDefault(terms.Source.Good.Key) < 0)
                risks.Add($"{NameOf(terms.From.Owner.Id)} pays a subvention on this export; it is left out of the profit.");
            if (terms.ImportTariff < 0)
                risks.Add($"{NameOf(terms.To.Owner.Id)} pays a subvention of {Percent(-terms.ImportTariff)} on this import; it is left out of the profit.");
            var limit = volume < maximum * 0.99 ? "diminishingReturns" : terms.Source.Available <= byCapacity ? "supply" : budget.Total > MaxCapacity ? "tradeSize" : "capacity";
            return new(budget, terms, volume, limit, maximum, gain, unverified, risks);
        }

        private static List<string> Risks(Terms terms)
        {
            var risks = new List<string>();
            if (terms.Target.TemporaryShare >= 0.25)
                risks.Add($"{Percent(terms.Target.TemporaryShare)} of the demand in {terms.To.Name} comes from {terms.Target.TemporaryCause}.");
            if (terms.Source.EventSupplyShare >= 0.25)
                risks.Add($"{Percent(terms.Source.EventSupplyShare)} of the goods available in {terms.From.Name} come from {terms.Source.EventCause}, which lowers the demand there.");
            if (terms.Target is { Supply: 0, Demand: 0 })
                risks.Add($"This good has no supply or demand in {terms.To.Name} now.");
            return risks;
        }

        private double Gain(Budget budget, Terms terms, double volume)
        {
            var capacity = volume * terms.CapacityPerUnit;
            return After(terms, volume).Profit - budget.Cost(capacity) + EffectOnOwnTrades(budget, terms, volume);
        }

        private double EffectOnOwnTrades(Budget budget, Terms terms, double volume) =>
            // Only harm counts: the price effect is too uncertain to recommend a trade for lifting other trades.
            Math.Min(0, PriceEffects(budget, terms, volume).Sum(effect => effect.Change));

        /// <summary>For each affected trade, the profit change of the capacity that it keeps.</summary>
        private IEnumerable<(Existing Trade, double Change, double Left)> PriceEffects(Budget budget, Terms terms, double volume)
        {
            if (terms.Affected.Length == 0)
                return [];
            var (buy, sell) = Prices(terms, volume);
            var taken = budget.Taken(volume * terms.CapacityPerUnit).ToDictionary(entry => entry.Trade, entry => entry.Taken, (IEqualityComparer<Existing>)ReferenceEqualityComparer.Instance);
            double Moved(Market market, Stock stock) => market.Data.Id == terms.From.Data.Id ? buy : market.Data.Id == terms.To.Data.Id ? sell : stock.Price;
            return terms.Affected.Select(trade =>
            {
                var other = trade.Terms;
                var kept = 1 - taken.GetValueOrDefault(trade) / trade.Trade.Assigned;
                var change = MoneyOf(other, trade.Trade.Moved, trade.Trade.CapacityUsed, Moved(other.From, other.Source), Moved(other.To, other.Target)).Profit - trade.Profit;
                return (trade, kept * change, trade.Trade.Assigned * kept);
            });
        }

        private Money After(Terms terms, double volume)
        {
            var (buy, sell) = Prices(terms, volume);
            return MoneyOf(terms, volume, volume * terms.CapacityPerUnit, buy, sell);
        }

        private (double Buy, double Sell) Prices(Terms terms, double volume) => (
            terms.Source.Price * Target(terms.Source.Good, terms.Source.Supply, terms.Source.Demand + terms.Source.ExportWeight * volume) / terms.Source.Target,
            terms.Target.Price * Target(terms.Target.Good, terms.Target.Supply + defines.TradeSupplyWeight * volume, terms.Target.Demand) / terms.Target.Target);

        private double Target(Eu5Good good, double supply, double demand)
        {
            // Events can push demand below 0; the game then prices as if there were none.
            (supply, demand) = (supply + defines.PriceOffset, Math.Max(0, demand) + defines.PriceOffset);
            return good.BasePrice * Math.Clamp((demand + age.Stability * supply) / (supply + age.Stability * demand), age.Stability, age.Maximum);
        }

        private Money MoneyOf(Terms terms, double volume, double capacity, double buyPrice, double sellPrice)
        {
            var buy = volume * buyPrice * (1 - terms.Discount);
            var margin = volume * sellPrice - buy;
            var maintenance = defines.Maintenance * capacity / (1 + player["merchant_maintenance_efficiency"]);
            var toll = terms.Toll ? defines.TollFactor * Math.Max(0, margin - maintenance) : 0;
            if (margin > 0)
                margin *= 1 + player["selling_efficiency"];
            return new(buy, buy + margin, maintenance, toll, terms.Tariff * volume * buyPrice);
        }

        private double Multiplier(Eu5TradeRoute route)
        {
            var distance = defines.RouteCostMultiplier * (route.Sea / (1 + player["trade_sea_efficiency"]) + route.Land / (1 + player["trade_land_efficiency"]) + route.Port + route.Mixed);
            return 1 + Math.Max(0, distance - player.Range) / defines.DistanceDivisor;
        }

        private Terms TermsOf(Market from, Market to, Stock source, Stock target, bool export, double capacityPerUnit, Eu5TradeRoute? route)
        {
            var foreign = from.Owner != player;
            var discount = player[export ? "export_efficiency" : "import_efficiency"] + (foreign ? from.Owner["foreign_export_from_market_efficiency"] : 0);
            var tariff = foreign && from.Owner != to.Owner && !granted.Contains((Eu5TradeRules.TariffExemption, from.Owner.Id))
                ? Math.Max(0, from.Owner.Data.ExportTariffs?.GetValueOrDefault(source.Good.Key) ?? 0) : 0;
            var importTariff = to.Owner != player && from.Owner != to.Owner && !granted.Contains((Eu5TradeRules.TariffExemption, to.Owner.Id))
                ? to.Owner.Data.ImportTariffs?.GetValueOrDefault(source.Good.Key) ?? 0 : 0;
            var toll = route?.TollOwnerId is { } owner && owner != player.Id && !granted.Contains((Eu5TradeRules.TollExemption, owner));
            return new(from, to, source, target, export, capacityPerUnit, discount, tariff, importTariff, toll);
        }

        private Existing ExistingOf(Eu5Trade trade, Eu5TradeRoute? route)
        {
            var (from, to, good) = (markets[trade.FromId], markets[trade.ToId], GoodOf(trade.Good));
            var terms = TermsOf(from, to, StockOf(from, good), StockOf(to, good), trade.CapacityMarketId == trade.FromId, 0, route);
            // The game charges maintenance only for the capacity used.
            return new(trade, terms, MoneyOf(terms, trade.Moved, trade.CapacityUsed, terms.Source.Price, terms.Target.Price).Profit);
        }

        private string? Closed(Country owner) => owner == player ? null
            : granted.Contains((Eu5TradeRules.Embargo, owner.Id)) ? "embargo"
            : owner.Isolated && !granted.Contains((Eu5TradeRules.IsolationExemption, owner.Id)) ? "isolation"
            : null;

        private static string? Banned(Market from, Market to, Eu5Good good) => from.Owner == to.Owner ? null
            : from.Owner[Eu5TradeRules.ExportBan + good.Key] > 0 ? "exportBan"
            : to.Owner[Eu5TradeRules.ImportBan + good.Key] > 0 ? "importBan"
            : null;

        private List<string> Doubts(Market from, Market to, Eu5TradeRoute route)
        {
            var doubts = new List<string>();
            foreach (var market in new[] { from, to })
            {
                if (enemies.Contains(market.Owner.Id))
                    doubts.Add($"{market.Name} belongs to {NameOf(market.Owner.Id)}, an enemy in a war.");
                if (market.Owner != player && !granted.Contains((Eu5TradeRules.IsolationExemption, market.Owner.Id)) && market.Owner.Unknown.Any(source => source.EndsWith(": trade_isolation", StringComparison.Ordinal)))
                    doubts.Add($"{NameOf(market.Owner.Id)} may be in isolation.");
            }

            foreach (var id in route.Crossed ?? [])
            {
                if (id == from.Owner.Id || id == to.Owner.Id)
                    continue;
                var reason = enemies.Contains(id) ? "an enemy in a war" : Closed(CountryOf(id)) switch
                {
                    "embargo" => "which has an embargo on the country",
                    "isolation" => "which is in isolation",
                    _ => null
                };
                if (reason is not null)
                    doubts.Add($"The usual path crosses {NameOf(id)}, {reason}.");
            }

            if (route.Undiscovered)
                doubts.Add("The usual path crosses undiscovered land or sea.");
            return doubts;
        }

        private Eu5TradeOption Describe(Candidate candidate)
        {
            var (budget, terms, volume) = (candidate.Budget, candidate.Terms, candidate.Volume);
            var capacity = volume * terms.CapacityPerUnit;
            var money = After(terms, volume);
            var (buy, sell) = Prices(terms, volume);
            var minimum = defines.MinimumCapacity / terms.CapacityPerUnit;
            var volumes = new[] { volume / 2, volume, volume * 1.5, candidate.Maximum }.Where(other => other >= minimum - 1e-9 && other <= candidate.Maximum + 1e-9)
                .DistinctBy(Round).Order().Select(other => new Eu5TradeVolume(Round(other), Round(other * terms.CapacityPerUnit), Round(After(terms, other).Profit), Round(Gain(budget, terms, other)))).ToArray();
            return new(terms.Source.Good.Name, terms.From.Name, terms.To.Name, candidate.Unverified.Count > 0 ? "unverified" : "open", candidate.Unverified,
                terms.Export ? "export" : "import", Round(volume), Round(terms.Source.Available), candidate.LimitedBy, Round(capacity), Round(terms.CapacityPerUnit),
                Round(candidate.Gain), Round(money.Profit), Round(MoneyOf(terms, volume, capacity, terms.Source.Price, terms.Target.Price).Profit), Round(EffectOnOwnTrades(budget, terms, volume)),
                new(Round(money.Buy), Round(money.Sell), Round(money.Maintenance), Round(money.Toll), Round(money.Tariff)),
                new(Round(terms.Source.Price), Round(buy)), new(Round(terms.Target.Price), Round(sell)),
                Replaced(budget.Taken(capacity).ToArray()), volumes, candidate.Risks);
        }

        private Eu5ReplacedTrades? Replaced((Existing Trade, double Taken)[] taken) => taken.Length == 0 ? null : new(
            Round(taken.Sum(entry => entry.Taken)), Round(taken.Sum(entry => entry.Taken * entry.Trade.GivenUp)),
            taken.Select(entry => Describe(entry.Trade, entry.Taken)).ToArray());

        private Eu5ExistingTrade Describe(Existing trade, double capacity) => new(GoodOf(trade.Trade.Good).Name,
            markets[trade.Trade.FromId].Name, markets[trade.Trade.ToId].Name, Round(capacity), Round(trade.Trade.Assigned > 0 ? capacity * trade.PerCapacity : trade.Profit));

        private Country CountryOf(int id)
        {
            if (countries.TryGetValue(id, out var known))
                return known;
            var facts = tradeCountries.GetValueOrDefault(id) ?? throw new InvalidDataException($"The trade data has no country {id}.");
            var sources = new List<(string Source, double Scale)> { ("auto_modifiers/country_base_values", 1), ("age/" + data.Age, 1) };
            sources.AddRange(facts.Sources.Select(index => (data.SourceNames[index], 1d)));
            sources.AddRange(facts.ScaledSources.Select(source => (source.Name, source.Amount)));
            sources.AddRange(memberships[id].SelectMany(organization => organization.Policies).Select(policy => ("laws/" + policy, 1d)));
            if (overlords.TryGetValue(id, out var link))
                sources.Add(("subject_types/" + link.Type, 1));
            var audience = id == snapshot.Player.CountryId ? "player" : "ai";
            sources.AddRange(data.GameRules.SelectMany(rule => rules.RuleModifiers.GetValueOrDefault(rule) ?? [])
                .Where(rule => rule.Audience == audience || rule.Audience == "all").Select(rule => ("static_modifiers/" + rule.Modifier, 1d)));
            if (facts.CourtLanguage is not null && data.Markets.FirstOrDefault(market => market.Id == facts.CapitalMarketId)?.Dialect == facts.CourtLanguage)
                sources.Add(("static_modifiers/court_language_is_market_language", 1));

            var totals = new Dictionary<string, double>(StringComparer.Ordinal);
            var unknown = new List<string>();
            foreach (var (source, scale) in sources)
            foreach (var modifier in rules.Modifiers.GetValueOrDefault(source) ?? [])
            {
                if (modifier.Unknown)
                    unknown.Add($"{source}: {modifier.Key}");
                else if ((modifier.LeaderOf is null || memberships[id].Any(organization => organization.Type == modifier.LeaderOf && organization.LeaderId == id))
                    && (modifier.Variable is null || variables.GetValueOrDefault(id)?.Contains(modifier.Variable) == true))
                    totals[modifier.Key] = totals.GetValueOrDefault(modifier.Key) + modifier.Value * scale;
            }

            return countries[id] = new(id, facts, totals, unknown);
        }

        private Market MarketOf(Eu5TradeMarket market)
        {
            var owner = CountryOf(market.OwnerId);
            var impact = 1 + owner["export_impact_on_demand"];
            var location = world.LocationNames[market.CenterId - 1];
            // A type that this game build lacks only leaves the length of its demand unknown.
            var unexplained = (market.EventDemands ?? []).Any(added => !rules.Demands.ContainsKey(added.Type));
            var events = (market.EventDemands ?? []).SelectMany(added => (rules.Demands.GetValueOrDefault(added.Type) ?? Empty).Keys.Select(good => (Good: good, Added: added)))
                .ToLookup(pair => pair.Good, pair => pair.Added);
            return new(market, names.GetValueOrDefault(location, location), owner, market.Goods.ToDictionary(stock => stock.Good, stock =>
            {
                var good = GoodOf(stock.Good);
                var supply = (stock.Supply ?? Empty).Sum(part => part.Value * part.Key switch
                {
                    "Trade" => defines.TradeSupplyWeight,
                    "BurgherTrades" => defines.BurgherSupplyWeight,
                    _ => 1
                });
                var demands = stock.Demand ?? Empty;
                var demand = demands.Sum(part => part.Value * part.Key switch
                {
                    "Trade" => defines.TradeDemandWeight * impact,
                    "BurgherTrades" => defines.BurgherDemandWeight * impact,
                    _ => 1
                });
                var total = demands.Values.Sum();
                var available = Math.Max(0, Math.Min(stock.AllowedExport, stock.Possible - demands.GetValueOrDefault("Trade")));
                var (added, built) = (demands.GetValueOrDefault("Temporary"), demands.GetValueOrDefault("Construction"));
                string? origin = null;
                if (added != 0)
                {
                    var left = events[good.Key].Where(source => source.Months >= 0).Select(source => source.Months).ToArray();
                    if (left.Length > 0)
                        origin = $"an event with {Months(left.Min())} left";
                    else if (events[good.Key].Any(source => rules.RemovableDemands.Contains(source.Type)))
                        origin = "an event that can end at any time";
                    else if (unexplained || !events.Contains(good.Key))
                        origin = "an event of unknown length";
                    else
                        added = 0;
                }

                var cause = added > 0 ? built > 0 ? $"construction and {origin}" : origin : "construction, which can end";

                return new Stock(good, stock.Price ?? good.BasePrice, supply, demand, defines.TradeDemandWeight * impact, Target(good, supply, demand), available,
                    total > 0 ? (Math.Max(0, added) + built) / total : 0, cause, available > 0 && added < 0 ? Math.Min(1, -added / available) : 0, origin);
            }));
        }

        public Eu5RouteQuote? BestExport(int fromMarketId, string goodKey, double volume, out Eu5CapacityUse? use)
        {
            use = null;
            return volume > 0 && markets.TryGetValue(fromMarketId, out var from) && StockOf(from, GoodOf(goodKey)).Available > 0
                ? BestQuote(routesFrom[fromMarketId], GoodOf(goodKey), volume, atLeastSmallest: false, out use)
                : null;
        }

        public Eu5RouteQuote? BestImport(int toMarketId, string goodKey, double volume, out Eu5CapacityUse? use)
        {
            use = null;
            return volume > 0 && markets.ContainsKey(toMarketId)
                ? BestQuote(routesTo[toMarketId], GoodOf(goodKey), volume, atLeastSmallest: true, out use)
                : null;
        }

        public Eu5RouteQuote? Repeat(Eu5CapacityUse route, out Eu5CapacityUse? use) =>
            BestQuote(routesTo[route.Route.ToId].Where(known => known.FromId == route.Route.FromId), GoodOf(route.Route.Good), route.Volume, atLeastSmallest: false, out use, route.MarketId);

        private Eu5RouteQuote? BestQuote(IEnumerable<Eu5TradeRoute> routes, Eu5Good good, double volume, bool atLeastSmallest, out Eu5CapacityUse? use, int? capacityMarket = null)
        {
            use = null;
            if (good.Slaves)
                return null;
            var (byGood, budgets) = remaining ??= Remaining();
            Eu5RouteQuote? best = null;
            foreach (var route in routes)
            {
                if (route.FromId == route.ToId || traded.Contains((route.FromId, route.ToId, good.Key)))
                    continue;
                var (from, to) = (markets[route.FromId], markets[route.ToId]);
                var source = StockOf(from, good);
                if (source.Available <= 0)
                    continue;
                foreach (var budget in budgets.Where(budget => capacityMarket is null || budget.Market.Data.Id == capacityMarket))
                {
                    var export = route.FromId == budget.Market.Data.Id;
                    if (!export && route.ToId != budget.Market.Data.Id)
                        continue;
                    var other = export ? to : from;
                    var closed = !other.Data.Discovered ? "undiscovered" : Closed(from.Owner) ?? Closed(to.Owner) ?? Banned(from, to, good);
                    if (closed is not null)
                        continue;
                    var target = StockOf(to, good);
                    var terms = TermsOf(from, to, source, target, export, good.TransportCost * Multiplier(route), route);
                    var moved = atLeastSmallest ? Math.Max(volume, defines.MinimumCapacity / terms.CapacityPerUnit) : volume;
                    var capacity = moved * terms.CapacityPerUnit;
                    if (capacity < defines.MinimumCapacity - 1e-9 || capacity > Math.Min(budget.Total, MaxCapacity) + 1e-9 || moved > source.Available + 1e-9)
                        continue;
                    var doubts = Doubts(from, to, route);
                    if (good.Food > 0 && from.Data.Food <= 0)
                        doubts.Add($"{from.Name} has no food in stock, which can stop exports of food.");
                    if (terms.ImportTariff > 0)
                        doubts.Add($"{NameOf(to.Owner.Id)} charges an import tariff of {Percent(terms.ImportTariff)} on this good, whose cost is unknown and left out of the profit.");
                    var affected = byGood[good.Key].Where(trade => Touches(trade.Trade, route.FromId) || Touches(trade.Trade, route.ToId)).ToArray();
                    terms = affected.Length > 0 ? terms with { Affected = affected } : terms;
                    var gain = Gain(budget, terms, moved);
                    var open = doubts.Count == 0;
                    if (best is not null && (best.Access == "open" && !open || (best.Access == "open") == open && Round(gain) <= best.Gain))
                        continue;
                    var (buy, sell) = Prices(terms, moved);
                    var taken = budget.Taken(capacity).ToArray();
                    best = new(good.Name, from.Name, to.Name, open ? "open" : "unverified", doubts, export ? "export" : "import",
                        Round(moved), Round(capacity), Round(gain), Round(After(terms, moved).Profit),
                        Round(source.Price), Round(buy), Round(target.Price), Round(sell), Replaced(taken), budget.Market.Name, Risks(terms));
                    use = new(budget.Market.Data.Id, (route.FromId, route.ToId, good.Key), moved, capacity, taken.Select(entry => (entry.Trade.Id, entry.Taken)).ToArray(),
                        PriceEffects(budget, terms, moved).Where(effect => effect.Left >= Negligible).Select(effect => (effect.Trade.Id, effect.Change, effect.Left)).ToArray());
                }
            }

            return best;
        }

        /// <summary>Current trades and capacity budgets after the holds.</summary>
        private (ILookup<string, Existing>, Budget[]) Remaining()
        {
            var left = existingTrades.Select(Remaining).OfType<Existing>().ToArray();
            var byMarket = left.ToLookup(trade => trade.Trade.CapacityMarketId);
            var budgets = markets.Values.SelectMany(market => market.Data.Merchants.Where(merchant => merchant.CountryId == player.Id && merchant.Capacity > 0)
                .Select(merchant =>
                {
                    var trades = byMarket[market.Data.Id].ToArray();
                    var free = Math.Max(0, merchant.Capacity - merchant.Used - heldCapacity.GetValueOrDefault(market.Data.Id));
                    return new Budget(market, merchant.Capacity, free, trades, trades
                        .Where(trade => trade.Trade.Moved > 0 && trade.Trade.Assigned > 0 && !GoodOf(trade.Trade.Good).Slaves)
                        .Where(trade => trade.Trade.ToId != protectedMarket || !protectedGoods.Contains(trade.Trade.Good))
                        .OrderBy(trade => trade.PerCapacity).ToArray());
                })).Where(budget => budget.Total >= defines.MinimumCapacity).ToArray();
            return (left.Where(trade => trade.Trade.Moved > 0 && trade.Trade.Assigned > 0).ToLookup(trade => trade.Trade.Good), budgets);
        }

        private Existing? Remaining(Existing trade)
        {
            var taken = heldTakes.GetValueOrDefault(trade.Id);
            if (taken <= 0)
                return trade;
            var kept = 1 - taken / trade.Trade.Assigned;
            return kept * trade.Trade.Assigned < Negligible ? null : trade with
            {
                Trade = trade.Trade with { Assigned = trade.Trade.Assigned * kept, Moved = trade.Trade.Moved * kept, CapacityUsed = trade.Trade.CapacityUsed * kept },
                Profit = trade.Profit * kept
            };
        }

        public void IndexRoutes()
        {
            var routes = data.Routes.DistinctBy(route => (route.FromId, route.ToId)).ToDictionary(route => (route.FromId, route.ToId));
            var known = routes.Values.Where(route => markets.ContainsKey(route.FromId) && markets.ContainsKey(route.ToId)).ToArray();
            routesFrom = known.ToLookup(route => route.FromId);
            routesTo = known.ToLookup(route => route.ToId);
            var own = data.Trades.Where(trade => trade.OwnerId == player.Id && markets.ContainsKey(trade.FromId) && markets.ContainsKey(trade.ToId)).ToArray();
            existingTrades = own.Select((trade, index) => ExistingOf(trade, routes.GetValueOrDefault((trade.FromId, trade.ToId))) with { Id = index }).ToArray();
            traded = own.Select(trade => (trade.FromId, trade.ToId, trade.Good)).ToHashSet();
        }

        private Stock StockOf(Market market, Eu5Good good)
        {
            if (!market.Goods.TryGetValue(good.Key, out var stock))
                market.Goods[good.Key] = stock = new(good, good.BasePrice, 0, 0, defines.TradeDemandWeight * (1 + market.Owner["export_impact_on_demand"]), Target(good, 0, 0), 0);
            return stock;
        }

        private Eu5Good GoodOf(string key) => rules.Goods.GetValueOrDefault(key) ?? throw new Eu5InstallException($"The installed game has no good '{key}'.");

        private string NameOf(int id) => worldCountries.GetValueOrDefault(id) is { } country
            ? country.NameKey is { } key ? names.GetValueOrDefault(key, key) : country.Tag
            : throw new InvalidDataException($"Country {id} was not in the save.");
    }

    private static readonly IReadOnlyDictionary<string, double> Empty = new Dictionary<string, double>();

    private static bool Touches(Eu5Trade trade, int market) => trade.FromId == market || trade.ToId == market;

    private static int MonthOf(string date) => date.Split('.') is [var year, var month, _, ..]
        ? int.Parse(year, CultureInfo.InvariantCulture) * 12 + int.Parse(month, CultureInfo.InvariantCulture)
        : throw new InvalidDataException($"Expected a date, got '{date}'.");

    private static string Months(int months) => months == 1 ? "1 month" : string.Create(CultureInfo.InvariantCulture, $"{months} months");

    private static string Percent(double share) => string.Create(CultureInfo.InvariantCulture, $"{share * 100:0}%");

    private static double Round(double value) => Math.Round(value, 2) + 0d;
}
