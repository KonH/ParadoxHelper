using System.Globalization;
using System.Text;
using ParadoxHelper.Eu5.Analysis;
using ParadoxHelper.Eu5.Install;
using ParadoxHelper.Eu5.Saves;
using ParadoxHelper.Eu5.Snapshot;
using ParadoxHelper.Eu5.Tests.Install;

namespace ParadoxHelper.Eu5.Tests.Analysis;

/// <summary>A generated save on the map of <see cref="GameInstallFixture"/>: PLR produces in market 0 and can export to market 1.</summary>
public sealed class Eu5BestExportProductionTests : IDisposable
{
    private const int Home = 1, Near = 8, Far = 14;
    private const int Plr = 1, Foe = 2;

    private readonly GameInstallFixture fixture = new();
    private readonly List<string> homeGoods = [];
    private readonly List<string> nearGoods = [];
    private readonly List<string> farGoods = [];
    private string buildings = "";
    private string advances = "tools_advance=yes silk_advance=yes";
    private string rank = "town";
    private double unemployed = 1;
    private double capacity = 10;
    private double farCapacity;
    private bool route = true;
    private string date = "1400.1.1";
    public void Dispose() => fixture.Dispose();

    [Fact]
    public void Builds_the_export_good_with_the_largest_gain_from_own_production()
    {
        StockHome();
        OfferExport("tools", 2, 6);
        OfferExport("silk", 4, 5);

        var option = Assert.Single(Compute().Options);

        Assert.Equal(("Tools", "tools_guild", "home_1", "build", 1, "iron_tools"), (option.Good, option.Building, option.Location, option.Action, option.Levels, option.Method));
        Assert.Equal(1.01, option.Output, 2);
        Assert.Equal("Nearburg", option.Export.To);
        Assert.True(option.Gain > 0 && option.Export.Volume + 1e-6 >= option.Output);
        Assert.Equal("Iron", Assert.Single(option.Inputs).Good);
        Assert.True(option.Inputs[0].OwnAvailable >= option.Inputs[0].Amount);
        Assert.Empty(option.Unverified);
    }

    [Fact]
    public void Ranks_by_gain_when_another_good_has_the_larger_output()
    {
        advances += " silk_guild_advance=yes";
        unemployed = 2;
        StockHome();
        OfferExport("tools", 2, 6);
        OfferExport("silk", 0.2, 0.3);

        var options = Compute().Options;

        Assert.Equal("Tools", options[0].Good);
        Assert.Contains(options, option => option.Good == "Silk" && option.Output > options[0].Output);
        Assert.True(options[0].Gain > options.Single(option => option.Good == "Silk").Gain);
    }

    [Fact]
    public void An_export_that_cannot_take_the_new_output_does_not_qualify()
    {
        StockHome();
        OfferExport("tools", 2, 6);
        capacity = 0.5;

        var report = Compute();

        Assert.Empty(report.Options);
        Assert.NotNull(report.NoProduction);
    }

    [Fact]
    public void Imports_do_not_count_as_own_resources()
    {
        homeGoods.Add(Good("iron", 2, 0, 0, trade: 20));
        homeGoods.Add(Good("tools", 2, 0, 0));
        OfferExport("tools", 2, 6);

        var report = Compute();

        Assert.Empty(report.Options);
        Assert.Contains("own-market resources", report.NoProduction);
    }

    [Fact]
    public void A_local_sale_without_an_export_route_does_not_qualify()
    {
        StockHome();
        homeGoods[homeGoods.FindIndex(item => item.StartsWith("tools=", StringComparison.Ordinal))] = Good("tools", 6, 0, 0);
        route = false;

        var report = Compute();

        Assert.Empty(report.Options);
        Assert.NotNull(report.NoProduction);
    }

    [Fact]
    public void Locked_buildings_and_failed_location_requirements_are_left_out()
    {
        StockHome();
        OfferExport("tools", 2, 6);
        OfferExport("silk", 4, 8);
        rank = "rural_settlement";
        unemployed = 2;

        Assert.DoesNotContain(Compute().Options, option => option.Building is "locked_guild" or "silk_mill" or "tools_guild");
    }

    [Fact]
    public void Changing_the_method_uses_every_level_of_the_building()
    {
        StockHome();
        homeGoods[homeGoods.FindIndex(item => item.StartsWith("stone=", StringComparison.Ordinal))] = Good("stone", 1, 10, 0);
        OfferExport("tools", 2, 6);
        buildings = "1={ type=tools_guild level=2 employed=0.2 location=1 owner=1 stone_tools={ input=1 } }";

        var option = Assert.Single(Compute().Options, item => item.Action == "changeMethod");

        Assert.Equal((2, "iron_tools"), (option.Levels, option.Method));
        Assert.True(option.Output > 0.3);
    }

