using ParadoxHelper.Eu5.Analysis;
using ParadoxHelper.Eu5.Clausewitz;
using ParadoxHelper.Eu5.Runtime;
using ParadoxHelper.Eu5.Saves;
using ParadoxHelper.Eu5.Snapshot;
using ParadoxHelper.Eu5.Tests.Install;

namespace ParadoxHelper.Eu5.Tests.Saves;

[Trait("Category", "Integration")]
public sealed class ReferenceSaveIntegrationTests : IDisposable
{
    private readonly GameInstallFixture _install = new();
    private readonly string _root = Path.Combine(Path.GetTempPath(), "ParadoxHelper.Eu5.Tests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        _install.Dispose();
        if (Directory.Exists(_root))
            Directory.Delete(_root, true);
    }

    [Fact]
    public void Real_rakaly_melts_reference_save_into_readable_sections()
    {
        ReferenceSave.RequireRakaly();
        var saves = ReferenceSave.CreateGameFolder(_root);
        var keys = new List<string>();
        ClausewitzNode? metadata = null;

        using (var reader = new ClausewitzReader(new RakalyRunner().Melt(Path.Combine(saves, ReferenceSave.FileName))))
        {
            Assert.StartsWith("SAV", reader.ReadToken().Text, StringComparison.Ordinal);
            while (reader.PeekToken().Kind != ClausewitzTokenKind.End)
            {
                var key = reader.ReadToken().Text;
                Assert.True(reader.ReadToken().IsOperator);
                keys.Add(key);
                if (key == "metadata")
                    metadata = reader.ReadValue();
                else
                    _ = reader.ReadValue();
            }
        }

        Assert.Equal(
            [
                "metadata", "current_age", "ironman_manager", "loan_manager", "culture_manager", "character_db", "religion_manager",
                "estate_manager", "countries", "market_manager", "population", "subunit_manager", "provinces", "trade_path_manager", "trade_manager",
                "international_organization_manager", "diplomacy_manager", "war_manager", "terra_incognita", "locations", "played_country", "game_rules", "start_date"
            ],
            keys);
        Assert.NotNull(metadata);
        Assert.Equal("1.4.10", metadata.Get("version").Scalar);
    }

