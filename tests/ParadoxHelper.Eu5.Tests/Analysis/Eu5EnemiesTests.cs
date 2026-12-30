using System.Text;
using ParadoxHelper.Eu5.Analysis;
using ParadoxHelper.Eu5.Install;
using ParadoxHelper.Eu5.Runtime;
using ParadoxHelper.Eu5.Saves;
using ParadoxHelper.Eu5.Snapshot;
using ParadoxHelper.Eu5.Tests.Install;

namespace ParadoxHelper.Eu5.Tests.Analysis;

/// <summary>A generated save on the map of <see cref="GameInstallFixture"/>: every neighbor of PLR shows one rule.</summary>
public sealed class Eu5EnemiesTests : IDisposable
{
    private readonly GameInstallFixture fixture = new();
    private readonly List<(string Tag, string[] Locations, int Regulars)> countries =
    [
        ("PLR", ["home_1", "home_2"], 5000), ("SUB", ["home_4"], 1000), ("ALY", ["rich_1"], 4000), ("HRM", ["rich_9"], 9000), ("FOE", ["near_1", "near_2"], 3000)
    ];
    private readonly List<string> diplomacy = [Link("dependency", "PLR", "SUB", "vassal"), Link("scripted_mutual", "PLR", "ALY", "alliance")];
    private readonly List<string> organizations = [];
    private string wars = "", relations = "", date = "1400.1.1";

    public Eu5EnemiesTests() => fixture.DrawMap(
        ["near_1 near_1 mid_1 mid_2 rich_1 other_1", "home_1 home_1 home_1 home_1 home_1 home_1", "home_2 home_4 home_4 home_4 home_4 sea_1", "sea_1 near_3 near_3 near_3 near_3 sea_1"],
        "home_2;big_1;sea;sea_1\n");

    public void Dispose() => fixture.Dispose();

    [Fact]
    public void Neighbors_are_ranked_by_everyone_who_may_defend_them()
    {
        Add("WEK", ["mid_1"], 500);
        Add("PAL", ["rich_2"], 6000);
        diplomacy.Add(Link("scripted_mutual", "PAL", "WEK", "alliance"));

        var report = Compute();

        Assert.Equal((6000, "PLR:self:True SUB:subject:False"), (report.You.Total, Parties(report.You)));
        Assert.Equal("ALY", Assert.Single(report.YourAllies).Tag);
        Assert.Equal(["FOE", "WEK"], report.Targets.Select(target => target.Tag));
        var weak = report.Targets[1];
        Assert.Equal((500, 6500, 12.0, 0.92), (weak.Expected.Total, weak.WorstCase.Total, weak.StrengthRatio, weak.WorstCaseRatio));
        Assert.Equal("WEK:self:True PAL:ally:False", Parties(weak.WorstCase));
        Assert.Equal(("Foeland", 2, 700.0), (report.Targets[0].Name, report.Targets[0].Locations, report.Targets[0].Manpower));
        Assert.Equal(new("ALY", "ALY", "ally", null), Assert.Single(report.Blocked));
    }

    [Fact]
    public void Contacts_count_land_straits_and_borders_of_subjects()
    {
        Add("BIG", ["big_1"], 1);
        Add("FAR", ["near_3"], 1);

        var contacts = Compute().Targets.ToDictionary(target => target.Tag, target => target.Contact);

        Assert.Equal(new Eu5Contact(1, 0, false), contacts["FOE"]);
        Assert.Equal(new Eu5Contact(0, 1, false), contacts["BIG"]);
        Assert.Equal(new Eu5Contact(1, 0, true), contacts["FAR"]);
    }

    [Fact]
    public void Overlord_defends_a_tributary_but_a_tributary_does_not_defend_its_overlord()
    {
        Add("TRB", ["mid_1"], 100);
        diplomacy.Add(Link("dependency", "HRM", "TRB", "tributary"));
        diplomacy.Add(Link("dependency", "FOE", "HRM", "tributary"));

        var report = Compute();

        Assert.Equal("TRB:self:True HRM:overlord:True FOE:overlord:True", Parties(Find(report, "TRB").Expected));
        Assert.Equal("HRM", Find(report, "TRB").OverlordTag);
        Assert.Equal("FOE:self:True", Parties(Find(report, "FOE").WorstCase));
    }

    [Fact]
    public void Subjects_of_one_overlord_are_one_war()
    {
        Add("VAS", ["mid_1"], 100);
        Add("DOM", ["mid_2"], 200);
        diplomacy.Add(Link("dependency", "FOE", "VAS", "vassal"));
        diplomacy.Add(Link("dependency", "FOE", "DOM", "dominion"));

        var war = Assert.Single(Compute().Targets);

        Assert.Equal("FOE:self:True VAS:subject:False DOM:subject:True", Parties(war.Expected));
        Assert.Equal(["DOM", "VAS"], war.SameWar.Select(country => country.Tag).Order());
    }