    [Fact]
    public void An_upgrade_keeps_the_saved_method_input_share()
    {
        StockHome();
        OfferExport("tools", 2, 6);
        buildings = "1={ type=tools_guild level=1 employed=0.1 location=1 owner=1 iron_tools={ input=0.5 } }";

        var option = Assert.Single(Compute().Options, item => item.Action == "upgrade");

        Assert.InRange(option.Output, 0.50, 0.54);
    }

    [Fact]
    public void A_short_best_export_does_not_hide_a_route_that_takes_the_full_output()
    {
        StockHome();
        OfferExport("tools", 2, 6);
        farGoods.Add(Good("tools", 20, 0, 0));
        farCapacity = 0.15;
        capacity = 1.2;

        var option = Assert.Single(Compute().Options);

        Assert.Equal("Nearburg", option.Export.To);
        Assert.True(option.Export.Volume + 1e-6 >= option.Output);
    }

    [Fact]
    public void An_upgrade_needs_spare_own_inputs_and_workers()
    {
        StockHome();
        OfferExport("tools", 2, 6);
        buildings = "1={ type=tools_guild level=1 employed=0.1 location=1 owner=1 iron_tools={ input=1 } }";
        unemployed = 0;

        Assert.DoesNotContain(Compute().Options, option => option.Action is "build" or "upgrade");
    }

    [Fact]
    public void A_verified_option_stays_when_an_unverified_option_of_the_same_good_gains_more()
    {
        advances += " capped_advance=yes";
        unemployed = 2;
        StockHome();
        OfferExport("tools", 2, 6);

        var report = Compute();

        var open = Assert.Single(report.Options);
        Assert.Equal("tools_guild", open.Building);
        Assert.Empty(open.Unverified);
        var doubtful = Assert.Single(report.UnverifiedOptions);
        Assert.Equal("capped_guild", doubtful.Building);
        Assert.True(doubtful.Gain > open.Gain);
    }

    [Fact]
    public void Export_impact_on_demand_changes_the_source_price_after_production()
    {
        homeGoods.Add(Shallow("iron", 2, 10, 1));
        homeGoods.Add(Shallow("tools", 2, 1, 0, tradeDemand: 0.5));
        homeGoods.Add(Shallow("stone", 1, 0, 0));
        nearGoods.Add(Shallow("tools", 6, 0, 10));
        var before = Assert.Single(Compute().Options).Export.BuyPriceNow;

        var path = Path.Combine(fixture.Install.Root, "game", "in_game", "common", "auto_modifiers", "country.txt");
        File.WriteAllText(path, File.ReadAllText(path).Replace("trade_range = 300", "trade_range = 300 export_impact_on_demand = 1", StringComparison.Ordinal));
        var after = Assert.Single(Compute().Options).Export.BuyPriceNow;

        Assert.NotEqual(before, after);
    }

    [Fact]
    public void Extra_production_lowers_the_source_price_before_the_export()
    {
        homeGoods.Add(Shallow("iron", 2, 10, 1));
        homeGoods.Add(Shallow("tools", 2, 0, 0));
        homeGoods.Add(Shallow("stone", 1, 0, 0));
        nearGoods.Add(Shallow("tools", 6, 0, 10));

        var option = Assert.Single(Compute().Options);

        Assert.True(option.Export.BuyPriceNow < 2, $"buyPriceNow {option.Export.BuyPriceNow} stayed at the saved price");
        Assert.True(option.Export.BuyPriceAfter < 2, $"buyPriceAfter {option.Export.BuyPriceAfter} rose above the saved price");
        Assert.True(option.ProductionProfit < option.Output * option.Export.BuyPriceAfter);
        Assert.Equal(option.Gain, option.ProductionProfit + option.Export.Gain, 2);
    }

    [Fact]
    public void Missing_trade_or_building_data_gets_a_clear_answer()
    {
        var (snapshot, world) = new Eu5SnapshotExtractor().ExtractAll(new StringReader(fixture.SaveText));
        Assert.Contains("no data on trade routes", Eu5BestExportProduction.Compute(new(new(new Eu5SaveInfo("a.eu5", default, false), snapshot), world), fixture.Files).NoProduction);
    }

