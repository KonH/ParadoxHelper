using System.Globalization;
using System.Text;
using ParadoxHelper.Eu5.Analysis;
using ParadoxHelper.Eu5.Install;
using ParadoxHelper.Eu5.Saves;
using ParadoxHelper.Eu5.Snapshot;
using ParadoxHelper.Eu5.Tests.Install;

namespace ParadoxHelper.Eu5.Tests.Analysis;

/// <summary>A generated save on the map of <see cref="GameInstallFixture"/>: PLR trades from market 0, FOE owns market 1, OTH market 2.</summary>
public sealed class Eu5BestTradesTests : IDisposable
{
    private const int Home = 1, Near = 8, Between = 14, Mid = 26, Far = 33;
    private const int Plr = 1, Foe = 2, Oth = 3;

    private readonly GameInstallFixture fixture = new();
    private readonly Dictionary<int, string> countries = new() { [Plr] = "", [Foe] = "", [Oth] = "" };
    private readonly Dictionary<int, List<string>> goods = new() { [0] = [], [1] = [], [2] = [] };
    private readonly Dictionary<int, string> merchants = new() { [0] = Merchant(10) };
    private readonly Dictionary<int, string> food = [];
    private readonly List<string> routes = [Route(0, 1)];
    private readonly List<string> trades = [];
    private readonly List<string> paths = [];
    private readonly List<string> diplomacy = [];
    private string organizations = "", wars = "", known = "0 40", age = "age_1", rules = "normal", date = "1400.1.1";

    public void Dispose() => fixture.Dispose();

    [Fact]
    public void Routes_are_ranked_by_profit_with_volume_and_capacity()
    {
        Offer("iron", 2, 3, 4);
        Offer("silk", 4, 6, 2);

        var report = Compute();

        Assert.Null(report.NoTrade);
        Assert.Equal(["Silk", "Iron"], report.Routes.Select(route => route.Good));
        var silk = report.Routes[0];
        Assert.Equal(("home_1", "Nearburg", "export", "open", "supply"), (silk.From, silk.To, silk.Direction, silk.Access, silk.LimitedBy));
        Assert.Equal((2, 2, 1, 0.5), (silk.Volume, silk.Available, silk.Capacity, silk.CapacityPerUnit));
        Assert.Equal(3.75, silk.ProfitAtCurrentPrices);
        Assert.Equal(3.75, silk.Profit, 1);
        Assert.Equal(silk.Profit, silk.Gain);
        Assert.Equal(0.25, silk.Breakdown.Maintenance);
        Assert.Null(silk.Replaces);
        Assert.Empty(silk.Risks);
        Assert.Equal(new Eu5TradeCapacity("home_1", 10, 10, 0, 0), Assert.Single(report.Markets));
    }

    [Fact]
    public void Capacity_limits_the_volume_and_distance_beyond_the_range_costs_more()
    {
        merchants[0] = Merchant(2);
        routes[0] = Route(0, 1, "trade_land_cost=140");
        Offer("iron", 2, 4, 10);

        var route = Assert.Single(Compute().Routes);

        // (5 * 140 - 300) / 800 = 0.5 extra.
        Assert.Equal((1.5, 2, 1.33, "capacity"), (route.CapacityPerUnit, route.Capacity, route.Volume, route.LimitedBy));
        Assert.Equal(2.17, route.ProfitAtCurrentPrices);
    }

    [Fact]
    public void Volume_stops_where_the_price_effect_eats_the_margin()
    {
        merchants[0] = Merchant(100);
        goods[0].Add("iron={ price=2 supplied={ Production=20 } demanded={ Pops=10 } possible=10 allowed_export_amount=10 }");
        goods[1].Add("iron={ price=3 supplied={ Production=5 } demanded={ Pops=10 } }");

        var route = Assert.Single(Compute().Routes);

        Assert.Equal("diminishingReturns", route.LimitedBy);
        Assert.InRange(route.Volume, 0.5, 9);
        Assert.True(route.BuyPrice.After > 2 && route.SellPrice.After < 3 && route.Profit < route.ProfitAtCurrentPrices);
        Assert.Equal(route.Gain, route.Volumes.Max(volume => volume.Gain));
        // Target price before and after: ((D+1) + 0.1 (S+1)) / ((S+1) + 0.1 (D+1)).
        static double Target(double s, double d) => (d + 1 + 0.1 * (s + 1)) / (s + 1 + 0.1 * (d + 1));
        Assert.Equal(2 * Target(20, 10 + 0.75 * route.Volume) / Target(20, 10), route.BuyPrice.After, 0.02);
        Assert.Equal(3 * Target(5 + 0.75 * route.Volume, 10) / Target(5, 10), route.SellPrice.After, 0.02);
    }