    [Fact]
    public void Union_partners_and_guarantors_join_even_when_they_are_your_allies()
    {
        Add("UNI", ["mid_1"], 100);
        organizations.Add(Organization("union", null, "UNI", "ALY"));
        organizations.Add(Organization("hre", null, "UNI", "HRM"));
        organizations.Add(Organization("sect", null, "UNI", "FOE"));
        diplomacy.Add(Link("scripted_oneway", "HRM", "FOE", "guarantee"));
        diplomacy.Add(Link("scripted_oneway", "FOE", "UNI", "guarantee"));
        diplomacy.Add(Link("scripted_oneway", "FOE", "HRM", "food_access"));

        var report = Compute();

        var union = Find(report, "UNI");
        Assert.Equal("UNI:self:True ALY:union:True", Parties(union.Expected));
        Assert.True(union.Expected.Parties[1].YourAlly);
        Assert.Equal("UNI:self:True ALY:union:True FOE:guarantor:False", Parties(union.WorstCase));
        Assert.Equal(["hre"], union.Unresolved);
        // A guarantee works in one direction.
        Assert.Equal("FOE:self:True HRM:guarantor:False", Parties(Find(report, "FOE").WorstCase));
    }

    [Fact]
    public void Coalition_against_you_fights_together()
    {
        organizations.Add(Organization("coalition", "PLR", "FOE", "HRM"));
        organizations.Add(Organization("coalition", "ALY", "FOE", "SUB"));

        var report = Compute();

        Assert.Equal(["FOE", "HRM"], report.CoalitionAgainstYou.Select(country => country.Tag));
        Assert.Equal("FOE:self:True HRM:coalition:True", Parties(Find(report, "FOE").Expected));
    }

    [Theory]
    [InlineData("1404.12.31", "truce", null)]
    [InlineData("1405.1.1", null, "1415.1.1")]
    [InlineData("1415.1.1", null, null)]
    public void Truce_blocks_for_the_shortest_time_and_stays_possible_for_the_longest(string today, string? reason, string? possibleUntil)
    {
        date = today;
        relations = $"\t{Id("PLR")}={{ relations={{ {Id("FOE")}={{ last_war=1400.1.1 war_score=30 }} }} }}\n";

        var report = Compute();

        Assert.Equal(reason, report.Blocked.SingleOrDefault(neighbor => neighbor.Tag == "FOE")?.Reason);
        Assert.Equal(possibleUntil, report.Targets.SingleOrDefault()?.PossibleTruce?.EndsNotAfter);
        if (reason is not null)
            Assert.Equal(new("1400.1.1", "1405.1.1", "1415.1.1"), report.Blocked.Single(neighbor => neighbor.Tag == "FOE").Truce);
    }

    [Fact]
    public void Wars_and_casus_belli_are_reported()
    {
        Add("WAR", ["mid_1"], 100);
        wars = War("PLR", "WAR") + War("HRM", "FOE");
        diplomacy.Add($"\tcasus_belli={{ first={Id("PLR")} second={Id("FOE")} named_targets={{ {{ flag=casus_belli target={{ type=casus_belli object=cb_claim }} }} {{ flag=target_country target={{ type=ctry identity=5 }} }} }} expiration_date=1402.1.1 }}\n");
        diplomacy.Add($"\tcasus_belli={{ first={Id("FOE")} second={Id("PLR")} named_targets={{ {{ flag=casus_belli target={{ type=casus_belli object=cb_theirs }} }} }} }}\n");

        var report = Compute();

        Assert.Equal("atWar", report.Blocked.Single(neighbor => neighbor.Tag == "WAR").Reason);
        var foe = Assert.Single(report.Targets);
        Assert.Equal(["HRM"], foe.AtWarWith.Select(country => country.Tag));
        Assert.Equal([new("cb_claim", "1402.1.1")], foe.CasusBelli);
    }

    [Fact]
    public void Subject_player_is_warned_and_cannot_attack_its_overlord()
    {
        diplomacy.Add(Link("dependency", "FOE", "PLR", "vassal"));

        var report = Compute();

        Assert.Equal(["ally", "overlord"], report.Blocked.Select(neighbor => neighbor.Reason));
        Assert.Contains(report.Warnings, warning => warning.Contains("is a subject of FOE (vassal)"));
    }