    private void StockHome()
    {
        homeGoods.Add(Good("iron", 2, 10, 1));
        homeGoods.Add(Good("tools", 2, 0, 0));
        homeGoods.Add(Good("stone", 1, 0, 0, trade: 8));
    }

    private void OfferExport(string good, double buy, double sell)
    {
        if (homeGoods.All(item => !item.StartsWith(good + "=", StringComparison.Ordinal)))
            homeGoods.Add(Good(good, buy, 0, 0));
        nearGoods.Add(Good(good, sell, 0, 0));
    }

    private static string Good(string good, double price, double production, double demand, double trade = 0) =>
        string.Create(CultureInfo.InvariantCulture,
            $"{good}={{ price={price} supplied={{ Production={production + 100000} Trade={trade} }} demanded={{ Pops={demand + 100000} }} possible={Math.Max(0, production + trade - demand)} allowed_export_amount={Math.Max(0, production + trade - demand)} }}");

    private static string Shallow(string good, double price, double production, double demand, double trade = 0, double tradeDemand = 0) =>
        string.Create(CultureInfo.InvariantCulture,
            $"{good}={{ price={price} supplied={{ Production={production} Trade={trade} }} demanded={{ Pops={demand} Trade={tradeDemand} }} possible={Math.Max(0, production + trade - demand - tradeDemand)} allowed_export_amount={Math.Max(0, production + trade - demand - tradeDemand)} }}");

    private Eu5ProductionReport Compute()
    {
        var save = new StringBuilder("SAV0\nmetadata={\n");
        save.Append($"date={date} version=\"1.4.10\" code_version_info={{ game_code_info={{ code_hash_long=\"{GameInstallFixture.CodeHash}\" }} }}\n");
        save.Append($"compatibility={{ locations={{ {string.Join(' ', fixture.Files.GetMap(fixture.Install).LocationNames)} }} }} }}\n");
        save.Append("current_age=age_1\nstart_date=1337.4.1\n");
        save.Append($"countries={{ tags={{ 1=PLR 2=FOE }} database={{\n1={{ country_name=\"PLR\" capital={Home} researched_advances={{ {advances} }} }}\n2={{ country_name=\"FOE\" }}\n}} }}\n");
        save.Append($"market_manager={{ database={{\n0={{ center={Home} food=100 merchant={{ country={Plr} power=5 capacity={capacity} used=0 }} goods={{ {string.Join(' ', homeGoods)} }} }}\n");
        save.Append($"1={{ center={Near} food=100 goods={{ {string.Join(' ', nearGoods)} }} }}\n");
        if (farGoods.Count > 0)
            save.Append($"2={{ center={Far} food=100 merchant={{ country={Plr} power=5 capacity={farCapacity.ToString(CultureInfo.InvariantCulture)} used=0 }} goods={{ {string.Join(' ', farGoods)} }} }}\n");
        save.Append("} }\n");
        save.Append("trade_manager={ database={ } }\n");
        save.Append(route
            ? $"trade_path_manager={{ database={{ }} market_pair_costs={{ {{ from=0 to=1 path={{ {Home} {Near} }} cost=1 }}{(farGoods.Count > 0 ? $" {{ from=0 to=2 path={{ {Home} {Far} }} cost=1 trade_land_cost=140 }}" : "")} }} }}\n"
            : "trade_path_manager={ database={ } market_pair_costs={ } }\n");
        save.Append($"terra_incognita={{ countries={{ {Plr}={{ 0 40 }} }} }}\n");
        save.Append($"locations={{ locations={{ {Home}={{ owner={Plr} market=0 rank={rank} development=10 market_access=1 raw_material=iron population={{ pop_stats={{ burghers={{ unemployed={unemployed.ToString(CultureInfo.InvariantCulture)} population_ratio=1 }} peasants={{ unemployed=2 population_ratio=2 }} }} }} }} {Near}={{ owner={Foe} market=1 rank=town }}{(farGoods.Count > 0 ? $" {Far}={{ owner={Foe} market=2 rank=town }}" : "")} }} }}\n");
        if (buildings.Length > 0)
            save.Append($"building_manager={{ database={{ {buildings} }} }}\n");
        save.Append($"played_country={{ country={Plr} }}\n");
        var (snapshot, world) = new Eu5SnapshotExtractor().ExtractAll(new StringReader(save.ToString()));
        return Eu5BestExportProduction.Compute(new(new(new Eu5SaveInfo("test.eu5", default, false), snapshot), world), fixture.Files);
    }
}
