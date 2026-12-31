using ParadoxHelper.Eu5.Analysis;

namespace ParadoxHelper.Eu5.Tests.Analysis;

public sealed class Eu5BestImportProductionTests : ProductionSaveTests
{
    public Eu5BestImportProductionTests() => importRoute = true;

    [Fact]
    public void A_missing_input_is_imported_and_the_output_exported()
    {
        Markets();

        var option = Assert.Single(Compute().Options);

        Assert.Equal(("Tools", "tools_guild", "home_1", "build", "iron_tools"), (option.Good, option.Building, option.Location, option.Action, option.Method));
        var input = Assert.Single(option.Inputs);
        Assert.Equal(("Iron", "imported", 0d), (input.Good, input.Source, input.OwnAvailable));
        Assert.Equal((option.Market, input.Amount), (input.Import!.To, input.Import.Volume));
        Assert.Equal("Nearburg", option.Export.To);
        Assert.InRange(option.ImportAloneGain, 0.2, 0.3);
        Assert.InRange(option.Gain, 3.9, 4.2);
        Assert.Equal(option.Gain, option.ProductionProfit + input.Import.Gain + option.Export.Gain, 2);
        Assert.Equal(option.Gain, option.ImportAloneGain + option.BuildingGain, 2);
        Assert.Equal(option.Capacity, input.Import.Capacity + option.Export.Capacity, 2);
        Assert.Empty(option.Unverified);
    }

    [Fact]
    public void Inputs_covered_by_own_production_belong_to_the_own_resources_scenario()
    {
        Markets(ownIron: 5);

        var report = Compute();

        Assert.Empty(report.Options);
        Assert.Empty(report.UnverifiedOptions);
        Assert.Contains("new import", report.NoProduction);
        Assert.Single(Eu5BestExportProduction.Compute(World(), fixture.Files).Options);
    }

    [Theory]
    [InlineData(0.4, 0.6)]
    [InlineData(0.98, 0.1)]
    public void Own_production_covers_a_part_and_the_import_is_at_least_the_smallest_trade(double ownIron, double volume)
    {
        Markets(ownIron);

        var input = Assert.Single(Assert.Single(Compute().Options).Inputs);

        Assert.Equal(("partlyImported", ownIron, volume), (input.Source, input.OwnAvailable, input.Import!.Volume));
    }

    [Fact]
    public void The_building_pays_the_price_after_the_import()
    {
        homeGoods.Add(Shallow("iron", 2, 0, 0));
        homeGoods.Add(Shallow("tools", 2, 0, 0));
        nearGoods.Add(Shallow("tools", 6, 0, 10));
        farGoods.Add(Shallow("iron", 1, 20, 0));

        var option = Assert.Single(Compute().Options);
        var import = Assert.Single(option.Inputs).Import!;

        Assert.True(import.SellPriceAfter < import.SellPriceNow);
        Assert.Equal(option.Output * option.Export.BuyPriceAfter - import.SellPriceAfter, option.ProductionProfit, 0.03);
    }

    [Fact]
    public void Without_a_source_with_available_goods_there_is_no_option()
    {
        Markets();
        farGoods[0] = Good("iron", 1.5, 0, 0);

        var report = Compute();

        Assert.Empty(report.Options);
        Assert.Contains("new import", report.NoProduction);
    }

    [Fact]
    public void A_local_sale_without_an_export_route_does_not_qualify()
    {
        Markets();
        homeGoods[1] = Good("tools", 6, 0, 0);
        route = false;

        var report = Compute();

        Assert.Empty(report.Options);
        Assert.Empty(report.UnverifiedOptions);
    }

    [Fact]
    public void Without_trade_capacity_the_reason_says_so()
    {
        Markets();
        capacity = 0;

        Assert.Contains("no trade capacity", Compute().NoProduction);
    }

    [Fact]
    public void The_import_and_the_export_share_the_trade_capacity()
    {
        Markets();
        capacity = 1.5;
        Assert.Empty(Compute().Options);

        capacity = 2.5;
        Assert.Single(Compute().Options);
    }

    [Fact]
    public void One_current_trade_is_given_up_only_once()
    {
        Markets();
        homeGoods.Add(Good("stone", 1, 0, 0, trade: 8));
        nearGoods.Add(Good("stone", 1.4, 0, 0));
        trades.Add((0, 0, 1, "stone", 1.5));
        (capacity, used) = (1.5, 1.5);
        Assert.Empty(Compute().Options);

        trades[0] = (0, 0, 1, "stone", 3);
        (capacity, used) = (3, 3);
        var option = Assert.Single(Compute().Options);

        var quotes = new[] { option.Inputs[0].Import!, option.Export };
        Assert.Equal(option.Capacity, quotes.Sum(quote => quote.Replaces!.Capacity), 2);
    }