    [Fact]
    public void Full_capacity_is_taken_from_the_weakest_trades_and_their_profit_is_deducted()
    {
        merchants[0] = Merchant(4, 3);
        routes.Add(Route(0, 2));
        Offer("silk", 4, 6, 6);
        Offer("wheat", 1, 4, 0, to: 2);
        Offer("iron", 2, 3, 0, to: 2);
        trades.Add(Trade(0, 0, 2, "wheat", 1));
        trades.Add(Trade(0, 0, 2, "iron", 2));
        trades.Add(Trade(0, 0, 2, "wheat", 1, moved: 0, used: 0));

        var report = Compute();

        var route = Assert.Single(report.Routes);
        Assert.Equal((6, 3), (route.Volume, route.Capacity));
        Assert.Equal(11.25, route.ProfitAtCurrentPrices);
        Assert.Equal(new Eu5ExistingTrade("Iron", "home_1", "Midtown", 2, 1.5), Assert.Single(route.Replaces!.Trades));
        Assert.Equal(1.5, route.Replaces.ProfitGivenUp);
        Assert.Equal(route.Profit - 1.5, route.Gain, 0.02);
        Assert.Equal((3, 4.25), (report.Current!.Trades, report.Current.EstimatedProfit));
        Assert.Equal(1, report.Current.CapacityCheck);
    }

    [Fact]
    public void Better_current_trades_are_kept_and_losing_ones_add_no_gain()
    {
        merchants[0] = Merchant(2, 2);
        routes.Add(Route(0, 2));
        Offer("iron", 2, 3, 5);
        Offer("silk", 4, 8, 0, to: 2);
        trades.Add(Trade(0, 0, 2, "silk", 2, moved: 4));

        var report = Compute();
        Assert.Empty(report.Routes);
        Assert.Contains("already use the capacity", report.NoTrade);

        goods[2][0] = Stock("silk", 3.9, 0);
        report = Compute();
        var route = Assert.Single(report.Routes);
        Assert.Equal(-0.9, Assert.Single(report.Current!.Losing).Profit);
        Assert.Equal((0, -0.9), (route.Replaces!.ProfitGivenUp, route.Replaces.Trades[0].Profit));
        Assert.Equal(route.Profit, route.Gain);
    }

    [Fact]
    public void Harm_to_own_trades_of_the_same_good_lowers_the_gain()
    {
        routes.Add(Route(0, 2));
        goods[0].Add("iron={ price=2 supplied={ Production=40 } demanded={ Pops=20 Trade=10 } possible=20 allowed_export_amount=10 }");
        goods[1].Add(Stock("iron", 4, 0));
        goods[2].Add(Stock("iron", 4, 0));
        trades.Add(Trade(0, 0, 2, "iron", 10));
        merchants[0] = Merchant(100, 10);

        var route = Assert.Single(Compute().Routes);

        Assert.True(route.EffectOnOwnTrades < -0.5);
        Assert.Equal(route.Profit + route.EffectOnOwnTrades, route.Gain, 0.02);

        // Selling where the player buys would help that trade; such help is not counted.
        trades.Clear();
        routes[1] = Route(1, 2);
        trades.Add(Trade(1, 1, 2, "iron", 10));
        merchants[1] = Merchant(10, 10);
        goods[2][0] = Stock("iron", 6, 0);
        goods[1][0] = "iron={ price=4 supplied={ Production=40 } demanded={ Pops=30 Trade=10 } }";
        route = Compute().Routes.Single(option => option.To == "Nearburg");
        Assert.Equal((0, route.Profit), (route.EffectOnOwnTrades, route.Gain));
    }