    [Fact]
    public void Snapshot_service_loads_reference_save_from_folder_through_real_rakaly()
    {
        ReferenceSave.RequireRakaly();
        var saves = ReferenceSave.CreateGameFolder(_root);
        var cache = new Eu5SnapshotCache(Path.Combine(_root, "cache"));
        var service = new Eu5SnapshotService(new Eu5SaveLocator(saves), cache, gameFiles: _install.Files);

        var loaded = service.LoadLatest();
        var snapshot = loaded.Snapshot;

        Assert.Equal(ReferenceSave.FileName, loaded.Save.FileName);
        Assert.Equal("1337.4.1", snapshot.Metadata.Date);
        Assert.Equal("1.4.10", snapshot.Metadata.GameVersion);
        Assert.Equal("Reference", snapshot.Metadata.PlaythroughName);
        Assert.Equal("Morocco", snapshot.Metadata.PlayerName);
        Assert.False(snapshot.Metadata.Ironman);

        var player = snapshot.Player;
        Assert.Equal("MOR", player.Tag);
        Assert.Equal(1583, player.CountryId);
        Assert.Equal("monarchy", player.Government.Type);
        Assert.Equal(3319, player.Government.Ruler?.CharacterId);
        Assert.Equal("Abu_al_Hasan.name_ali", player.Government.Ruler?.FirstName);
        Assert.Null(player.Government.Regent);
        Assert.Equal(["mor_marinid_zenata_confederation_reform"], player.Government.Reforms);
        Assert.Equal("sunni", player.Religion);
        Assert.Equal("moroccan", player.Culture);
        Assert.Equal(759.74739, player.Finances.Treasury);
        Assert.Equal(0, player.Finances.LoanCount);
        Assert.Equal(5, player.Finances.MaintenanceBreakdown.Count);
        Assert.Equal(90, player.LocationCount);
        Assert.Equal(8, player.Military.UnitCount);
        // MOR is at war, but its war_exhaustion and inflation keys are left out of the save.
        Assert.Equal(0, player.Military.WarExhaustion);
        Assert.Equal(0, player.Finances.Inflation);
        Assert.Equal(0, player.Finances.Debt);
        Assert.Equal(18, player.GreatPowerRank);
        Assert.Equal(1_854_926, player.Population);
        Assert.Equal((2456, 2456), (player.Military.Manpower, player.Military.MaxManpower));
        Assert.Equal(new Eu5Army(225, 6100, 0), player.Military.Army);

        Assert.Equal(["TUN"], snapshot.Diplomacy.Allies.Select(a => a.Tag));
        var subject = Assert.Single(snapshot.Diplomacy.Subjects);
        Assert.Equal(("TFL", "vassal"), (subject.Tag, subject.SubjectType));
        Assert.Equal(["CAS", "TLE"], snapshot.Diplomacy.Rivals.Select(r => r.Tag));
        Assert.Equal("domineering", snapshot.Diplomacy.Relations.Single(r => r.Tag == "TLE").Disposition);
        Assert.Null(snapshot.Diplomacy.Overlord);

        var war = Assert.Single(snapshot.Wars);
        Assert.Equal("FATE_OF_TLEMCEN", war.Name);
        Assert.Equal(("MOR", "TLE"), (war.OriginalAttackerTag, war.OriginalDefenderTag));
        Assert.Equal(["MOR:Attacker", "TFL:Attacker", "TLE:Defender"], war.Participants.Select(p => $"{p.Tag}:{p.Side}"));

        Assert.Equal(8, snapshot.Estates.Count);
        Assert.Contains(snapshot.Estates, e => e.Type == "nobles_estate" && e.Gold is not null);

        Assert.NotNull(snapshot.Market);
        Assert.Equal(34, snapshot.Market.MarketId);
        Assert.Equal(53, snapshot.Market.Goods.Count);

        Assert.Equal(18, snapshot.OtherCountries.Count);
        Assert.Contains(snapshot.OtherCountries, c => c.Tag == "BYZ");
        Assert.Contains(snapshot.OtherCountries, c => c.Tag == "SCO");
        Assert.All(snapshot.OtherCountries, c => Assert.True(c.LocationCount > 0));
        Assert.Equal(["TLE"], snapshot.OtherCountries.Where(c => c.AtWar).Select(c => c.Tag));
        Assert.Equal(["CAS", "TLE"], snapshot.OtherCountries.Where(c => c.Rival).Select(c => c.Tag).Order());

        Assert.Single(Directory.GetFiles(Path.Combine(_root, "cache"), "*.json"));
        var world = service.LoadLatestWorld().World;
        Assert.Equal("85ed39f3448d73faff9fff75502de4b16080401f", world.GameCodeHash);
        Assert.Equal(new Eu5WorldCountry(1583, "MOR", false, false, 19, 18, 2456, "MOR"), world.Countries.Single(country => country.Id == 1583));
        Assert.Equal(new Eu5WorldLocation(17905, 7.47203, 1583), world.Locations.Single(location => location.Id == 17905));
        Assert.Equal(["TUN"], world.Countries.Where(country => country.RegionalPower).Select(country => country.Tag));
        Assert.Contains(new Eu5Dependency(1583, subject.CountryId, subject.SubjectType), world.Dependencies);
        Assert.Equal("SCO", world.Countries.Single(country => country.Tag == "SCO").NameKey);
        Assert.Equal([("hre", 7), ("union", 2)], world.Diplomacy.Organizations.Select(organization => (organization.Type, organization.MemberIds.Count)));
        var empire = world.Diplomacy.Organizations[0];
        Assert.Equal((1530, "no_golden_bull_policy", 1530, "imperial_authority"), (empire.LeaderId, Assert.Single(empire.Policies), Assert.Single(empire.Statuses["emperor"]), Assert.Single(empire.Variables)));
        var morocco = world.Diplomacy.Countries.Single(country => country.CountryId == 1583);
        Assert.Equal(["auto_coin_minting"], morocco.Variables);
        Assert.NotEmpty(morocco.Reforms);
        Assert.Equal([new Eu5LastWar(1593, "1337.4.1")], world.Diplomacy.PlayerLastWars);
        Assert.Contains(world.Diplomacy.Relations, relation => relation.Type == "alliance" && (relation.FirstId == 1583 || relation.SecondId == 1583));
        Assert.Contains(world.Diplomacy.Wars, war => war.AttackerIds.Contains(1583) || war.DefenderIds.Contains(1583));
        Assert.Contains("d009_across_the_pillars", world.Levies!.EnabledDlcs);
        var levies = Assert.Single(world.Levies.Countries);
        Assert.Equal((1583, "monarchy", 106), (levies.CountryId, levies.GovernmentType, levies.Pops.Sum(pops => pops.Count)));
        // The province has just raised everything it had.
        Assert.All(levies.Pops, pops => Assert.Equal(0, pops.Ready));
        Assert.Contains(levies.Pops, pops => pops is { Type: "nobles", Culture: "moroccan", Accepted: true });
        Assert.Contains("laws/by_tradition", levies.Sources.Select(source => world.Levies.SourceNames[source]));
        Assert.Contains("religions/sunni", levies.Sources.Select(source => world.Levies.SourceNames[source]));
        Assert.Contains(new Eu5NamedAmount("societal_values/quality_vs_quantity/right_modifier", 0.3), levies.ScaledSources);
        Assert.Equal(new Eu5LevyEstimate(0, 0), snapshot.OtherCountries.Single(country => country.Tag == "SCO").Levies);
        Assert.InRange(player.Military.Levies!.Maximum!.Value, 1000, 10_000);
        var trade = world.Trade!;
        Assert.Equal(("age_1_traditions", "1337.4.1", false), (trade.Age, trade.StartDate, trade.Automated));
        Assert.Contains("ai_normal_difficulty", trade.GameRules);
        Assert.Equal(new Eu5Trade(1583, 34, 14, 34, "saffron", 0.87588, 1.75176, 0.87588), Assert.Single(trade.Trades));
        var fez = trade.Markets.Single(market => market.Id == 34);
        Assert.Equal((17905, 1583, 21783.9005, true, "maghrebi_dialect"), (fez.CenterId, fez.OwnerId, fez.Food, fez.Discovered, fez.Dialect));
        Assert.Equal(new Eu5Merchant(1583, 50.1748, 18.6544, 11.63759), Assert.Single(fez.Merchants));
        var sugar = fez.Goods.Single(good => good.Good == "sugar");
        Assert.Equal((6.11766, 2, 4.96349, 2.96349), (sugar.Supply!["Production"], sugar.Demand!["Trade"], sugar.Possible, sugar.AllowedExport));
        var route = Assert.Single(trade.Routes);
        Assert.Equal((34, 1, 307.91714, 31.56098, 20, null), (route.FromId, route.ToId, route.Sea, route.Land, route.Port, route.TollOwnerId));
        var trader = trade.Countries.Single(country => country.CountryId == 1583);
        Assert.Equal(("maghrebi_dialect", 34), (trader.CourtLanguage, trader.CapitalMarketId));
        Assert.Contains("religions/sunni", trader.Sources.Select(source => trade.SourceNames[source]));
        Assert.Equal(snapshot.Player.Tag, service.LoadSave(ReferenceSave.FileName).Snapshot.Player.Tag);
    }