    [Fact]
    public void A_trade_that_already_brings_the_input_is_not_given_up()
    {
        Markets();
        nearGoods.Add(Good("iron", 1, 100, 0));
        nearGoods.Add(Good("stone", 1, 100, 0));
        homeGoods.Add(Good("stone", 1.4, 0, 0));
        trades.Add((0, 1, 0, "iron", 3));
        (capacity, used) = (3, 3);
        Assert.Empty(Compute().Options);

        trades[0] = (0, 1, 0, "stone", 3);
        Assert.Single(Compute().Options);
    }

    [Fact]
    public void The_export_is_routed_first_when_the_import_would_take_its_capacity()
    {
        Markets();
        (capacity, farCapacity) = (1.5, 1.5);

        var option = Assert.Single(Compute().Options);

        Assert.Equal(option.Market, option.Export.CapacityMarket);
        Assert.Equal(option.Inputs[0].Import!.From, option.Inputs[0].Import!.CapacityMarket);
    }

    [Fact]
    public void An_import_that_may_be_closed_makes_the_option_unverified()
    {
        Markets();
        farOwner = Oth;
        wars = $"1={{ war_name=\"War\" all={{ {{ country={Plr} status=Active all_history={{ {{ request={{ side=Attacker }} }} }} }} {{ country={Oth} status=Active all_history={{ {{ request={{ side=Defender }} }} }} }} }} }}";

        var report = Compute();

        Assert.Empty(report.Options);
        var option = Assert.Single(report.UnverifiedOptions);
        Assert.Equal(("unverified", "open"), (option.Inputs[0].Import!.Access, option.Export.Access));
    }

    [Fact]
    public void A_building_that_adds_nothing_to_a_profitable_import_is_listed_as_such()
    {
        homeGoods.Add(Good("iron", 20, 0, 0));
        homeGoods.Add(Good("tools", 2, 0, 0));
        nearGoods.Add(Good("tools", 3, 0, 0));
        farGoods.Add(Good("iron", 1, 100, 0));

        var option = Assert.Single(Compute().Options);

        Assert.True(option.Gain > 0);
        Assert.True(option.BuildingGain < 0);
        Assert.True(option.ImportAloneGain > option.Gain);
        Assert.Contains(option.Risks, risk => risk.Contains("adds nothing", StringComparison.Ordinal));
    }

    [Fact]
    public void The_building_that_adds_more_ranks_above_a_larger_total_that_comes_from_the_import()
    {
        // Stone is bought cheap and dear at home, so most of that total is plain trade.
        homeGoods.Add(Good("iron", 2, 0, 0));
        homeGoods.Add(Good("stone", 0.9, 0, 0));
        homeGoods.Add(Good("tools", 2, 0, 0));
        nearGoods.Add(Good("tools", 6, 0, 0));
        farGoods.Add(Good("iron", 5.2, 100, 0));
        farGoods.Add(Good("stone", 0.01, 100, 0));

        var option = Assert.Single(Compute().Options);

        Assert.Equal("iron_tools", option.Method);
        Assert.Equal((0d, option.Gain), (option.ImportAloneGain, option.BuildingGain));
        farGoods[0] = Good("iron", 5.2, 0, 0);
        var stone = Assert.Single(Compute().Options);
        Assert.True(stone.Gain > option.Gain && stone.BuildingGain > 0 && stone.BuildingGain < option.BuildingGain,
            $"stone {stone.Gain}/{stone.BuildingGain}, iron {option.Gain}/{option.BuildingGain}");
        Assert.Contains(stone.Risks, risk => risk.Contains("without the building", StringComparison.Ordinal));
    }

    [Fact]
    public void An_import_is_valued_alone_without_the_demand_of_the_building()
    {
        homeGoods.Add(Shallow("iron", 2, 5, 5));
        homeGoods.Add(Shallow("tools", 2, 0, 0));
        nearGoods.Add(Shallow("tools", 6, 0, 10));
        farGoods.Add(Shallow("iron", 1, 20, 0));

        var option = Assert.Single(Compute().Options);

        Assert.InRange(option.ImportAloneGain, 0.01, Assert.Single(option.Inputs).Import!.Gain - 0.1);
    }

