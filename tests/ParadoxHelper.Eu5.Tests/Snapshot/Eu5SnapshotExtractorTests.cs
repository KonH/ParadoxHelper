using ParadoxHelper.Eu5.Clausewitz;
using ParadoxHelper.Eu5.Snapshot;

namespace ParadoxHelper.Eu5.Tests.Snapshot;

public sealed class Eu5SnapshotExtractorTests
{
    [Fact]
    public void Army_counts_current_strength_of_regulars_levies_and_hired_mercenaries()
    {
        var text = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Snapshot", "Fixtures", "levies.eu5"));
        var snapshot = new Eu5SnapshotExtractor().Extract(new StringReader(text));

        // A regiment without strength has 1000 men; ships and prisoners do not count.
        Assert.Equal(new Eu5Army(1250, 600, 400), snapshot.Player.Military.Army);
        var others = snapshot.OtherCountries.ToDictionary(country => country.Tag, country => country.Army);
        Assert.Equal(new Eu5Army(700, 300, 0), others["HRD"]);
        Assert.Equal(new Eu5Army(0, 0, 0), others["TRB"]);

        Assert.Null(new Eu5SnapshotExtractor().Extract(new StringReader(text.Replace("subunit_manager=", "unused="))).Player.Military.Army);
    }

    [Fact]
    public void People_are_counted_in_heads()
    {
        var player = new Eu5SnapshotExtractor().Extract(File.OpenText(
            Path.Combine(AppContext.BaseDirectory, "Snapshot", "Fixtures", "levies.eu5"))).Player;

        Assert.Equal(434_250, player.Population);
        Assert.Equal((1396, 20_429), (player.Military.Manpower, player.Military.MaxManpower));
        Assert.Equal((500, 750), (player.Military.Sailors, player.Military.MaxSailors));
    }

    [Fact]
    public void Extracts_player_from_tags_and_played_country()
    {
        var snapshot = Extract("mini_save.eu5");
        Assert.Equal(Eu5SnapshotExtractor.SchemaVersion, snapshot.SchemaVersion);
        Assert.Equal("1530.4.1", snapshot.Metadata.Date);
        Assert.Equal("1.4.7", snapshot.Metadata.GameVersion);
        Assert.Equal("Velikiy Novgorod", snapshot.Metadata.PlayerName);
        Assert.False(snapshot.Metadata.Ironman);
        Assert.Equal("NOV", snapshot.Player.Tag);
        Assert.Equal(2020, snapshot.Player.CountryId);
        Assert.Equal("republic", snapshot.Player.Government.Type);
        Assert.Contains("veche_republic", snapshot.Player.Government.Reforms);
        Assert.Equal(16883848, snapshot.Player.Government.Regent?.CharacterId);
        Assert.Equal("name_alexis", snapshot.Player.Government.Regent?.FirstName);
        Assert.Null(snapshot.Player.Government.Ruler);
        Assert.Equal(100, snapshot.Player.Government.GovernmentPower);
        Assert.Equal("catholic", snapshot.Player.Religion);
        Assert.Equal("novgorodian", snapshot.Player.Culture);
        Assert.Equal(197468.6, snapshot.Player.Finances.Treasury);
        Assert.Equal(383.7, snapshot.Player.Finances.Income);
        Assert.Contains(snapshot.Player.Finances.IncomeBreakdown, e => e.Name == "last_months_tax_income");
        Assert.Contains(snapshot.Player.Finances.MaintenanceBreakdown, e => e.Name == "ArmyMaintenance");
        Assert.Equal(12.5, snapshot.Player.Finances.Debt);
        Assert.Equal(2, snapshot.Player.LocationCount);
        Assert.Equal(2, snapshot.Player.Military.UnitCount);
    }

    [Fact]
    public void Formed_country_tag_comes_from_tags_not_original_tag()
    {
        var snapshot = Extract("mini_save.eu5");
        Assert.Contains(snapshot.OtherCountries, c => c.Tag == "GBR" && c.CountryId == 289);
        Assert.DoesNotContain(snapshot.OtherCountries, c => c.Tag == "ENG");
        Assert.DoesNotContain(snapshot.OtherCountries, c => c.Tag == "DUMMY");
        Assert.All(snapshot.OtherCountries, c => Assert.True(c.LocationCount > 0));
    }