    [Fact]
    public void Country_without_manpower_has_zero_stock_and_zero_capacity()
    {
        ReferenceSave.RequireRakaly();
        var saves = ReferenceSave.CreateGameFolder(_root);
        var path = Path.Combine(saves, ReferenceSave.FileName);
        const string morocco = "country=1583";
        var text = File.ReadAllText(path);
        Assert.Contains(morocco, text);
        // RAG has sailors but neither manpower nor max_manpower.
        File.WriteAllText(path, text.Replace(morocco, "country=213"));
        var service = new Eu5SnapshotService(new Eu5SaveLocator(saves), new Eu5SnapshotCache(Path.Combine(_root, "cache")), gameFiles: _install.Files);

        var snapshot = service.LoadLatest().Snapshot;

        Assert.Equal("RAG", snapshot.Player.Tag);
        var metrics = Eu5Metrics.Compute(snapshot);
        Assert.Equal(0, metrics["manpower"]);
        Assert.Equal(0, metrics["maxManpower"]);
        Assert.Equal(0, metrics["warExhaustion"]);
        Assert.Equal(37, metrics["sailors"]);
    }

    [Fact]
    public void Save_comparison_counts_values_the_game_left_out_as_zero()
    {
        ReferenceSave.RequireRakaly();
        var saves = ReferenceSave.CreateGameFolder(_root);
        var path = Path.Combine(saves, ReferenceSave.FileName);
        var text = File.ReadAllText(path);
        Assert.Contains("gold=759.74739", text);
        Assert.Contains("borrower=4", text);
        var older = Path.Combine(saves, "older.eu5");
        File.WriteAllText(older, text.Replace("gold=759.74739", "gold=759.74739 war_exhaustion=4.5").Replace("borrower=4", "borrower=1583"));
        File.SetLastWriteTimeUtc(older, File.GetLastWriteTimeUtc(path).AddHours(-1));
        var service = new Eu5SnapshotService(new Eu5SaveLocator(saves), new Eu5SnapshotCache(Path.Combine(_root, "cache")), gameFiles: _install.Files);

        var result = Eu5SaveComparison.Compare(service, null, null);

        Assert.Contains(new Eu5MetricChange("warExhaustion", 4.5, 0), result.Metrics);
        Assert.Contains(new Eu5MetricChange("debt", 18.15163, 0), result.Metrics);
    }
}