    [Fact]
    public void Modifiers_tolls_and_tariffs_change_the_profit()
    {
        routes[0] = Route(1, 0, toll: Far);
        countries[Plr] = "researched_advances={ merchant_advance=yes } court_language=latin monthly_trade_balance=1.5";
        countries[Foe] = "goods_export_tariffs={ iron=0.25 }";
        Offer("iron", 2, 4, 2, from: 1, to: 0);

        var report = Compute();

        var route = Assert.Single(report.Routes);
        Assert.Equal("import", route.Direction);
        // Buy 4 - 20%, margin 4.8 - 0.5 maintenance, toll 10% of that, margin + 10%, tariff 25% of 4.
        Assert.Equal(3.2, route.Breakdown.Buy, 0.02);
        Assert.Equal(8.48, route.Breakdown.Sell, 0.02);
        Assert.Equal(0.43, route.Breakdown.Toll, 0.02);
        Assert.Equal(1, route.Breakdown.Tariff, 0.02);
        Assert.Equal(3.35, route.ProfitAtCurrentPrices);
        Assert.Equal(1.5, report.Current!.CrownIncome);

        diplomacy.Add(Link("scripted_oneway", Oth, Plr, "sound_toll_exemption"));
        diplomacy.Add(Link("scripted_oneway", Foe, Plr, "tariff_exemption"));
        route = Assert.Single(Compute().Routes);
        Assert.Equal((0, 0), (route.Breakdown.Toll, route.Breakdown.Tariff));

        diplomacy[1] = Link("dependency", Foe, Plr, "dominion");
        Assert.Equal(0, Assert.Single(Compute().Routes).Breakdown.Tariff);
    }

    [Theory]
    [InlineData("age_2", "normal", "", 3.75)]
    [InlineData("age_1", "easy", "", 5.5)]
    [InlineData("age_1", "easy_ai", "", 3.5)]
    [InlineData("age_1", "normal", "marked_policy", 3.5)]
    [InlineData("age_1", "normal", "marked_policy+mark", 5.5)]
    [InlineData("age_1", "normal", "scaled_policy", 3.5)]
    public void Modifiers_apply_only_when_their_condition_holds(string currentAge, string rule, string policy, double profit)
    {
        (age, rules) = (currentAge, rule);
        if (policy.Length > 0)
            countries[Plr] = Law(policy.Split('+')[0]) + (policy.Contains('+') ? " variables={ data={ { flag=mark data={ type=boolean identity=1 } } } }" : "");
        Offer("iron", 2, 4, 2);

        var report = Compute();

        Assert.Equal(profit, Assert.Single(report.Routes).ProfitAtCurrentPrices);
        Assert.Equal(policy == "scaled_policy", report.Model!.NotModeled.Count == 1);
    }

    [Fact]
    public void Closed_routes_are_excluded()
    {
        Offer("iron", 2, 4, 2);
        Offer("silk", 4, 6, 2);
        Offer("slaves_goods", 3, 9, 2);

        countries[Plr] = Law("quota_policy");
        countries[Foe] = "religious_aspects={ sober }";
        var report = Compute();
        Assert.Empty(report.Routes);
        Assert.Equal(new Dictionary<string, int> { ["exportBan"] = 1, ["importBan"] = 1 }, report.Excluded);
        Assert.Contains("No reachable market", report.NoTrade);

        countries[Plr] = countries[Foe] = "";
        diplomacy.Add(Link("scripted_oneway", Plr, Foe, "embargo_nation"));
        Assert.Equal(2, Compute().Routes.Count);
        diplomacy[0] = Link("scripted_oneway", Foe, Plr, "embargo_nation");
        Assert.Equal(2, Compute().Excluded["embargo"]);
        diplomacy.Clear();

        organizations = $"1={{ type=coalition target={Plr} all_members={{ {Foe} }} }}";
        Assert.Equal(2, Compute().Excluded["embargo"]);
        organizations = "";

        countries[Foe] = Law("closed_policy");
        Assert.Equal(2, Compute().Excluded["isolation"]);
        diplomacy.Add(Link("scripted_oneway", Foe, Plr, "trade_rights"));
        Assert.Equal(2, Compute().Routes.Count);
        diplomacy.Clear();

        countries[Foe] = "";
        organizations = $"1={{ type=union leader={Oth} all_members={{ {Foe} {Oth} }} implemented_laws={{ trade_law={{ date=1390.1.1 object=leader_policy }} }} }}";
        Assert.Equal(2, Compute().Routes.Count);
        organizations = organizations.Replace($"leader={Oth}", $"leader={Foe}");
        Assert.Equal(2, Compute().Excluded["isolation"]);
        organizations = "";

        known = "0 6 9 30";
        Assert.Equal(2, Compute().Excluded["undiscovered"]);
    }