    [Fact]
    public void Unknown_rules_and_another_build_are_warnings_and_missing_armies_an_error()
    {
        organizations.Add(Organization("new_league", null, "FOE", "HRM"));
        fixture.WriteExecutable("another build");

        var report = Compute();

        Assert.Contains(report.Warnings, warning => warning.Contains("no rules for new_league"));
        Assert.Contains(report.Warnings, warning => warning.Contains("not known to be the build"));
        Assert.Contains("no regiments", Assert.Throws<InvalidDataException>(() => Compute(save => save.Replace("subunit_manager=", "unused="))).Message);
        Assert.Contains("no population data", Assert.Throws<Eu5InstallException>(() => Compute(save => save.Replace("population=", "unused="))).Message);
        Assert.Contains("mod playset", Assert.Throws<Eu5InstallException>(() => Compute(save => save.Replace("info={ }", "info={ name=mods }"))).Message);
    }

    private static Eu5EnemyTarget Find(Eu5EnemyReport report, string tag) => report.Targets.Single(target => target.Tag == tag);

    private static string Parties(Eu5WarSide side) => string.Join(' ', side.Parties.Select(party => $"{party.Tag}:{party.Role}:{party.Certain}"));

    private void Add(string tag, string[] locations, int regulars) => countries.Add((tag, locations, regulars));

    private int Id(string tag) => countries.FindIndex(country => country.Tag == tag) + 1;

    /// <summary>Tags are replaced by ids when the save is written.</summary>
    private static string Link(string kind, string first, string second, string type) =>
        $"\t{kind}={{ first=<{first}> second=<{second}> named_targets={{ {{ flag=type target={{ type=type object={type} }} }} }} }}\n";

    private static string Organization(string type, string? target, params string[] members) =>
        $"{{ type={type} map_color=rgb {{ 1 2 3 }} {(target is null ? "" : $"target=<{target}> ")}all_members={{ {string.Join(' ', members.Select(member => $"<{member}>"))} }} }}";

    private static string War(string attacker, string defender) =>
        $"{{ war_name=\"War\" all={{ {Participant(attacker, "Attacker")} {Participant(defender, "Defender")} }} }}\n";

    private static string Participant(string tag, string side) => $"{{ country=<{tag}> status=Active all_history={{ {{ request={{ side={side} }} }} }} }}";

    private Eu5EnemyReport Compute(Func<string, string>? change = null)
    {
        var text = (change ?? (save => save))(Write());
        var (snapshot, world) = new Eu5SnapshotExtractor().ExtractAll(new StringReader(text));
        var files = fixture.Files;
        return Eu5Enemies.Compute(new(new(new Eu5SaveInfo("test.eu5", default, false), Eu5Levies.AddTo(snapshot, world, files)), world), files);
    }

    private string Write()
    {
        var names = fixture.Files.GetMap(fixture.Install).LocationNames.ToList();
        var save = new StringBuilder("SAV0\nmetadata={\n");
        save.Append($"date={date} version=\"1.4.10\" code_version_info={{ game_code_info={{ code_hash_long=\"{GameInstallFixture.CodeHash}\" }} }}\n");
        save.Append($"compatibility={{ locations={{ {string.Join(' ', names)} }} }} playthrough_playset_info={{ }}\n}}\ncountries={{ tags={{\n");
        foreach (var country in countries)
            save.Append($"{Id(country.Tag)}={country.Tag}\n");
        save.Append("}\ndatabase={\n");
        foreach (var country in countries)
            save.Append($"{Id(country.Tag)}={{ country_type=location country_name=\"{country.Tag}\" currency_data={{ manpower=0.7 }} owned_locations={{ {string.Join(' ', country.Locations.Select(name => names.IndexOf(name) + 1))} }} }}\n");
        save.Append("} }\npopulation={ database={ 1={ type=peasants size=1 } } }\nsubunit_manager={ database={\n");
        foreach (var country in countries)
            save.Append($"{Id(country.Tag)}={{ type=a_infantry owner={Id(country.Tag)} controller={Id(country.Tag)} strength={country.Regulars / 1000m} }}\n");
        save.Append("} }\ndiplomacy_manager={\n").Append(relations).AppendJoin("", diplomacy).Append("}\ninternational_organization_manager={ database={\n");
        save.AppendJoin("\n", organizations.Select((organization, index) => $"{index + 1}={organization}")).Append("\n9=none\n} }\nwar_manager={ database={\n");
        save.AppendJoin("", wars.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select((war, index) => $"{index + 1}={war}\n")).Append("} }\nlocations={ locations={\n");
        foreach (var (country, name) in countries.SelectMany(country => country.Locations.Select(name => (country, name))))
            save.Append($"{names.IndexOf(name) + 1}={{ owner={Id(country.Tag)} }}\n");
        save.Append("} }\nplayed_country={ country=1 }\n");
        foreach (var country in countries)
            save.Replace($"<{country.Tag}>", $"{Id(country.Tag)}");
        return save.ToString();
    }
}