    [Fact]
    public void Keys_the_game_leaves_out_of_a_written_block_are_zero()
    {
        var snapshot = ExtractPlayer("currency_data={ gold=5 stability=30 } economy={ expense=2 } owned_locations={ 1 }",
            "loan_manager={ database={ 1={ borrower=2 amount=9 } 2=none } }");

        var player = snapshot.Player;
        Assert.Equal(5, player.Finances.Treasury);
        Assert.Equal(30, player.Stability);
        Assert.Equal(0, player.Finances.Inflation);
        Assert.Equal(2, player.Finances.Expenses);
        Assert.Equal(0, player.Finances.Debt);
        Assert.Equal(0, player.Prestige);
        Assert.Equal(0, player.Government.GovernmentPower);
        Assert.Equal(0, player.Military.Manpower);
        Assert.Equal(0, player.Military.MaxManpower);
        Assert.Equal(0, player.Military.Sailors);
        Assert.Equal(0, player.Military.MaxSailors);
        Assert.Equal(0, player.Military.WarExhaustion);
    }

    [Fact]
    public void Empty_loan_database_means_no_debt()
    {
        var finances = ExtractPlayer("owned_locations={ 1 }", "loan_manager={ database={ } }").Player.Finances;

        Assert.Equal(0, finances.Debt);
        Assert.Equal(0, finances.LoanCount);
    }

    [Fact]
    public void Keys_without_proven_zero_meaning_stay_unknown()
    {
        var player = ExtractPlayer("""
            currency_data={ prestige=5 } economy={ coin_minting=0.281 } owned_locations={ 1 }
            last_months_subject_tax=0.5 last_month_maintenance={ CourtMaintenance=0.1 }
            """).Player;

        Assert.Null(player.Finances.Treasury);
        Assert.Null(player.Stability);
        Assert.Null(player.Finances.Income);
        Assert.Null(player.Finances.Expenses);
    }

    [Theory]
    [InlineData("", "")]
    [InlineData("currency_data=none economy=none", "loan_manager=none")]
    [InlineData("currency_data=none", "loan_manager={ }")]
    [InlineData("", "loan_manager={ database=none }")]
    public void Values_of_a_missing_block_stay_unknown(string country, string sections)
    {
        var player = ExtractPlayer(country + " owned_locations={ 1 }", sections).Player;

        Assert.Null(player.Finances.Treasury);
        Assert.Null(player.Finances.Income);
        Assert.Null(player.Finances.Expenses);
        Assert.Null(player.Finances.Debt);
        Assert.Null(player.Finances.LoanCount);
        Assert.Null(player.Finances.Inflation);
        Assert.Null(player.Prestige);
        Assert.Null(player.Government.GovernmentPower);
        Assert.Equal(new Eu5Military(0, 0), player.Military);
        Assert.Null(player.Population);
    }

    [Theory]
    [InlineData("loan_manager={ { borrower=1 amount=9 } }")]
    [InlineData("loan_manager={ database={ { borrower=1 amount=9 } } }")]
    [InlineData("loan_manager={ database={ 9 } }")]
    [InlineData("loan_manager={ database={ 1=9 } }")]
    [InlineData("loan_manager={ database={ bad_id=none } }")]
    [InlineData("loan_manager={ database={ 1={ borrower=1 amount=9 } 1=none } }")]
    [InlineData("loan_manager={ database={ 1=none 1={ borrower=1 amount=9 } } }")]
    [InlineData("loan_manager={ database={ 1={ borrower=1 amount=9 amount=5 } } }")]
    [InlineData("loan_manager={ database={ bad_id={ borrower=1 amount=9 } } }")]
    [InlineData("loan_manager={ database={ 1={ borrower=1 amount=9 } 1={ borrower=1 amount=9 } } }")]
    [InlineData("loan_manager={ database={ } database={ 1={ borrower=1 amount=9 } } }")]
    [InlineData("loan_manager={ database={ } } loan_manager=none")]
    public void Malformed_loan_database_throws(string sections)
    {
        var error = Assert.Throws<ClausewitzParseException>(() => ExtractPlayer("owned_locations={ 1 }", sections));
        Assert.Contains("loan", error.Message);
    }