    [Fact]
    public void Doubtful_routes_are_marked_unverified()
    {
        routes.Add(Route(0, 2));
        Offer("iron", 2, 6, 2);
        goods[2].Add(Stock("iron", 3, 0));
        wars = $"1={{ war_name=\"War\" all={{ {Participant(Plr, "Attacker")} {Participant(Foe, "Defender")} }} }}";

        var report = Compute();

        Assert.Equal(("Midtown", "open"), (Assert.Single(report.Routes).To, report.Routes[0].Access));
        var doubtful = Assert.Single(report.UnverifiedRoutes);
        Assert.Equal(("Nearburg", "unverified"), (doubtful.To, doubtful.Access));
        Assert.Contains("Foeland, an enemy", Assert.Single(doubtful.Unverified));

        wars = "";
        routes[0] = Route(0, 1, through: Far);
        diplomacy.Add(Link("scripted_oneway", Oth, Plr, "embargo_nation"));
        Assert.Contains("usual path crosses OTH", Assert.Single(Assert.Single(Compute().UnverifiedRoutes).Unverified));
        diplomacy.Clear();

        routes[0] = Route(0, 1, through: Between);
        known = "0 10 20 20";
        Assert.Contains("undiscovered", Assert.Single(Assert.Single(Compute().UnverifiedRoutes).Unverified));
    }

    [Fact]
    public void Food_exports_without_food_are_unverified_and_risks_are_named()
    {
        food[0] = "";
        goods[0].Add(Stock("wheat", 1, 2));
        goods[1].Add("wheat={ price=2 supplied={ Production=100000 } demanded={ Temporary=60000 Pops=40000 } }");
        countries[Foe] = "goods_import_tariffs={ wheat=0.1 }";

        var report = Compute();

        Assert.Empty(report.Routes);
        Assert.Null(report.NoTrade);
        var route = Assert.Single(report.UnverifiedRoutes);
        Assert.Contains("no food in stock", Assert.Single(route.Unverified));
        Assert.Contains(route.Risks, risk => risk.StartsWith("60% of the demand", StringComparison.Ordinal));
        Assert.Contains(route.Risks, risk => risk.Contains("import tariff of 10%"));

        merchants[0] = Merchant(100);
        Offer("iron", 2, 4, 80);
        Assert.Contains("more than 50 capacity", Assert.Single(Assert.Single(Compute().Routes).Risks));
    }

    [Fact]
    public void A_country_without_capacity_gets_a_clear_answer()
    {
        merchants.Clear();
        date = "1337.4.1";
        countries[Plr] = "automated_systems={ Trade }";

        var report = Compute();

        Assert.Contains("no trade capacity", report.NoTrade);
        Assert.Null(report.Current!.CrownIncome);
        Assert.Contains(report.Warnings, warning => warning.Contains("just started"));
        Assert.Contains(report.Warnings, warning => warning.Contains("automated"));
    }

    [Fact]
    public void Missing_or_unknown_data_is_reported()
    {
        var (snapshot, world) = new Eu5SnapshotExtractor().ExtractAll(new StringReader(fixture.SaveText));
        Assert.Null(world.Trade);
        Assert.Contains("no data on trade routes", Eu5BestTrades.Compute(new(new(new Eu5SaveInfo("a.eu5", default, false), snapshot), world), fixture.Files).NoTrade);

        age = "age_9";
        Assert.Contains("age_9", Assert.Throws<Eu5InstallException>(() => Compute()).Message);
        Assert.Contains("terra_incognita", Assert.ThrowsAny<Exception>(() => Compute(save => save.Replace($"{{ {Plr}={{ 0 40 }} }}", "{ }"))).Message);
    }

    private void Offer(string good, double buy, double sell, double available, int from = 0, int to = 1)
    {
        goods[from].Add(Stock(good, buy, available));
        goods[to].Add(Stock(good, sell, 0));
    }

