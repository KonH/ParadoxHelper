using ParadoxHelper.Eu5.Clausewitz;

namespace ParadoxHelper.Eu5.Snapshot;

/// <summary>Markets and trades. Rules and evidence: docs/eu5-save-format.md, "Trade".</summary>
public sealed partial class Eu5SnapshotExtractor
{
    private const int NoLocation = 65535;

    private static Dictionary<string, double>? ReadAmounts(Eu5SnapshotParse parse, State state)
    {
        Dictionary<string, double>? amounts = null;
        parse.ReadObject(name => (amounts ??= [])[state.Shared(name)] = parse.ReadDouble());
        return amounts;
    }

    private static void ReadMerchant(Eu5SnapshotParse parse, MarketDraft market)
    {
        var node = parse.Value();
        market.Merchants.Add(new(node.OptInt("country", parse) ?? throw parse.Error($"merchant in market {market.Id} is missing country"),
            node.NonZeroDouble("power", parse), node.NonZeroDouble("capacity", parse), node.NonZeroDouble("used", parse)));
    }

    private static void ReadEventDemands(Eu5SnapshotParse parse, MarketDraft market) => parse.ReadObject(_ => throw parse.Error($"Unexpected key in temporary of market {market.Id}"), onUnkeyedObject: () =>
    {
        var node = parse.Value();
        (market.EventDemands ??= []).Add(new(node.OptScalar("type", parse) ?? throw parse.Error($"temporary demand in market {market.Id} is missing type"),
            node.OptInt("months", parse) ?? 0));
    });

    private static void ReadTrades(Eu5SnapshotParse parse, State state) => parse.ReadLargeDatabaseEntries(id =>
    {
        int? owner = null, market = null;
        uint? path = null;
        string? good = null;
        double assigned = 0, moved = 0, used = 0;
        parse.ReadObject(field =>
        {
            switch (field)
            {
                case "trade_owner": owner = parse.ReadInt(); break;
                case "capacity": market = parse.ReadInt(); break;
                case "trade_path": path = parse.ParseId(parse.ReadScalar()); break;
                case "which": good = state.Shared(parse.ReadScalar()); break;
                case "size": assigned = parse.ReadDouble(); break;
                case "effect": moved = parse.ReadDouble(); break;
                case "cached": used = parse.ReadDouble(); break;
                default: parse.Skip(); break;
            }
        });
        if (owner is null || market is null || path is null || good is null)
            throw parse.Error($"trade {id} is missing trade_owner, capacity, trade_path or which");
        state.Trades.Add((path.Value, new(owner.Value, market.Value, 0, 0, good, assigned, moved, used)));
    });

    private static void ReadTradePaths(Eu5SnapshotParse parse, State state)
    {
        state.HasTradePaths = true;
        parse.ReadObject(key =>
        {
            switch (key)
            {
                case "database":
                    parse.ReadObject(idText =>
                    {
                        if (parse.IsNone())
                        {
                            parse.Skip();
                            return;
                        }

                        int? from = null, to = null;
                        parse.ReadObject(field =>
                        {
                            switch (field)
                            {
                                case "from": from = parse.ReadInt(); break;
                                case "to": to = parse.ReadInt(); break;
                                default: parse.Skip(); break;
                            }
                        });
                        state.TradePaths[parse.ParseId(idText)] = from is { } a && to is { } b ? (a, b) : throw parse.Error($"trade path {idText} is missing from or to");
                    });
                    break;
                case "market_pair_costs":
                    parse.ReadObject(_ => throw parse.Error("Unexpected key in market_pair_costs"), onUnkeyedObject: () => state.Routes.Add(ReadRoute(parse)));
                    break;
                default:
                    parse.Skip();
                    break;
            }
        });
    }