    [Fact]
    public void Written_maximum_is_kept_without_currency_data()
    {
        var military = ExtractPlayer("max_manpower=4 owned_locations={ 1 }").Player.Military;

        Assert.Equal(4000, military.MaxManpower);
        Assert.Null(military.MaxSailors);
    }

    [Fact]
    public void Malformed_currency_data_throws()
    {
        var error = Assert.Throws<ClausewitzParseException>(() => ExtractPlayer("currency_data=7"));
        Assert.Contains("currency_data", error.Message);
    }

    [Fact]
    public void Market_supply_and_demand_left_out_by_the_game_are_zero()
    {
        var snapshot = ExtractPlayer("capital=7 owned_locations={ 7 }", """
            market_manager={ database={ 3={ goods={ fur={ price=2 } } } } }
            locations={ locations={ 7={ market=3 } } }
            """);

        var good = Assert.Single(snapshot.Market!.Goods);
        Assert.Equal((0d, 0d), (good.Supply, good.Demand));
    }

    private static Eu5Snapshot ExtractPlayer(string country, string sections = "")
    {
        var text = $$"""
            SAV0300
            metadata={ date=1.1.1 version="1" playthrough_name=x playthrough_id=y save_label=z player_country_name=Pisa }
            countries={ tags={ 1=PIS } database={ 1={ {{country}} } } }
            {{sections}}
            played_country={ country=1 }
            """;
        using var reader = new StringReader(text);
        return new Eu5SnapshotExtractor().Extract(reader);
    }

    [Fact]
    public void Player_tag_comes_from_tags_not_original_tag()
    {
        const string text = """
            SAV0300
            metadata={ date=1.1.1 version="1" playthrough_name=x playthrough_id=y save_label=z player_country_name=Britain flag="ENG={}" }
            countries={ tags={ 289=GBR } database={ 289={ original_tag=ENG owned_locations={ 1 } } } }
            played_country={ country=289 }
            """;
        using var reader = new StringReader(text);
        var snapshot = new Eu5SnapshotExtractor().Extract(reader);
        Assert.Equal("GBR", snapshot.Player.Tag);
        Assert.Equal(289, snapshot.Player.CountryId);
    }

    [Fact]
    public void Diplomacy_wars_estates_and_market()
    {
        var snapshot = Extract("mini_save.eu5");
        Assert.Equal("SWE", Assert.Single(snapshot.Diplomacy.Rivals).Tag);
        Assert.Equal("SWE", Assert.Single(snapshot.Diplomacy.Allies).Tag);
        Assert.Equal("vassal", Assert.Single(snapshot.Diplomacy.Subjects).SubjectType);
        var relation = Assert.Single(snapshot.Diplomacy.Relations);
        Assert.Equal(7, relation.TimedOpinion);
        Assert.Equal("friendly", relation.Disposition);
        Assert.True(snapshot.OtherCountries.Single(c => c.Tag == "SWE").AtWar);
        Assert.False(snapshot.OtherCountries.Single(c => c.Tag == "GBR").AtWar);

        var war = Assert.Single(snapshot.Wars);
        Assert.Equal("NORMAL_WAR_NAME", war.Name);
        Assert.Equal("NOV", war.OriginalAttackerTag);
        Assert.Equal("SWE", war.OriginalDefenderTag);
        Assert.Equal(11, war.AttackerScore);
        Assert.Equal(25, war.DefenderScore);
        Assert.DoesNotContain(war.Participants, p => p.Status != "Active");
        var nov = war.Participants.Single(p => p.Tag == "NOV");
        Assert.Equal(277.47686 + 1.11744 + 1, nov.Participation);
        Assert.Contains(nov.Score, s => s.Name == "Combat");

        Assert.Single(snapshot.Estates);
        Assert.Equal("nobles_estate", snapshot.Estates[0].Type);
        Assert.Equal(0.5, snapshot.Estates[0].Satisfaction);

        Assert.NotNull(snapshot.Market);
        Assert.Equal(3, snapshot.Market.MarketId);
        Assert.Equal(0.01163, snapshot.Market.FoodPrice);
        Assert.Contains(snapshot.Market.Goods, g => g.Name == "clay" && g.Price == 0.35348);
        Assert.Contains(snapshot.Player.ProducedGoods, g => g.Name == "fur");
    }