    /// <summary>A market so deep that prices hardly move.</summary>
    private static string Stock(string good, double price, double available) => string.Create(CultureInfo.InvariantCulture,
        $"{good}={{ price={price} supplied={{ Production=100000 }} demanded={{ Pops=100000 }} possible={available} allowed_export_amount={available} }}");

    private static string Merchant(double capacity, double used = 0) => string.Create(CultureInfo.InvariantCulture, $"merchant={{ country={Plr} power=5 capacity={capacity} used={used} }}");

    private static int Center(int market) => market switch { 0 => Home, 1 => Near, _ => Mid };

    private static string Route(int from, int to, string costs = "", int toll = 65535, int? through = null) =>
        $"{{ from={from} to={to} {costs} sound_toll={toll} path={{ {Center(from)} {through} {Center(to)} }} cost=1 }}";

    private string Trade(int capacity, int from, int to, string good, double size, double? moved = null, double? used = null)
    {
        var id = 3_000_000_000L + trades.Count;
        paths.Add($"{id}={{ from={from} to={to} }}");
        return string.Create(CultureInfo.InvariantCulture, $"{id}={{ trade_owner={Plr} capacity={capacity} size={size} effect={moved ?? size} cached={used ?? size} which={good} happened=yes trade_path={id} }}");
    }

    private static string Law(string policy) => $"government={{ implemented_laws={{ trade_law={{ object={policy} }} }} }}";

    private static string Link(string kind, int first, int second, string type) =>
        $"{kind}={{ first={first} second={second} named_targets={{ {{ flag=type target={{ type=type object={type} }} }} }} }}\n";

    private static string Participant(int country, string side) => $"{{ country={country} status=Active all_history={{ {{ request={{ side={side} }} }} }} }}";

    private Eu5TradeReport Compute(Func<string, string>? change = null)
    {
        var save = new StringBuilder("SAV0\nmetadata={\n");
        save.Append($"date={date} version=\"1.4.10\" code_version_info={{ game_code_info={{ code_hash_long=\"{GameInstallFixture.CodeHash}\" }} }}\n");
        save.Append($"compatibility={{ locations={{ {string.Join(' ', fixture.Files.GetMap(fixture.Install).LocationNames)} }} }} }}\n");
        save.Append($"current_age={age}\nstart_date=1337.4.1\ngame_rules={{ setting={{ {rules} }} }}\n");
        save.Append($"countries={{ tags={{ 1=PLR 2=FOE 3=OTH }} database={{\n1={{ country_name=\"PLR\" capital={Home} {countries[Plr]} }}\n");
        save.Append($"2={{ country_name=\"FOE\" {countries[Foe]} }}\n3={{ country_name=\"OTH\" {countries[Oth]} }}\n}} }}\nmarket_manager={{ database={{\n");
        foreach (var (market, list) in goods)
            save.Append($"{market}={{ center={Center(market)} color=rgb {{ 1 2 3 }} {food.GetValueOrDefault(market, "food=100")} dialect=latin {merchants.GetValueOrDefault(market)} goods={{ {string.Join(' ', list)} }} }}\n");
        save.Append($"}} }}\ntrade_manager={{ database={{ {string.Join(' ', trades)} }} }}\n");
        save.Append($"trade_path_manager={{ database={{ {string.Join(' ', paths)} }} market_pair_costs={{ {string.Join(' ', routes)} {{ from=0 to=99 }} }} }}\n");
        save.Append($"terra_incognita={{ countries={{ {Plr}={{ {known} }} }} }}\ndiplomacy_manager={{ {string.Join("", diplomacy)} }}\n");
        save.Append($"international_organization_manager={{ database={{ {organizations} }} }}\nwar_manager={{ database={{ {wars} }} }}\n");
        save.Append($"locations={{ locations={{ {Home}={{ owner={Plr} market=0 }} {Near}={{ owner={Foe} }} {Mid}={{ owner={Oth} }} {Far}={{ owner={Oth} }} }} }}\n");
        save.Append($"played_country={{ country={Plr} }}\n");
        var (snapshot, world) = new Eu5SnapshotExtractor().ExtractAll(new StringReader((change ?? (text => text))(save.ToString())));
        return Eu5BestTrades.Compute(new(new(new Eu5SaveInfo("test.eu5", default, false), snapshot), world), fixture.Files);
    }
}
