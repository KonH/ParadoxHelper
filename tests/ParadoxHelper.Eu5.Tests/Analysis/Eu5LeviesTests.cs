using ParadoxHelper.Eu5.Analysis;
using ParadoxHelper.Eu5.Clausewitz;
using ParadoxHelper.Eu5.Install;
using ParadoxHelper.Eu5.Snapshot;
using ParadoxHelper.Eu5.Tests.Install;

namespace ParadoxHelper.Eu5.Tests.Analysis;

/// <summary>Levies of Snapshot/Fixtures/levies.eu5 with the rules in Install/Fixtures/game.</summary>
public sealed class Eu5LeviesTests : IDisposable
{
    private readonly GameInstallFixture fixture = new();
    private readonly string save = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Snapshot", "Fixtures", "levies.eu5")).ReplaceLineEndings("\n");

    public void Dispose() => fixture.Dispose();

    [Fact]
    public void Levies_follow_pops_control_culture_modifiers_and_recovery()
    {
        // Every pop gets 1 + 0.1 advance + 0.1 religion + 0.2 societal value + 2 x 0.05 timed modifier = 1.5;
        // peasants add 0.2 by law, nobles 0.4 x 0.5 satisfaction by reform; another culture counts a quarter.
        // In thousands, less 0.0005 per pop, the maximum and the part available now:
        //   own peasants      90 x 0.02 x 1.7        3.0585   50 of 90: one province is below 20%, one location has raised its levies
        //   nobles             2 x 0.1 x 1.7         0.3395   all
        //   other peasants    20 x 0.02 x 1.7 / 4    0.1695   a quarter has recovered
        //   accepted peasants 50 x 0.02 x 1.7        1.6995   none: occupied
        //   tribesmen         10 x 0.07 x 1.5 / 4    0.2620   none: estate below 25% satisfaction
        Assert.Equal(new Eu5LevyEstimate(2081, 5529), Load(save).Player.Military.Levies);
    }

    [Fact]
    public void Levies_on_their_way_are_not_available()
    {
        const string raising = """
            construction_manager={
                database={
                    2315255808={ type=ARMY country=1 levy=yes army={ values={ RawStrength=0.5 } } }
                    2={ type=ARMY country=1 army={ values={ RawStrength=1 } } }
                    3={ type=NAVY country=1 levy=yes army={ values={ RawStrength=1 } } }
                    4={ type=ARMY country=2 levy=yes army={ values={ RawStrength=9 } } }
                }
            }

            """;
        var snapshot = Load(save.Replace("provinces={", raising.ReplaceLineEndings("\n") + "provinces={"));

        Assert.Equal(new Eu5LevyEstimate(1581, 5529), snapshot.Player.Military.Levies);
        Assert.Equal(500, snapshot.Player.Military.Army!.LeviesBeingRaised);
        var horde = snapshot.OtherCountries.Single(country => country.Tag == "HRD");
        Assert.Equal(new Eu5LevyEstimate(0, 199), horde.Levies);
        Assert.Equal(9000, horde.Army!.LeviesBeingRaised);

        var error = Assert.Throws<ClausewitzParseException>(() => Load(save.Replace("provinces={", raising.Replace("RawStrength=0.5", "") + "provinces={")));
        Assert.Contains("RawStrength", error.Message);
    }

    [Fact]
    public void Country_without_locations_gets_a_reason_instead_of_zero()
    {
        var player = Load(save.Replace("played_country={\n\tcountry=1", "played_country={\n\tcountry=5")).Player;

        Assert.Equal("LND", player.Tag);
        AssertUnavailable("owns no locations", player.Military.Levies);
    }

    [Fact]
    public void Pops_of_another_country_give_no_levies_and_do_not_block_the_location()
    {
        var text = save.Replace("15=none", "15=none\n\t\t16={ type=peasants estate=peasants_estate culture=10 owner=2 size=1000 }")
            .Replace("pops={ 1 2 7 8 9 }", "pops={ 1 2 7 8 9 16 }").Replace("levies={ 15 }", "levies={ 16 }");

        Assert.Equal(new Eu5LevyEstimate(2081, 5529), Load(text).Player.Military.Levies);
    }

    [Fact]
    public void Province_ids_above_the_int_range_are_read()
    {
        var text = save.Replace("\t\t2={\n\t\t\towner=1\n\t\t\tarmy_levies", "\t\t2147483650={\n\t\t\towner=1\n\t\t\tarmy_levies")
            .Replace("province=2\n", "province=2147483650\n");

        Assert.Equal(2, text.Split("2147483650").Length - 1);
        Assert.Equal(new Eu5LevyEstimate(2081, 5529), Load(text).Player.Military.Levies);
    }