    [Fact]
    public void Monarchy_ruler_and_coa_flag_still_resolve_played_country()
    {
        var snapshot = Extract("monarchy_player.eu5");
        Assert.Equal("SWE", snapshot.Player.Tag);
        Assert.Equal(3, snapshot.Player.CountryId);
        Assert.Equal("monarchy", snapshot.Player.Government.Type);
        Assert.Equal(5, snapshot.Player.Government.Ruler?.CharacterId);
        Assert.Equal("name_gustav", snapshot.Player.Government.Ruler?.FirstName);
        Assert.Equal("Vasa", snapshot.Player.Government.Ruler?.LastName);
        Assert.Null(snapshot.Player.Government.Regent);
        Assert.False(snapshot.Metadata.Ironman);
    }

    [Theory]
    [InlineData("metadata={ ironman=yes }", true)]
    [InlineData("metadata={ ironman=no }", false)]
    [InlineData("metadata={ date=1.1.1 } ironman_manager={ date=1.1.1 storage=local }", false)]
    [InlineData("ironman_manager={ date=1.1.1 storage=local }", null)]
    [InlineData("metadata=none", null)]
    public void Ironman_comes_from_metadata_and_is_unknown_without_it(string head, bool? expected)
    {
        var text = $"SAV0300\n{head}\ncountries={{ tags={{ 1=AAA }} database={{ 1={{ }} }} }}\nplayed_country={{ country=1 }}";
        var snapshot = new Eu5SnapshotExtractor().Extract(new StringReader(text));
        Assert.Equal(expected, snapshot.Metadata.Ironman);
    }

    [Fact]
    public void Coa_flag_that_matches_another_tag_still_reads_player_relations()
    {
        const string text = """
            SAV0300
            metadata={ date=1.1.1 version="1" playthrough_name=x playthrough_id=y save_label=z player_country_name=China flag="YUA={}" }
            countries={ tags={ 1=CHI 2=YUA } database={ 1={ owned_locations={ 1 } } 2={ owned_locations={ 2 } } } }
            diplomacy_manager={
            	1={
            		rivals_2={ list={ { country=2 } } }
            		relations={ 2={ disposition=hostile timed_biases={ Opinion={ { value=4 } } } } }
            	}
            	2={ relations={ 1={ disposition=neutral } } }
            }
            played_country={ country=1 }
            """;
        using var reader = new StringReader(text);
        var snapshot = new Eu5SnapshotExtractor().Extract(reader);
        Assert.Equal("CHI", snapshot.Player.Tag);
        var relation = Assert.Single(snapshot.Diplomacy.Relations);
        Assert.Equal("YUA", relation.Tag);
        Assert.Equal("hostile", relation.Disposition);
        Assert.Equal(4, relation.TimedOpinion);
    }

    [Fact]
    public void Missing_tag_throws()
    {
        const string text = """
            SAV0300
            metadata={ date=1.1.1 version="1" playthrough_name=x playthrough_id=y save_label=z player_country_name=n flag="JAP_monarchy={}" }
            countries={ tags={ 1=NOV } database={ 2020={ owned_locations={ 1 } } } }
            played_country={ country=2020 }
            """;
        using var reader = new StringReader(text);
        var ex = Assert.Throws<ClausewitzParseException>(() => new Eu5SnapshotExtractor().Extract(reader));
        Assert.Contains("countries.tags", ex.Message);
    }

    [Fact]
    public void Non_numeric_named_amount_throws_without_desync()
    {
        const string text = """
            SAV0300
            metadata={ date=1.1.1 version="1" playthrough_name=x playthrough_id=y save_label=z player_country_name=n flag="NOV={}" }
            countries={
            	tags={ 1=NOV }
            	database={
            		1={
            			last_month_maintenance={ ArmyMaintenance={ nested=1 } }
            			owned_locations={ 1 }
            		}
            	}
            }
            played_country={ country=1 }
            """;
        using var reader = new StringReader(text);
        var ex = Assert.Throws<ClausewitzParseException>(() => new Eu5SnapshotExtractor().Extract(reader));
        Assert.Contains("ArmyMaintenance", ex.Message);
    }

