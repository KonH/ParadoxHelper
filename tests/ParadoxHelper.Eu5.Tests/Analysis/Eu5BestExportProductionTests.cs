using System.Globalization;
using System.Text;
using ParadoxHelper.Eu5.Analysis;
using ParadoxHelper.Eu5.Install;
using ParadoxHelper.Eu5.Saves;
using ParadoxHelper.Eu5.Snapshot;
using ParadoxHelper.Eu5.Tests.Install;

namespace ParadoxHelper.Eu5.Tests.Analysis;

public sealed class Eu5BestExportProductionTests : ProductionSaveTests
{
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

    [Fact]
    public void Current_trades_are_valued_at_the_saved_prices_not_at_the_prices_after_production()
    {
        homeGoods.Add(Shallow("iron", 2, 10, 1));
        homeGoods.Add(Shallow("tools", 2, 0, 0));
        homeGoods.Add(Shallow("stone", 1, 0, 0));
        nearGoods.Add(Shallow("iron", 2.4, 0, 10));
        nearGoods.Add(Shallow("tools", 6, 0, 10));
        trades.Add((0, 0, 1, "iron", 2));
        (capacity, used) = (2, 2);
        var saved = Eu5BestTrades.Compute(World(), fixture.Files).Current!.EstimatedProfit;

        var replaced = Assert.Single(Compute().Options).Export.Replaces!;

        Assert.Equal(saved * replaced.Capacity / 2, Assert.Single(replaced.Trades).Profit, 0.02);
    }

    [Fact]
    public void New_production_lowers_the_gain_when_own_trades_bring_the_same_good()
    {
        homeGoods.Add(Shallow("iron", 2, 10, 1));
        homeGoods.Add(Shallow("tools", 2, 10, 10));
        homeGoods.Add(Shallow("stone", 1, 0, 0));
        nearGoods.Add(Shallow("tools", 6, 0, 10));
        farGoods.Add(Shallow("tools", 1, 20, 0));
        var alone = Assert.Single(Compute().Options).Export.Gain;
        trades.Add((0, 2, 0, "tools", 3));
        used = 3;

        Assert.True(Assert.Single(Compute().Options).Export.Gain < alone);
    }

    private Eu5ProductionReport Compute() => Eu5BestExportProduction.Compute(World(), fixture.Files);
}