    [Theory]
    [InlineData("unit_is_tribal_pop_trigger = no")]
    [InlineData("government_type = root")]
    public void Levy_with_an_unknown_government_condition_is_left_out(string condition)
    {
        File.AppendAllText(Path.Combine(fixture.Install.Root, "game", "in_game", "common", "levies", "levies.txt"),
            $"\nlevy_x = {{ size = 0.5 allowed_pop_type = peasants allow = {{ {condition} }} unit = a_x }}\n");

        Assert.Equal(new Eu5LevyEstimate(2081, 5529), Load(save).Player.Military.Levies);
    }

    [Fact]
    public void Country_with_a_far_larger_local_levy_gets_a_reason()
    {
        var snapshot = Load(save.Replace("camel_advance=yes", "camel_advance=yes sept_advance=yes"));

        AssertUnavailable("much larger levy", snapshot.Player.Military.Levies);
        Assert.Equal(new Eu5LevyEstimate(199, 199), snapshot.OtherCountries.Single(country => country.Tag == "HRD").Levies);
    }

    [Theory]
    [InlineData("levy_x = { size = 0.1 size = 0.2 unit = a_x }", "Levy 'levy_x' has more than one size")]
    [InlineData("levy_x = { size = { value = 1 } unit = a_x }", "Expected a single value for size")]
    public void Unexpected_levy_rules_give_a_reason_instead_of_failing_the_save(string rules, string reason)
    {
        File.WriteAllText(Path.Combine(fixture.Install.Root, "game", "in_game", "common", "levies", "levies.txt"), rules);

        AssertUnavailable(reason, Load(save).Player.Military.Levies);
    }

    [Fact]
    public void Every_country_gets_an_estimate_by_its_own_government()
    {
        var levies = Load(save).OtherCountries.ToDictionary(country => country.Tag, country => country.Levies);

        Assert.Equal(new Eu5LevyEstimate(199, 199), levies["HRD"]);
        // Half of 0.25 tribal cohesion: 40 x 0.02 + 10 x 0.1 of the tribal levy, x 1.125, less 0.0005 for each of 4 pops.
        Assert.Equal(new Eu5LevyEstimate(2023, 2023), levies["TRB"]);
        Assert.Equal(new Eu5LevyEstimate(0, 0), levies["SEA"]);
    }

    [Fact]
    public void Levy_of_a_disabled_dlc_is_not_counted()
    {
        Assert.Equal(new Eu5LevyEstimate(2081, 5267), Load(save.Replace("\"d009_test\"", "\"other\"")).Player.Military.Levies);
    }

    [Theory]
    [InlineData("population={\n\tdatabase", "unused={\n\tdatabase", "the save has no population data")]
    [InlineData("playthrough_playset_info={ }", "playthrough_playset_info={ name=mods }", "the save was played with mods")]
    public void Save_without_usable_data_gets_a_reason_instead_of_a_number(string from, string to, string reason)
    {
        Assert.Contains(from, save);

        var snapshot = Load(save.Replace(from, to));

        AssertUnavailable(reason, snapshot.Player.Military.Levies);
        Assert.All(snapshot.OtherCountries, country => AssertUnavailable(reason, country.Levies));
    }

    [Fact]
    public void Missing_or_unreadable_game_files_give_a_reason_instead_of_a_number()
    {
        AssertUnavailable("Set the EU5 install folder", Load(save, new Eu5GameFiles(new Eu5InstallLocator(() => null, () => null))).Player.Military.Levies);

        var files = fixture.Files;
        var laws = Path.Combine(fixture.Install.Root, "game", "in_game", "common", "laws");
        File.WriteAllText(Path.Combine(laws, "laws.txt"), "levy_law = {");
        AssertUnavailable("Cannot read the EU5 game file", Load(save, files).Player.Military.Levies);
        Directory.Delete(laws, true);
        AssertUnavailable("was not found", Load(save, files).Player.Military.Levies);
    }

    [Fact]
    public void Changed_game_files_are_read_again()
    {
        var files = fixture.Files;
        Assert.Equal(5529, Load(save, files).Player.Military.Levies!.Maximum);
        File.WriteAllText(Path.Combine(fixture.Install.Root, "game", "in_game", "common", "laws", "laws.txt"), "");

        Assert.True(Load(save, files).Player.Military.Levies!.Maximum < 5529);
    }

    private static void AssertUnavailable(string reason, Eu5LevyEstimate? levies)
    {
        Assert.Contains(reason, levies?.Unavailable);
        Assert.Null(levies!.Available);
        Assert.Null(levies.Maximum);
    }

    private Eu5Snapshot Load(string text, Eu5GameFiles? files = null)
    {
        var (snapshot, world) = new Eu5SnapshotExtractor().ExtractAll(new StringReader(text));
        return Eu5Levies.AddTo(snapshot, world, files ?? fixture.Files);
    }
}
