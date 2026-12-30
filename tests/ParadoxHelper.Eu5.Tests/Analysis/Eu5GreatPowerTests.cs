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
    public void Report_names_both_gaps_and_ranks_areas_by_points_per_missing_location()
    {
        var report = Compute(fixture.SaveText);

        Assert.Equal(new Eu5GreatPowerStanding("PLR", false, 2, 4), report.Player);
        Assert.Equal(2, report.GreatPowerCount);
        Assert.Equal(new Eu5GreatPowerStanding("ALY", true, 20, 2), report.WeakestGreatPower);
        Assert.Equal(-18, report.PointsVersusWeakest);
        var areas = report.Areas!;
        Assert.Equal((15, 10, 2, -13, 32), (areas.GreatPowerThreshold, areas.RegionalPowerThreshold, areas.StartPoints, areas.PointsAboveGreatPower, areas.PointsWithAllCandidates));
        Assert.Equal(new Eu5GreatPowerCheck(true, 4, 4, 0, 2), areas.Check);

        // Three own locations and one of a vassal out of six.
        Assert.Equal(new Eu5CountedArea("home_area", "home_region", 2, 3, 1, 4, 0, -1), Assert.Single(areas.Counted));
        Assert.Contains("reduced rate", Assert.Single(areas.Warnings));

        Assert.Equal(["mid_area:6:2", "rich_area:20:8", "near_area:4:2"], areas.Candidates.Select(area => $"{area.Area}:{area.Points}:{area.Missing}"));
        var foe = Assert.Single(areas.Candidates[2].Holders);
        Assert.Equal(("FOE", 4, null), (foe.Tag, foe.Count, foe.Relation));
        Assert.Equal(["near_3", "near_4", "near_5", "near_6"], foe.Locations!);
        var ally = Assert.Single(areas.Candidates[1].Holders);
        Assert.Equal(("ally", 12, null), (ally.Relation, ally.Count, ally.Locations));

        Assert.Equal((10, 12, 4, "mid_area,near_area"), Describe(areas.RegionalPowerRoute));
        Assert.Equal((15, 22, 8, "rich_area"), Describe(areas.FewestLocationsRoute));
    }

    [Fact]
    public void Great_power_gets_its_margin_and_no_route()
    {
        var areas = Compute(PlayAs(4, fixture.SaveText)).Areas!;

        Assert.Equal(5, areas.PointsAboveGreatPower);
        Assert.Null(areas.FewestLocationsRoute);
        Assert.Equal(("rich_area", 4, 4), areas.Counted.Select(area => (area.Area, area.Spare, area.SpareWithoutSubjects)).Single());
    }

    [Fact]
    public void Subject_is_projected_from_the_points_of_its_land_after_independence()
    {
        // ALY becomes a vassal of OTH, which then dominates its land too; PLR has no vassal any more.
        var save = fixture.SaveText.Replace("first=1\n\t\tsecond=2", "first=5\n\t\tsecond=4")
            .Replace("\t\t\tgreat_power=yes\n\t\t\tgreat_power_rank=2\n\t\t\tgreat_power_points=20\n", "")
            .Replace("great_power_points=22", "great_power_points=42").Replace("\t\t\tgreat_power_points=2\n", "");
        var report = Compute(PlayAs(4, save));

        Assert.Equal(("OTH", 0), (report.OverlordTag, report.Player.Points));
        Assert.Equal((20, 5), (report.Areas!.StartPoints, report.Areas.PointsAboveGreatPower));
        Assert.Contains("after independence", Assert.Single(report.Areas.Warnings));
    }

    [Fact]
    public void Routes_of_a_subject_start_from_the_points_of_its_land()
    {
        // FOE becomes a vassal of OTH, which gets its land counted too.
        var save = fixture.SaveText.Replace("first=1\n\t\tsecond=2", "first=5\n\t\tsecond=3")
            .Replace("\t\t\tregional_power=yes\n", "").Replace("\t\t\tgreat_power_points=10\n", "")
            .Replace("great_power_points=22", "great_power_points=32").Replace("\t\t\tgreat_power_points=2\n", "");
        var areas = Compute(PlayAs(3, save)).Areas!;

        Assert.Equal((10, -5), (areas.StartPoints, areas.PointsAboveGreatPower));
        Assert.Null(areas.RegionalPowerRoute);
        Assert.Equal((15, 30, 8, "rich_area"), Describe(areas.FewestLocationsRoute));
    }

    [Fact]
    public void Areas_of_a_route_are_listed_even_below_the_best_twelve()
    {
        // Twelve more areas around the median, and a threshold that takes every candidate.
        var names = Enumerable.Range(1, 12).Select(index => $"extra_{index}").ToArray();
        File.WriteAllText(fixture.Install.DefinitionsPath, File.ReadAllText(fixture.Install.DefinitionsPath).ReplaceLineEndings("\n").Replace("\t}\n}\n",
            "\t\thome_region = {\n" + string.Concat(names.Select(name => $"{name}_area = {{ {name}_province = {{ {name} }} }}\n")) + "}\n\t}\n}\n"));
        File.WriteAllText(fixture.Install.DefinesPath, File.ReadAllText(fixture.Install.DefinesPath).Replace("GREAT_POWER_POINTS_THRESHOLD = 15", "GREAT_POWER_POINTS_THRESHOLD = 158"));
        var save = fixture.SaveText.Replace("great_power=yes", "regional_power=yes").Replace(" sea_1", " sea_1 " + string.Join(' ', names))
            .Replace("\nlocations={\n\tlocations={\n", "\nlocations={\n\tlocations={\n"
                + string.Concat(names.Select((_, index) => $"\t\t{37 + index}={{\n\t\t\tpossible_tax={(index < 6 ? 1 : 200)}\n\t\t}}\n")));
        var areas = Compute(save).Areas!;

        Assert.Equal(15, areas.FewestLocationsRoute!.Areas.Count);
        Assert.Equal(areas.FewestLocationsRoute.Areas.Order(), areas.Candidates.Select(area => area.Area).Order());
        Assert.Equal(0, areas.CandidatesOmitted);
    }

    [Fact]
    public void Land_of_subjects_is_shown_apart_from_the_missing_locations()
    {
        // The vassal takes near_3 from FOE.
        var area = Compute(fixture.SaveText.Replace("\t\t10={\n\t\t\towner=3", "\t\t10={\n\t\t\towner=2")).Areas!.Candidates.Single(area => area.Area == "near_area");

        Assert.Equal((2, 1, 2, 1), (area.Owned, area.HeldBySubjects, area.Missing, area.MissingIfSubjectsCount));
        Assert.Equal(["FOE:", "SUB:subject"], area.Holders.Select(holder => $"{holder.Tag}:{holder.Relation}"));
    }

    [Fact]
    public void Unreachable_threshold_is_explained_by_the_points_of_all_candidates()
    {
        File.WriteAllText(fixture.Install.DefinesPath, File.ReadAllText(fixture.Install.DefinesPath).Replace("GREAT_POWER_POINTS_THRESHOLD = 15", "GREAT_POWER_POINTS_THRESHOLD = 40"));
        var areas = Compute(fixture.SaveText.Replace("great_power=yes", "regional_power=yes")).Areas!;

        Assert.Null(areas.FewestLocationsRoute);
        Assert.Equal((40, 32), (areas.GreatPowerThreshold, areas.PointsWithAllCandidates));
    }

    [Fact]
    public void Another_build_or_other_saved_points_make_the_projection_carry_a_warning()
    {
        fixture.WriteExecutable("another build");
        var report = Compute(fixture.SaveText.Replace("great_power_points=2\n", "great_power_points=5\n"));

        Assert.Equal(new Eu5GreatPowerCheck(false, 4, 3, 3, 2), report.Areas!.Check);
        Assert.Equal(-10, report.Areas.PointsAboveGreatPower);
        Assert.Contains(report.Areas.Warnings, text => text.Contains("not the build that wrote this save (1.4.10)"));
        Assert.Contains(report.Areas.Warnings, text => text.Contains("are 2, the save has 5"));
        Assert.Contains(report.Areas.Warnings, text => text.Contains("1 of 4 countries differ from their saved points, by up to 3"));

        Assert.Contains(Compute(fixture.SaveText.Replace("code_hash_long", "other_key")).Areas!.Warnings, text => text.Contains("does not say which game build"));
    }

    [Theory]
    [InlineData("near_1 near_2", "near_2 near_1", "differs from the map of this save from location 8 on")]
    [InlineData(" sea_1", "", "(36 and 35 locations)")]
    [InlineData("playthrough_playset_info={ }", "playthrough_playset_info={ name=mods }", "mod playset")]
    [InlineData("compatibility={", "old_compatibility={", "no location list")]
    [InlineData("possible_tax=11", "possible_tax=200", "area rule does not explain this save")]
    [InlineData("\t\t\towner=", "\t\t\tformer_owner=", "only 0 of 0 countries")]
    [InlineData("great_power_points=10", "great_power_points=16", "thresholds of the installed game (15 and 10) do not explain this save: FOE has 16 points")]
    [InlineData("regional_power=yes", "regional_power=no", "FOE has 10 points")]
    public void Unmatched_save_keeps_saved_facts_and_explains_missing_areas(string from, string to, string reason)
    {
        Assert.Contains(from, fixture.SaveText);

        var report = Compute(fixture.SaveText.Replace(from, to));

        Assert.Null(report.Areas);
        Assert.Contains(reason, report.AreasUnavailable);
        Assert.Equal("ALY", report.WeakestGreatPower!.Tag);
    }

    [Fact]
    public void Great_power_without_saved_points_is_an_error()
    {
        var error = Assert.Throws<InvalidDataException>(() => Compute(fixture.SaveText.Replace("great_power_points", "renamed_points")));
        Assert.Contains("has no points for it", error.Message);
    }

    [Fact]
    public void Missing_game_keeps_saved_facts()
    {
        var report = Compute(fixture.SaveText, new Eu5GameFiles(new Eu5InstallLocator(() => null, () => null)));

        Assert.Equal(-18, report.PointsVersusWeakest);
        Assert.Null(report.Areas);
        Assert.Contains("Set the EU5 install folder", report.AreasUnavailable);
    }

    private static string PlayAs(int country, string save)
    {
        Assert.Contains("country=1\n}", save);
        return save.Replace("country=1\n}", $"country={country}\n}}");
    }

    private Eu5GreatPowerReport Compute(string save, Eu5GameFiles? files = null)
    {
        var (snapshot, world) = new Eu5SnapshotExtractor().ExtractAll(new StringReader(save));
        return Eu5GreatPower.Compute(new(new(new Eu5SaveInfo("test.eu5", default, false), snapshot), world), files ?? fixture.Files);
    }

    private static (int, int, int, string) Describe(Eu5AreaRoute? route) =>
        (route!.TargetPoints, route.ProjectedPoints, route.Locations, string.Join(',', route.Areas));
}