    [Fact]
    public void The_imports_alone_are_the_best_part_of_them_that_the_capacity_takes()
    {
        advances = "alloy_advance=yes";
        homeGoods.AddRange([Good("iron", 2, 0, 0), Good("stone", 1.5, 0, 0), Good("tools", 2, 0, 0), Good("silk", 1, 0, 0, trade: 8)]);
        nearGoods.AddRange([Good("tools", 5, 0, 0), Good("silk", 2.05, 0, 0)]);
        farGoods.AddRange([Good("iron", 1.7, 100, 0), Good("stone", 0.5, 100, 0)]);
        trades.Add((0, 0, 1, "silk", 2.1));
        (capacity, used) = (3.1, 2.1);

        var option = Assert.Single(Compute().Options);

        // Iron would take the free capacity for 0.05 and leave stone, which earns 0.75, a current trade to give up.
        Assert.Equal(0.75, option.ImportAloneGain, 0.02);
        Assert.True(option.BuildingGain < 0, $"building {option.BuildingGain}, total {option.Gain}");
    }

    [Fact]
    public void A_current_trade_that_a_later_route_takes_loses_its_price_effect_only_once()
    {
        advances = "alloy_advance=yes";
        (capacity, used) = (4.1, 3.1);
        homeGoods.AddRange([Shallow("iron", 4, 0, 1, trade: 1), Good("stone", 3.5, 0, 0), Good("tools", 2, 0, 0), Good("silk", 1, 0, 0, trade: 8)]);
        nearGoods.AddRange([Good("iron", 2.9, 0, 0), Good("tools", 7.5, 0, 0), Good("silk", 2.25, 0, 0)]);
        farGoods.AddRange([Good("iron", 0.25, 100, 0), Good("stone", 0.5, 100, 0)]);
        trades.AddRange([(0, 1, 0, "iron", 1), (0, 0, 1, "silk", 2.1)]);
        var world = World();
        var search = Eu5BestTrades.OpenRoutes(world, fixture.Files, world.World.Trade!);
        search.Reset();
        var stone = search.Import(0, "stone", 1, out var hold)!;
        search.Hold(hold!);
        var iron = search.Import(0, "iron", 1, out _)!;

        var option = Assert.Single(Compute().Options);

        // The stone import leaves no room for the current iron trade, so the order "stone first" charges its loss once.
        Assert.Contains(iron.Replaces!.Trades, trade => trade.Good == "Iron");
        Assert.Equal(stone.Gain + iron.Gain, option.ImportAloneGain, 0.01);
        Assert.Equal(option.Gain, option.ProductionProfit + option.Inputs.Sum(input => input.Import!.Gain) + option.Export.Gain, 0.02);
    }

    [Fact]
    public void The_routes_of_an_option_are_those_where_the_building_adds_more()
    {
        homeGoods.AddRange([Good("iron", 2.75, 0, 0), Good("tools", 2, 0, 0), Good("silk", 1, 0, 0, trade: 8), Good("stone", 1, 0, 0)]);
        nearGoods.AddRange([Good("tools", 6, 0, 0), Good("silk", 2.25, 0, 0), Good("stone", 1, 0, 0, trade: 8)]);
        farGoods.AddRange([Good("iron", 1.5, 100, 0), Good("silk", 1.65, 0, 0, trade: 8), Good("stone", 1.45, 0, 0)]);
        trades.AddRange([(0, 0, 1, "silk", 1.01), (1, 1, 2, "stone", 2), (2, 2, 1, "silk", 1)]);
        (capacity, used) = (2.02, 1.01);
        nearCapacity = 2;
        (farCapacity, farUsed) = (1, 1);

        var option = Assert.Single(Compute().Options);

        // Importing with the free capacity at home gains more in total, but that import earns the same without the building.
        var import = Assert.Single(option.Inputs).Import!;
        Assert.Equal((import.From, option.Market), (import.CapacityMarket, option.Export.CapacityMarket));
    }

    private void Markets(double ownIron = 0)
    {
        homeGoods.Add(Good("iron", 2, ownIron, 0));
        homeGoods.Add(Good("tools", 2, 0, 0));
        nearGoods.Add(Good("tools", 6, 0, 0));
        farGoods.Add(Good("iron", 1.5, 100, 0));
    }

    private Eu5ImportProductionReport Compute() => Eu5BestImportProduction.Compute(World(), fixture.Files);
}
