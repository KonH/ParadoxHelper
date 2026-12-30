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

        Assert.Equal((6000, "PLR:self:True SUB:subject:True"), (report.You.Total, Parties(report.You)));
        Assert.Equal("ALY", Assert.Single(report.YourAllies).Tag);
        Assert.Equal(["FOE", "WEK"], report.Targets.Select(target => target.Tag));
        var weak = report.Targets[1];
        Assert.Equal((500, 6500, 12.0, 0.92), (weak.Expected.Total, weak.WorstCase.Total, weak.StrengthRatio, weak.WorstCaseRatio));
        Assert.Equal("WEK:self:True PAL:alliance:False", Parties(weak.WorstCase));
        Assert.Equal(("Foeland", 2, 700.0), (report.Targets[0].Name, report.Targets[0].Locations, report.Targets[0].Manpower));
        Assert.Equal(new("ALY", "ALY", "alliance", null), Assert.Single(report.Blocked));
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
    public void Only_own_borders_and_those_of_own_subjects_make_neighbors()
    {
        fixture.DrawMap(["home_1 mid_1 rich_2 sea_1", "home_4 rich_3 rich_4 sea_1", "near_1 sea_1 sea_1 sea_1", "sea_1 sea_1 sea_1 sea_1", "home_2 rich_5 rich_6 sea_1"]);
        Add("PAL", ["mid_1"], 100);
        Add("FAR", ["rich_2"], 100);
        Add("SIB", ["rich_3"], 100);
        Add("OUT", ["rich_4"], 100);
        Add("TRB", ["rich_5"], 100);
        Add("BYS", ["rich_6"], 100);
        diplomacy.Add(Link("dependency", "PLR", "TRB", "tributary"));
        organizations.Add(WithPolicy(Organization("sect", null, "PLR", "PAL"), "crown_law", "unconditional_offense_policy"));
        diplomacy.Add(Link("dependency", "HRM", "PLR", "march"));
        diplomacy.Add(Link("dependency", "HRM", "SIB", "dominion"));

        var report = Compute();

        Assert.Contains(report.You.Parties, party => party.Tag == "PAL");
        Assert.Contains(report.You.Parties, party => party.Tag == "SIB");
        Assert.Equal(["FOE", "PAL"], report.Targets.Select(target => target.Tag).Order());
        Assert.DoesNotContain(report.Blocked, neighbor => neighbor.Tag is "FAR" or "OUT");
        Assert.DoesNotContain(Find(report, "PAL").YourSide!.Parties, party => party.Tag == "PAL");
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

        Assert.Equal("FOE:self:True VAS:subject:True DOM:subject:True", Parties(war.Expected));
        Assert.Equal(["DOM", "VAS"], war.SameWar.Select(country => country.Tag).Order());
    }

    [Fact]
    public void Union_partners_and_guarantors_join_even_when_they_are_your_allies()
    {
        Add("UNI", ["mid_1"], 100);
        organizations.Add(Organization("marriage_union", null, "UNI", "ALY"));
        organizations.Add(Organization("league", null, "UNI", "HRM"));
        organizations.Add(Organization("sect", null, "UNI", "FOE"));
        diplomacy.Add(Link("scripted_oneway", "HRM", "FOE", "guarantee"));
        diplomacy.Add(Link("scripted_oneway", "FOE", "UNI", "guarantee"));
        diplomacy.Add(Link("scripted_oneway", "FOE", "HRM", "food_access"));

        var report = Compute();

        var union = Find(report, "UNI");
        Assert.Equal("UNI:self:True ALY:marriage_union:True", Parties(union.Expected));
        Assert.True(union.Expected.Parties[1].YourAlly);
        Assert.Equal("UNI:self:True ALY:marriage_union:True FOE:guarantee:False", Parties(union.WorstCase));
        Assert.Equal(["league"], union.Unresolved);
        // A guarantee works in one direction.
        Assert.Equal("FOE:self:True HRM:guarantee:False", Parties(Find(report, "FOE").WorstCase));
    }

    [Fact]
    public void Union_partners_and_allies_of_a_defending_overlord_join()
    {
        Add("PAL", ["rich_2"], 600);
        diplomacy.Add(Link("dependency", "HRM", "FOE", "dominion"));
        organizations.Add(Organization("union", null, "HRM", "PAL"));
        Add("OTH", ["rich_3"], 700);
        diplomacy.Add(Link("scripted_mutual", "HRM", "OTH", "alliance"));

        var foe = Find(Compute(), "FOE");

        Assert.Equal("FOE:self:True HRM:overlord:True PAL:union:True", Parties(foe.Expected));
        Assert.Equal("OTH", foe.WorstCase.Parties[3].Tag);
        // The rule of the overlord's union forbids this war, but such wars happen in the saves.
        Assert.Equal(["union"], foe.PossiblyBlocked);
    }

    [Fact]
    public void Policies_of_an_organization_decide_who_joins()
    {
        Add("PAL", ["rich_2"], 600);
        Add("FED", ["mid_1"], 100);
        Add("OTH", ["rich_3"], 700);
        organizations.Add(WithPolicy(Organization("sect", null, "FOE", "HRM"), "mutual_defense_law", "assured_defense_policy"));
        organizations.Add(WithPolicy(Organization("sect", null, "FED", "HRM"), "mutual_defense_law", "no_defense_policy"));
        organizations.Add(WithPolicy(Organization("sect", null, "PLR", "PAL"), "mutual_offense_law", "assured_offense_policy"));
        organizations.Add(WithPolicy(Organization("sect", null, "PLR", "OTH"), "mutual_offense_law", "possible_offense_policy"));

        var report = Compute();

        Assert.Equal("FOE:self:True HRM:sect:True", Parties(Find(report, "FOE").Expected));
        Assert.Equal("FED:self:True", Parties(Find(report, "FED").WorstCase));
        Assert.Contains(report.You.Parties, party => party is { Tag: "PAL", Role: "sect", Certain: true });
        Assert.Contains(report.YourAllies, party => party is { Tag: "OTH", Role: "sect", Certain: false });
    }

    [Fact]
    public void Targets_that_the_game_forbids_are_blocked()
    {
        date = "1401.1.1";
        Add("COM", ["mid_1"], 100);
        Add("REB", ["mid_2"], 100);
        Add("VAS", ["other_1"], 100);
        Add("WAR", ["rich_2"], 100);
        Add("TRC", ["big_1"], 100);
        diplomacy.Add(Link("dependency", "WAR", "VAS", "dominion"));
        diplomacy.Add(Link("dependency", "HRM", "TRC", "dominion"));
        wars = $"{{ war_name=\"War\" all={{ {Participant("PLR", "Attacker")} {Participant("COM", "Attacker")} {Participant("WAR", "Defender")} }} }}\n"
            + $"{{ war_name=\"War\" has_civil_war=yes original_attacker=<REB> all={{ {Participant("REB", "Attacker").Replace("side=", "revolter=Yes side=")} {Participant("HRM", "Defender")} }} }}\n";
        relations = $"\t{Id("PLR")}={{ relations={{ {Id("HRM")}={{ last_war=1400.1.1 }} }} }}\n";

        var report = Compute();

        Assert.Equal(["FOE"], report.Targets.Select(target => target.Tag));
        var reasons = report.Blocked.ToDictionary(neighbor => neighbor.Tag, neighbor => neighbor.Reason);
        Assert.Equal(("fightingTogether", "revolter", "overlordAtWar", "truce"), (reasons["COM"], reasons["REB"], reasons["VAS"], reasons["TRC"]));
        Assert.Equal(new("1400.1.1", "1405.1.1", "1415.1.1", "HRM"), report.Blocked.Single(neighbor => neighbor.Tag == "TRC").Truce);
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

        Assert.Equal(["alliance", "overlord"], report.Blocked.Select(neighbor => neighbor.Reason));
        Assert.Contains(report.Warnings, warning => warning.Contains("is a subject of FOE (vassal)") && warning.Contains("is not allowed"));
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

    [Fact]
    public void Levies_and_mercenaries_count_and_levies_are_shown_apart()
    {
        var report = Compute(save => save
            .Replace("1={ type=peasants size=1 }", "1={ type=peasants size=100 } 2={ type=peasants size=200 }")
            .Replace("subunit_manager={ database={\n", "subunit_manager={ database={\n"
                + "101={ type=a_infantry owner=4 controller=5 strength=0.4 mercenary=7 }\n102={ type=a_villagers owner=5 controller=5 strength=0.6 levies={ 99 } }\n")
            .Replace("locations={ locations={", "provinces={ database={ 1={ owner=5 army_levies={ 5={ current=1 max=2 } } } } }\nlocations={ locations={")
            .Replace("8={ owner=5 }", "8={ owner=5 controller=5 control=1 population={ pops={ 1 } } }")
            .Replace("9={ owner=5 }", "9={ owner=5 controller=5 control=1 province=1 population={ pops={ 2 } } }"));

        var side = Assert.Single(report.Targets).Expected;

        Assert.Equal((3400, 600, 999, 1499, 4999), (side.Regulars, side.RaisedLevies, side.AvailableLevies, side.MaximumLevies, side.Total));
        var foe = Assert.Single(side.Parties);
        Assert.Equal((3400, 600, 999, 1499), (foe.Regulars, foe.RaisedLevies, foe.AvailableLevies, foe.MaximumLevies));
    }

    [Fact]
    public void Levies_being_raised_count_as_raised()
    {
        var report = Compute(save => save
            .Replace("1={ type=peasants size=1 }", "1={ type=peasants size=100 }")
            .Replace("locations={ locations={", "construction_manager={ database={ 1={ type=ARMY country=5 levy=yes army={ values={ RawStrength=0.3 } } } } }\nlocations={ locations={")
            .Replace("8={ owner=5 }", "8={ owner=5 controller=5 control=1 population={ pops={ 1 } } }"));

        var side = Assert.Single(report.Targets).Expected;

        Assert.Equal((300, 200, 500, 3500), (side.RaisedLevies, side.AvailableLevies, side.MaximumLevies, side.Total));
    }

    [Fact]
    public void Country_without_a_levy_estimate_is_marked_and_ranked_last()
    {
        Add("WEK", ["mid_1"], 100);
        Add("BIG", ["mid_2"], 9000);
        diplomacy.Add(Link("scripted_mutual", "WEK", "HRM", "alliance"));
        Add("VAS", ["rich_2"], 100);
        diplomacy.Add(Link("dependency", "ALY", "VAS", "dominion"));

        var names = fixture.Files.GetMap(fixture.Install).LocationNames.ToList();
        var report = Compute(save => save
            .Replace("country_name=\"HRM\"", "country_name=\"HRM\" researched_advances={ sept_advance=yes }")
            .Replace("country_name=\"PLR\"", "country_name=\"PLR\" researched_advances={ sept_advance=yes }")
            .Replace("1={ type=peasants size=1 }", "1={ type=peasants size=100 } 2={ type=peasants size=100 } 3={ type=peasants size=100 }")
            .Replace("country_name=\"VAS\"", "country_name=\"VAS\" researched_advances={ sept_advance=yes }")
            .Replace($"{names.IndexOf("rich_2") + 1}={{ owner=8 }}", $"{names.IndexOf("rich_2") + 1}={{ owner=8 controller=8 control=1 population={{ pops={{ 3 }} }} }}")
            .Replace($"{names.IndexOf("home_1") + 1}={{ owner=1 }}", $"{names.IndexOf("home_1") + 1}={{ owner=1 controller=1 control=1 population={{ pops={{ 1 }} }} }}")
            .Replace($"{names.IndexOf("rich_9") + 1}={{ owner=4 }}", $"{names.IndexOf("rich_9") + 1}={{ owner=4 controller=4 control=1 population={{ pops={{ 2 }} }} }}"));

        Assert.Equal(["FOE", "BIG", "WEK"], report.Targets.Select(target => target.Tag));
        Assert.Equal(["PLR"], report.You.LeviesUnknown);
        Assert.Null(report.You.Parties[0].AvailableLevies);
        Assert.Equal(0, report.You.Parties[1].AvailableLevies);
        Assert.Null(report.Targets[0].WorstCase.LeviesUnknown);
        Assert.Equal(2.0, report.Targets[0].StrengthRatio);

        var weak = report.Targets[2];
        Assert.Equal((60.0, null), (weak.StrengthRatio, weak.WorstCaseRatio));
        Assert.Null(weak.Expected.LeviesUnknown);
        Assert.Equal(["HRM"], weak.WorstCase.LeviesUnknown);
        Assert.Equal((9100, null, null), (weak.WorstCase.Total, weak.WorstCase.Parties[1].AvailableLevies, weak.WorstCase.Parties[1].MaximumLevies));
        Assert.Null(Assert.Single(report.YourAllies).AvailableLevies);
        Assert.Contains(report.Warnings, warning => warning.Contains("HRM, PLR, VAS") && warning.Contains("much larger levy"));
    }

    [Fact]
    public void Defensive_treaties_do_not_help_an_attack()
    {
        diplomacy.Add(Link("scripted_oneway", "HRM", "PLR", "guarantee"));
        diplomacy.Add(Link("scripted_mutual", "FOE", "HRM", "crown_pact"));
        Add("PAK", ["rich_2"], 100);
        diplomacy.Add(Link("scripted_mutual", "PLR", "PAK", "crown_pact"));
        Add("VAS", ["rich_3"], 300);
        diplomacy.Add(Link("dependency", "ALY", "VAS", "dominion"));

        var report = Compute();

        Assert.Equal(["ALY:alliance:4300"], report.YourAllies.Select(party => $"{party.Tag}:{party.Role}:{party.Regulars}"));
        Assert.Equal("FOE:self:True HRM:crown_pact:False", Parties(Assert.Single(report.Targets).WorstCase));
    }

    [Fact]
    public void Your_side_never_defends_the_target()
    {
        diplomacy.Add(Link("scripted_oneway", "PLR", "FOE", "guarantee"));
        diplomacy.Add(Link("scripted_oneway", "SUB", "FOE", "guarantee"));
        organizations.Add(Organization("marriage_union", null, "FOE", "SUB"));

        Assert.Equal("FOE:self:True", Parties(Assert.Single(Compute().Targets).WorstCase));
    }

    [Fact]
    public void Subjects_of_your_overlord_are_blocked()
    {
        diplomacy.Add(Link("dependency", "HRM", "PLR", "tributary"));
        diplomacy.Add(Link("dependency", "HRM", "FOE", "tributary"));

        Assert.Equal("sameOverlord", Compute().Blocked.Single(neighbor => neighbor.Tag == "FOE").Reason);

        diplomacy[3] = Link("dependency", "FOE", "HRM", "march");
        Assert.Equal("overlord", Compute().Blocked.Single(neighbor => neighbor.Tag == "FOE").Reason);
    }

    [Fact]
    public void Conditional_rules_follow_their_branch()
    {
        Add("CLI", ["rich_2"], 100);
        diplomacy.Add(Link("dependency", "HRM", "FOE", "client"));
        diplomacy.Add(Link("dependency", "FOE", "CLI", "client"));

        Assert.Equal("FOE:self:True HRM:overlord:True", Parties(Assert.Single(Compute().Targets).WorstCase));
        var marked = Compute(save => save.Replace("country_name=\"PLR\"", "country_name=\"PLR\" variables={ data={ { flag=truce_breaker data={ type=boolean identity=1 } } } }"));
        Assert.Equal("FOE:self:True", Parties(Assert.Single(marked.Targets).WorstCase));
    }

    [Fact]
    public void Treaties_and_organizations_that_forbid_a_war_block_the_target()
    {
        Add("PAK", ["mid_1"], 100);
        Add("UNI", ["mid_2"], 100);
        Add("VAS", ["other_1"], 100);
        Add("OWN", ["big_1"], 100);
        diplomacy.Add(Link("scripted_mutual", "PAK", "PLR", "crown_pact"));
        organizations.Add(Organization("union", null, "UNI", "ALY"));
        organizations.Add(Organization("union", null, "PLR", "HRM", "OWN"));
        diplomacy.Add(Link("dependency", "HRM", "VAS", "dominion"));
        organizations.Add(Organization("league", null, "PLR", "FOE"));

        var report = Compute();

        var reasons = report.Blocked.ToDictionary(neighbor => neighbor.Tag, neighbor => neighbor.Reason);
        Assert.Equal(("crown_pact", "union", "union", "union"), (reasons["PAK"], reasons["UNI"], reasons["VAS"], reasons["OWN"]));
        Assert.Equal(["league"], Assert.Single(report.Targets).PossiblyBlocked);
    }

    [Fact]
    public void Emperor_can_be_called_against_outsiders_and_brings_his_allies()
    {
        Add("PAL", ["rich_2"], 600);
        Add("OTH", ["rich_3"], 700);
        Add("FAC", ["mid_1"], 100);
        organizations.Add(With(Organization("hre", null, "FOE", "FAC", "HRM", "OTH"), "leader=<HRM>"));
        organizations.Add(Organization("faction", null, "FAC"));
        diplomacy.Add(Link("scripted_mutual", "HRM", "PAL", "alliance"));

        var report = Compute();

        var foe = Find(report, "FOE");
        Assert.Equal("FOE:self:True", Parties(foe.Expected));
        Assert.Equal("FOE:self:True HRM:hre:False PAL:alliance:False", Parties(foe.WorstCase));
        Assert.Empty(foe.Unresolved);
        Assert.Equal("FAC:self:True", Parties(Find(report, "FAC").WorstCase));

        organizations[0] = With(Organization("hre", null, "PLR", "FOE", "HRM"), "leader=<HRM>");
        Assert.Equal("FOE:self:True", Parties(Find(Compute(), "FOE").WorstCase));

        organizations[0] = WithPolicy(organizations[0], "peace_law", "internal_peace_policy");
        Assert.Equal("hre", Compute().Blocked.Single(neighbor => neighbor.Tag == "FOE").Reason);
    }

    [Theory]
    [InlineData("", "FOE:self:True HRM:hre:True")]
    [InlineData("variables={ data={ { flag=protection_disabled data={ type=boolean identity=1 } } } }", "FOE:self:True")]
    public void Emperor_always_defends_a_free_city_while_protection_is_on(string variables, string expected)
    {
        organizations.Add(With(Organization("hre", null, "PLR", "FOE", "HRM"), $"leader=<HRM> countries_with_special_status_v2={{ free_city={{ <FOE> }} }} {variables}"));

        Assert.Equal(expected, Parties(Assert.Single(Compute().Targets).Expected));
    }

    [Fact]
    public void Every_organization_with_a_target_follows_its_own_rule()
    {
        Add("OTH", ["mid_1"], 100);
        Add("PAL", ["rich_2"], 600);
        organizations.Add(Organization("crusade", "HRM", "OTH", "PAL"));
        organizations.Add(Organization("crusade", "FOE", "PLR", "ALY"));
        organizations.Add(Organization("crusade", "PLR", "HRM"));

        var report = Compute();

        var other = Find(report, "OTH");
        Assert.Equal("OTH:self:True", Parties(other.WorstCase));
        Assert.Empty(other.Unresolved);
        Assert.Null(other.YourSide);
        var foe = Find(report, "FOE");
        Assert.Equal("PLR:self:True SUB:subject:True ALY:crusade:True", Parties(foe.YourSide!));
        Assert.Equal(3.33, foe.StrengthRatio);
        Assert.Equal(["HRM"], report.CoalitionAgainstYou.Select(country => country.Tag));
    }

    [Fact]
    public void Help_against_one_target_changes_its_rank()
    {
        Add("WEK", ["mid_1"], 2500);
        organizations.Add(Organization("pact", "FOE", "PLR", "HRM"));
        organizations.Add(Organization("summons", "WEK", "PLR", "HRM"));

        var report = Compute();

        Assert.Equal(["FOE", "WEK"], report.Targets.Select(target => target.Tag));
        Assert.Equal("PLR:self:True SUB:subject:True HRM:pact:False", Parties(report.Targets[0].YourSide!));
        Assert.Null(report.Targets[0].YourAllies);
        Assert.Equal(["ALY"], report.YourAllies.Select(party => party.Tag));
        Assert.Equal("HRM:summons:False", Parties(report.Targets[1].YourAllies!));

        diplomacy.Add(Link("dependency", "WEK", "FOE", "dominion"));
        organizations.RemoveAt(0);
        organizations[0] = Organization("summons", "FOE", "PLR", "HRM");
        report = Compute();
        Assert.Equal("HRM:summons:False", Parties(Find(report, "FOE").YourAllies!));
        Assert.Null(Find(report, "WEK").YourAllies);

        diplomacy.Add(Link("scripted_oneway", "HRM", "FOE", "guarantee"));
        Assert.Null(Find(Compute(), "FOE").YourAllies);
    }

    [Fact]
    public void Members_stay_out_when_the_casus_belli_of_their_organization_is_forbidden()
    {
        organizations.Add(Organization("movement", "FOE", "PLR", "HRM"));

        Assert.Null(Assert.Single(Compute().Targets).YourSide);

        Add("OVR", ["rich_2"], 100);
        diplomacy.Add(Link("dependency", "OVR", "PLR", "tributary"));
        Assert.Equal("PLR:self:True SUB:subject:True HRM:movement:False", Parties(Assert.Single(Compute().Targets).YourSide!));
    }

    [Fact]
    public void Partners_held_back_by_an_unknown_condition_differ_from_allies()
    {
        organizations.Add(WithPolicy(Organization("sect", null, "PLR", "HRM"), "crown_law", "conditional_offense_policy"));
        Add("PAL", ["rich_2"], 100);
        organizations.Add(WithPolicy(Organization("sect", null, "PLR", "PAL"), "crown_law", "conditional_call_policy"));

        Assert.Equal(["HRM:True", "PAL:False", "ALY:False"], Compute().YourAllies.Select(party => $"{party.Tag}:{party.UnknownCondition}"));
    }

    [Fact]
    public void Newer_policy_replaces_an_older_one()
    {
        organizations.Add(With(Organization("sect", null, "PLR", "HRM"),
            "implemented_laws={ crown_law={ date=1395.1.1 object=no_offense_policy } mutual_offense_law={ date=1390.1.1 object=assured_offense_policy } }"));

        Assert.Equal("PLR:self:True SUB:subject:True", Parties(Compute().You));

        organizations[0] = organizations[0].Replace("1395.1.1", "1385.1.1");
        Assert.Equal("PLR:self:True SUB:subject:True HRM:sect:True", Parties(Compute().You));
    }

    [Fact]
    public void Policy_and_status_decide_whether_a_member_may_be_attacked()
    {
        var crown = With(Organization("crown", null, "PLR", "FOE"), "countries_with_special_status_v2={ senior={ <FOE> } }");
        organizations.Add(crown);

        Assert.Equal("crown", Compute().Blocked.Single(neighbor => neighbor.Tag == "FOE").Reason);

        organizations[0] = WithPolicy(crown, "crown_law", "seniority_policy");
        Assert.Equal("FOE", Assert.Single(Compute().Targets).Tag);

        organizations[0] = organizations[0].Replace("senior={ <FOE> }", "senior={ <PLR> }");
        Assert.Equal("crown", Compute().Blocked.Single(neighbor => neighbor.Tag == "FOE").Reason);
    }

    [Fact]
    public void Timed_modifier_of_an_organization_counts()
    {
        organizations.Add(With(Organization("hre", null, "PLR", "FOE"), "timed_modifiers={ timed_modifiers={ { modifier=truce_of_god date=1401.1.1 } } }"));

        Assert.Equal("hre", Compute().Blocked.Single(neighbor => neighbor.Tag == "FOE").Reason);
    }

    [Fact]
    public void Special_status_can_allow_a_subject_to_declare_wars()
    {
        diplomacy.Add(Link("dependency", "HRM", "PLR", "lordship"));
        organizations.Add(Organization("sect", null, "PLR", "FOE"));

        Assert.Contains(Compute().Warnings, warning => warning.Contains("is not allowed"));

        organizations[0] = With(organizations[0], "countries_with_special_status_v2={ lieutenant={ <PLR> } }");
        Assert.Contains(Compute().Warnings, warning => warning.Contains("it may declare wars"));
    }

    [Fact]
    public void Targets_with_unknown_levies_stay_listed_past_the_limit()
    {
        var names = fixture.Files.GetMap(fixture.Install).LocationNames.ToList();
        var others = names.Where(name => name.StartsWith("rich_") && name is not ("rich_1" or "rich_9")).Concat(["mid_1", "mid_2", "mid_3"]).ToArray();
        fixture.DrawMap(["home_1 " + string.Join(" home_1 ", others) + " near_1"]);
        for (var index = 0; index < others.Length; index++)
            Add($"T{index:00}", [others[index]], 100 + index);

        var report = Compute(save => save
            .Replace("country_name=\"FOE\"", "country_name=\"FOE\" researched_advances={ sept_advance=yes }")
            .Replace("1={ type=peasants size=1 }", "1={ type=peasants size=100 }")
            .Replace("8={ owner=5 }", "8={ owner=5 controller=5 control=1 population={ pops={ 1 } } }"));

        Assert.Equal((13, 1, "FOE"), (report.Targets.Count, report.TargetsOmitted, report.Targets[^1].Tag));
    }

    [Fact]
    public void Grouped_neighbors_keep_their_own_facts()
    {
        date = "1406.1.1";
        Add("VAS", ["near_3"], 100);
        diplomacy.Add(Link("dependency", "FOE", "VAS", "dominion"));
        diplomacy.Add($"\tcasus_belli={{ first={Id("PLR")} second={Id("VAS")} named_targets={{ {{ flag=casus_belli target={{ type=casus_belli object=cb_claim }} }} }} }}\n");
        organizations.Add(Organization("league", null, "VAS", "HRM"));
        Add("PAL", ["rich_2"], 100);
        organizations.Add(Organization("union", null, "FOE", "PAL"));
        relations = $"\t{Id("PLR")}={{ relations={{ {Id("VAS")}={{ last_war=1400.1.1 }} }} }}\n";

        var war = Assert.Single(Compute().Targets);

        var vassal = Assert.Single(war.SameWar);
        Assert.Equal(("VAS", new Eu5Contact(1, 0, true), "1415.1.1"), (vassal.Tag, vassal.Contact, vassal.PossibleTruce?.EndsNotAfter));
        Assert.Equal("cb_claim", Assert.Single(vassal.CasusBelli).Type);
        Assert.Equal(["league"], vassal.Unresolved);
        Assert.Equal(["union"], vassal.PossiblyBlocked);
    }

    [Fact]
    public void Subjects_that_may_be_called_or_are_exempt_are_not_certain_helpers()
    {
        Add("CIT", ["mid_1"], 100);
        Add("OAT", ["rich_2"], 100);
        Add("AUT", ["rich_3"], 100);
        diplomacy.Add(Link("dependency", "HRM", "CIT", "free_city"));
        diplomacy.Add(Link("dependency", "FOE", "OAT", "oath"));
        diplomacy.Add(Link("dependency", "FOE", "AUT", "vassal"));
        diplomacy.Add(Link("scripted_oneway", "PLR", "SUB", "scutage"));

        var report = Compute(save => save.Replace("country_name=\"AUT\"", "country_name=\"AUT\" government={ implemented_reforms={ { object=autonomous_reform } } }"));

        Assert.Equal("PLR:self:True", Parties(report.You));
        Assert.Equal("CIT:self:True", Parties(Find(report, "CIT").Expected));
        Assert.Equal("CIT:self:True HRM:overlord:False", Parties(Find(report, "CIT").WorstCase));
        Assert.Equal("FOE:self:True", Parties(Find(report, "FOE").Expected));
        Assert.Equal("FOE:self:True OAT:subject:False", Parties(Find(report, "FOE").WorstCase));
    }

    [Fact]
    public void Overlord_joins_the_attack_of_a_march()
    {
        diplomacy.Add(Link("dependency", "FOE", "PLR", "march"));

        var report = Compute(save => save.Replace("country_name=\"PLR\"", "country_name=\"PLR\" timed_modifiers={ timed_modifiers={ { modifier=disarmed date=1401.1.1 } } }"));

        Assert.Equal("PLR:self:True SUB:subject:True FOE:overlord:True", Parties(report.You));
        Assert.Equal("overlord", report.Blocked.Single(neighbor => neighbor.Tag == "FOE").Reason);
        Assert.Contains(report.Warnings, warning => warning.Contains("(march); it may declare wars"));
        Assert.Contains(report.Warnings, warning => warning.Contains("blocks the country from declaring war"));    }

    [Theory]
    [InlineData("near_1", "Nearburg")]
    [InlineData("ALIAS", "Midtown")]
    [InlineData("BROKEN", "BROKEN")]
    public void Names_of_locations_and_aliases_are_resolved(string key, string name) =>
        Assert.Equal(name, Assert.Single(Compute(save => save.Replace("\"FOE\"", $"\"{key}\"")).Targets).Name);

    [Fact]
    public void Missing_data_is_reported_and_the_later_end_of_a_war_counts()
    {
        date = "1406.1.1";
        Add("BNK", [], 100);
        diplomacy.Add(Link("scripted_mutual", "FOE", "BNK", "alliance"));
        relations = $"\t{Id("PLR")}={{ relations={{ {Id("FOE")}={{ last_war=1399.1.1 }} }} }}\n\t{Id("FOE")}={{ relations={{ {Id("PLR")}={{ last_war=1400.1.1 }} }} }}\n";

        var report = Compute(save => save.Replace("currency_data={ manpower=0.7 }", ""));

        var foe = Assert.Single(report.Targets);
        Assert.Null(foe.Manpower);
        Assert.Equal("1400.1.1", foe.PossibleTruce?.LastWarEnded);
        Assert.Equal("FOE:self:True", Parties(foe.WorstCase));
        Assert.Contains(report.Warnings, warning => warning.Contains("own no locations") && warning.EndsWith("BNK."));
        Assert.Contains("missing its subject type", Assert.ThrowsAny<Exception>(() => Compute(save => save.Replace("object=vassal", "unused=vassal"))).Message);
    }

    private static Eu5EnemyTarget Find(Eu5EnemyReport report, string tag) => report.Targets.Single(target => target.Tag == tag);

    private static string Parties(Eu5WarSide side) => Parties(side.Parties);

    private static string Parties(IEnumerable<Eu5WarParty> parties) => string.Join(' ', parties.Select(party => $"{party.Tag}:{party.Role}:{party.Certain}"));

    private void Add(string tag, string[] locations, int regulars) => countries.Add((tag, locations, regulars));

    private int Id(string tag) => countries.FindIndex(country => country.Tag == tag) + 1;

    /// <summary>Tags are replaced by ids when the save is written.</summary>
    private static string Link(string kind, string first, string second, string type) =>
        $"\t{kind}={{ first=<{first}> second=<{second}> named_targets={{ {{ flag=type target={{ type=type object={type} }} }} }} }}\n";

    private static string Organization(string type, string? target, params string[] members) =>
        $"{{ type={type} map_color=rgb {{ 1 2 3 }} {(target is null ? "" : $"target=<{target}> ")}all_members={{ {string.Join(' ', members.Select(member => $"<{member}>"))} }} }}";

    private static string WithPolicy(string organization, string law, string policy) =>
        With(organization, $"implemented_laws={{ {law}={{ date=1390.1.1 object={policy} }} }}");

    private static string With(string organization, string fields) => $"{{ {fields} {organization[1..]}";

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
