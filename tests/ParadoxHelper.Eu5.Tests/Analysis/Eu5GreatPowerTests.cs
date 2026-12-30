using ParadoxHelper.Eu5.Analysis;
using ParadoxHelper.Eu5.Install;
using ParadoxHelper.Eu5.Runtime;
using ParadoxHelper.Eu5.Saves;
using ParadoxHelper.Eu5.Snapshot;
using ParadoxHelper.Eu5.Tests.Install;

namespace ParadoxHelper.Eu5.Tests.Analysis;

public sealed class Eu5GreatPowerTests : IDisposable
{
    private readonly GameInstallFixture fixture = new();

    public void Dispose() => fixture.Dispose();

    [Fact]
    public void Report_names_the_gap_and_ranks_areas_by_points_per_missing_location()
    {
        var report = Compute(fixture.SaveText);

        Assert.Equal(new Eu5GreatPowerStanding("PLR", false, 3, 3), report.Player);
        Assert.Equal(1, report.GreatPowerCount);
        Assert.Equal(new Eu5GreatPowerStanding("ALY", true, 20, 1), report.WeakestGreatPower);
        Assert.Equal(-17, report.PointsVersusWeakest);
        var areas = report.Areas!;
        Assert.Equal((20, 10, -17), (areas.GreatPowerThreshold, areas.RegionalPowerThreshold, areas.PointsAboveGreatPower));
        Assert.Equal(new Eu5GreatPowerCheck(true, 4, 4, 0, 3), areas.Check);

        // Three own locations and one of a vassal out of six.
        Assert.Equal(new Eu5CountedArea("home_area", "home_region", 3, 3, 1, 4, 0, true), Assert.Single(areas.Counted));
        Assert.Contains("subjects", Assert.Single(areas.Warnings));

        Assert.Equal(["rich_area:20:4", "near_area:7:2"], areas.Candidates.Select(area => $"{area.Area}:{area.Points}:{area.Missing}"));
        var foe = Assert.Single(areas.Candidates[1].Holders);
        Assert.Equal(("FOE", 4, null), (foe.Tag, foe.Count, foe.Relation));
        Assert.Equal(["near_3", "near_4", "near_5", "near_6"], foe.Locations!);
        Assert.Equal("ally", Assert.Single(areas.Candidates[0].Holders).Relation);

        Assert.Equal((10, 10, 2, "near_area"), Describe(areas.RegionalPowerRoute));
        Assert.Equal((20, 23, 4, "rich_area"), Describe(areas.FewestLocationsRoute));
    }

    [Fact]
    public void Great_power_gets_its_margin_and_no_route()
    {
        var areas = Compute(fixture.SaveText.Replace("country=1\n}", "country=4\n}")).Areas!;

        Assert.Equal(0, areas.PointsAboveGreatPower);
        Assert.Null(areas.FewestLocationsRoute);
        Assert.Equal(("rich_area", 2), areas.Counted.Select(area => (area.Area, area.Spare)).Single());
    }

    [Fact]
    public void Another_build_or_other_saved_points_make_the_projection_carry_a_warning()
    {
        fixture.WriteExecutable("another build");
        var report = Compute(fixture.SaveText.Replace("great_power_points=3\n\t\t\towned_locations={\n\t\t\t\t1 2 3 8 9", "great_power_points=5\n\t\t\towned_locations={\n\t\t\t\t1 2 3 8 9"));

        Assert.Equal(new Eu5GreatPowerCheck(false, 4, 3, 2, 3), report.Areas!.Check);
        Assert.Equal(-15, report.Areas.PointsAboveGreatPower);
        Assert.Contains(report.Areas.Warnings, text => text.Contains("not the build that wrote this save (1.4.10)"));
        Assert.Contains(report.Areas.Warnings, text => text.Contains("are 3, the save has 5"));
    }

    [Theory]
    [InlineData("near_1 near_2", "near_2 near_1", "differs from the map of this save from location 8 on")]
    [InlineData(" sea_1", "", "(24 and 23 locations)")]
    [InlineData("playthrough_playset_info={ }", "playthrough_playset_info={ name=mods }", "mod playset")]
    [InlineData("compatibility={", "old_compatibility={", "no location list")]
    [InlineData("great_power_points", "renamed_points", "does not explain this save")]
    public void Unmatched_save_keeps_saved_facts_and_explains_missing_areas(string from, string to, string reason)
    {
        Assert.Contains(from, fixture.SaveText);

        var report = Compute(fixture.SaveText.Replace(from, to));

        Assert.Null(report.Areas);
        Assert.Contains(reason, report.AreasUnavailable);
        Assert.Equal("ALY", report.WeakestGreatPower!.Tag);
    }

    [Fact]
    public void Missing_game_keeps_saved_facts()
    {
        var report = Compute(fixture.SaveText, new Eu5GameFiles(new Eu5InstallLocator(() => null, () => null)));

        Assert.Equal(-17, report.PointsVersusWeakest);
        Assert.Null(report.Areas);
        Assert.Contains("Set the EU5 install folder", report.AreasUnavailable);
    }

    private Eu5GreatPowerReport Compute(string save, Eu5GameFiles? files = null)
    {
        var (snapshot, world) = new Eu5SnapshotExtractor().ExtractAll(new StringReader(save));
        return Eu5GreatPower.Compute(new(new(new Eu5SaveInfo("test.eu5", default, false), snapshot), world), files ?? fixture.Files);
    }

    private static (int, int, int, string) Describe(Eu5AreaRoute? route) =>
        (route!.TargetPoints, route.ProjectedPoints, route.Locations, string.Join(',', route.Areas));
}