    [Fact]
    public void Enemies_list_without_war_is_not_at_war()
    {
        const string text = """
            SAV0300
            metadata={ date=1.1.1 version="1" playthrough_name=x playthrough_id=y save_label=z player_country_name=n flag="NOV={}" }
            countries={ tags={ 1=NOV 2=TUR } database={ 1={ owned_locations={ 1 } } 2={ owned_locations={ 2 } } } }
            diplomacy_manager={ 1={ enemies={ 2 } } }
            played_country={ country=1 }
            """;
        using var reader = new StringReader(text);
        var snapshot = new Eu5SnapshotExtractor().Extract(reader);
        Assert.Empty(snapshot.Wars);
        Assert.False(Assert.Single(snapshot.OtherCountries).AtWar);
    }

    [Fact]
    public void Missing_loan_borrower_throws()
    {
        const string text = """
            SAV0300
            metadata={ date=1.1.1 version="1" playthrough_name=x playthrough_id=y save_label=z player_country_name=n flag="NOV={}" }
            loan_manager={ database={ 1={ amount=1 } } }
            countries={ tags={ 1=NOV } database={ 1={ owned_locations={ 1 } } } }
            played_country={ country=1 }
            """;
        using var reader = new StringReader(text);
        var ex = Assert.Throws<ClausewitzParseException>(() => new Eu5SnapshotExtractor().Extract(reader));
        Assert.Contains("borrower", ex.Message);
    }

    [Fact]
    public void Scalar_war_name_from_1_4_10_save_extracts()
    {
        var snapshot = Extract("war_name_shapes.eu5");
        Assert.Equal("1.4.10", snapshot.Metadata.GameVersion);
        Assert.Equal("VEN", snapshot.Player.Tag);
        var war = Assert.Single(snapshot.Wars);
        Assert.Equal("SCALIGER_WAR_NAME", war.Name);
        Assert.Equal("VEN", war.OriginalAttackerTag);
        Assert.Equal("VER", war.OriginalDefenderTag);
        Assert.Contains(war.Participants, p => p.Tag == "VEN" && p.Status == "Active");
        Assert.Contains(war.Participants, p => p.Tag == "VER" && p.Status == "Active");
        Assert.True(snapshot.OtherCountries.Single(c => c.Tag == "VER").AtWar);
        Assert.False(snapshot.OtherCountries.Single(c => c.Tag == "PIS").AtWar);
        Assert.False(snapshot.OtherCountries.Single(c => c.Tag == "SBL").AtWar);
        Assert.False(snapshot.OtherCountries.Single(c => c.Tag == "SCO").AtWar);
    }

    [Fact]
    public void Missing_war_participant_country_throws()
    {
        const string text = """
            SAV0300
            metadata={ date=1.1.1 version="1" playthrough_name=x playthrough_id=y save_label=z player_country_name=n flag="NOV={}" }
            countries={ tags={ 1=NOV } database={ 1={ owned_locations={ 1 } } } }
            war_manager={ database={ 1={ all={ { status=Active } } war_name={ name=X } } } }
            played_country={ country=1 }
            """;
        using var reader = new StringReader(text);
        var ex = Assert.Throws<ClausewitzParseException>(() => new Eu5SnapshotExtractor().Extract(reader));
        Assert.Contains("country", ex.Message);
    }

    [Theory]
    [InlineData("", "war is missing war_name")]
    [InlineData("war_name={ key=X }", "war_name is missing name")]
    public void War_without_a_name_throws(string warName, string message)
    {
        var text = $$"""
            SAV0300
            metadata={ date=1.1.1 version="1" playthrough_name=x playthrough_id=y save_label=z player_country_name=n flag="NOV={}" }
            countries={ tags={ 1=NOV } database={ 1={ owned_locations={ 1 } } } }
            war_manager={ database={ 1={ all={ { country=1 status=Active } } {{warName}} } } }
            played_country={ country=1 }
            """;
        using var reader = new StringReader(text);
        var ex = Assert.Throws<ClausewitzParseException>(() => new Eu5SnapshotExtractor().Extract(reader));
        Assert.Contains(message, ex.Message);
    }

    private static Eu5Snapshot Extract(string file)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Snapshot", "Fixtures", file);
        using var reader = File.OpenText(path);
        return new Eu5SnapshotExtractor().Extract(reader);
    }
}