    private static RouteDraft ReadRoute(Eu5SnapshotParse parse)
    {
        int? from = null, to = null;
        double sea = 0, land = 0, port = 0, mixed = 0;
        var toll = NoLocation;
        var path = new List<int>();
        parse.ReadObject(field =>
        {
            switch (field)
            {
                case "from": from = parse.ReadInt(); break;
                case "to": to = parse.ReadInt(); break;
                case "trade_sea_cost": sea = parse.ReadDouble(); break;
                case "trade_land_cost": land = parse.ReadDouble(); break;
                case "trade_port_cost": port = parse.ReadDouble(); break;
                case "trade_mixed_cost": mixed = parse.ReadDouble(); break;
                case "sound_toll": toll = parse.ReadInt(); break;
                case "path": parse.ReadObject(_ => parse.Skip(), location => path.Add(parse.ParseInt(location))); break;
                default: parse.Skip(); break;
            }
        });
        if (from is null || to is null)
            throw parse.Error("market_pair_costs entry is missing from or to");
        return new(new(from.Value, to.Value, sea, land, port, mixed), toll, [.. path]);
    }

    private static void ReadDiscovered(Eu5SnapshotParse parse, State state) => parse.ReadObject(key =>
    {
        if (key != "countries")
        {
            parse.Skip();
            return;
        }

        parse.ReadObject(country =>
        {
            var ranges = new List<int>();
            parse.ReadObject(_ => parse.Skip(), value => ranges.Add(parse.ParseInt(value)));
            state.Discovered[parse.ParseInt(country)] = ranges;
        });
    });

    private static void ReadTimedTradeModifiers(ClausewitzNode modifiers, Eu5SnapshotParse parse, CountryDraft country)
    {
        foreach (var modifier in modifiers.Children())
            if (modifier.OptScalar("modifier", parse) is { } name)
                country.ScaledTradeSources.Add(new("static_modifiers/" + name, modifier.OptDouble("last_applied_decay_size", parse) ?? modifier.OptDouble("size", parse) ?? 1));
    }

    /// <summary>Null when the save has no trade paths. Runs before <see cref="BuildLevies"/>, which adds to the same source lists.</summary>
    private static Eu5TradeData? BuildTrade(State state, Eu5SnapshotParse parse)
    {
        if (!state.HasTradePaths)
            return null;
        var player = state.PlayedCountryId!.Value;
        var owners = new Dictionary<int, int>();
        foreach (var location in state.Locations)
            if (location.OwnerId is { } owner)
                owners[location.Id] = owner;
        var discovered = DiscoveredBy(state, player, parse);
        bool Known(int location) => location < discovered.Length && discovered[location];
        int? OwnerOf(int location) => owners.TryGetValue(location, out var owner) ? owner : null;

        var markets = state.Markets.Values.Select(market =>
        {
            var center = market.Center ?? throw parse.Error($"market {market.Id} is missing center");
            return new Eu5TradeMarket(market.Id, center, OwnerOf(center) ?? throw parse.Error($"center {center} of market {market.Id} has no owner"),
                market.Food, Known(center), market.Merchants, market.TradeGoods, market.Dialect, market.EventDemands);
        }).ToDictionary(market => market.Id);

        var trades = state.Trades.Select(trade => state.TradePaths.TryGetValue(trade.Path, out var path)
            ? trade.Trade with { FromId = path.From, ToId = path.To }
            : throw parse.Error($"trade path {trade.Path} was not in trade_path_manager")).ToArray();

        var issuing = markets.Values.Where(market => market.Merchants.Any(merchant => merchant.CountryId == player && merchant.Capacity > 0))
            .Select(market => market.Id).ToHashSet();
        var countries = markets.Values.Select(market => market.OwnerId).Append(player).ToHashSet();
        var routes = new List<Eu5TradeRoute>();
        foreach (var (route, toll, path) in state.Routes)
        {
            if (!(issuing.Contains(route.FromId) || issuing.Contains(route.ToId))
                || !markets.ContainsKey(route.FromId) || !markets.ContainsKey(route.ToId))
                continue;
            var crossed = new List<int>();
            var hidden = false;
            for (var index = 1; index < path.Length - 1; index++)
            {
                hidden |= !Known(path[index]);
                if (owners.TryGetValue(path[index], out var owner) && owner != player && !crossed.Contains(owner))
                    crossed.Add(owner);
            }

            countries.UnionWith(crossed);
            routes.Add(route with { Crossed = crossed.Count > 0 ? crossed : null, Undiscovered = hidden, TollOwnerId = toll == NoLocation ? null : OwnerOf(toll) });
        }

        var names = new List<string>();
        var indexes = new Dictionary<int, int>();
        int Source(int levySource)
        {
            if (!indexes.TryGetValue(levySource, out var index))
            {
                indexes[levySource] = index = names.Count;
                names.Add(state.LevySourceNames[levySource]);
            }

            return index;
        }

        return new(state.Age ?? throw parse.Error("current_age was missing"), state.StartDate ?? throw parse.Error("start_date was missing"),
            state.GameRules, state.Countries[player].TradeAutomated, [.. markets.Values], trades, routes, names,
            countries.Order().Select(id =>
            {
                var country = state.Countries.GetValueOrDefault(id) ?? throw parse.Error($"Location owner {id} was not in countries.database");
                var sources = country.LevySources.Select(Source).ToList();
                if (Lookup(state.Religions, country.ReligionId) is { } religion)
                    sources.Add(Source(state.LevySource("religions/" + religion)));
                sources.AddRange(country.ReligiousAspects.Select(aspect => Source(state.LevySource("religious_aspects/" + aspect))));
                return new Eu5TradeCountry(id, sources,
                    [.. country.ScaledLevySources.Where(source => !source.Name.StartsWith("static_modifiers/", StringComparison.Ordinal)), .. country.ScaledTradeSources],
                    country.ExportTariffs, country.ImportTariffs, country.CourtLanguage,
                    country.Capital is { } capital && state.LocationMarket.TryGetValue(capital, out var home) ? home : null);
            }).ToArray());
    }

