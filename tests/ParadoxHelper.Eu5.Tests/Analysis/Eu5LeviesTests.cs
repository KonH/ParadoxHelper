using ParadoxHelper.Eu5.Analysis;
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
    public void Every_country_gets_an_estimate_by_its_own_government()
    {
        var levies = Load(save).OtherCountries.ToDictionary(country => country.Tag, country => country.Levies);

        Assert.Equal(new Eu5LevyEstimate(199, 199), levies["HRD"]);
        Assert.Equal(new Eu5LevyEstimate(899, 899), levies["TRB"]);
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