    /// <summary>The save lists pairs of a first location and the distance to the last one.</summary>
    private static bool[] DiscoveredBy(State state, int country, Eu5SnapshotParse parse)
    {
        var ranges = state.Discovered.GetValueOrDefault(country) ?? throw parse.Error($"terra_incognita has no entry for country {country}");
        if (ranges.Count % 2 != 0 || ranges.Any(value => value < 0))
            throw parse.Error($"terra_incognita of country {country} is not a list of ranges");
        var known = new bool[Enumerable.Range(0, ranges.Count / 2).Select(index => ranges[2 * index] + ranges[2 * index + 1] + 1).DefaultIfEmpty().Max()];
        for (var index = 0; index < ranges.Count; index += 2)
            Array.Fill(known, true, ranges[index], ranges[index + 1] + 1);
        return known;
    }

    private sealed record RouteDraft(Eu5TradeRoute Route, int Toll, int[] Path);

    private sealed partial class State
    {
        public string? Age { get; set; }
        public string? StartDate { get; set; }
        public List<string> GameRules { get; } = [];
        public bool HasTradePaths { get; set; }
        public List<(uint Path, Eu5Trade Trade)> Trades { get; } = [];
        public Dictionary<uint, (int From, int To)> TradePaths { get; } = [];
        public List<RouteDraft> Routes { get; } = [];
        public Dictionary<int, List<int>> Discovered { get; } = [];
    }

    private sealed partial class CountryDraft
    {
        public List<string> ReligiousAspects { get; } = [];
        public List<Eu5NamedAmount> ScaledTradeSources { get; } = [];
        public Dictionary<string, double>? ExportTariffs { get; set; }
        public Dictionary<string, double>? ImportTariffs { get; set; }
        public string? CourtLanguage { get; set; }
        public bool TradeAutomated { get; set; }
    }

    private sealed partial class MarketDraft
    {
        public double Food { get; set; }
        public string? Dialect { get; set; }
        public List<Eu5Merchant> Merchants { get; } = [];
        public List<Eu5MarketGood> TradeGoods { get; } = [];
        public List<Eu5EventDemand>? EventDemands { get; set; }
    }
}
