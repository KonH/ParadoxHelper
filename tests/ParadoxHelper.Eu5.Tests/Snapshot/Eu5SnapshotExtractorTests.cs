using ParadoxHelper.Eu5.Snapshot;

namespace ParadoxHelper.Eu5.Tests.Snapshot;

public sealed class Eu5SnapshotExtractorTests
{
    [Fact]
    public void Extracts_player_metadata_and_country_from_fixture()
    {
        var snapshot = ExtractFixture();

        Assert.Equal(Eu5SnapshotExtractor.SchemaVersion, snapshot.SchemaVersion);
        Assert.Equal("1530.4.1", snapshot.Metadata.Date);
        Assert.Equal("1.4.7", snapshot.Metadata.GameVersion);
        Assert.Equal("Velikiy Novgorod", snapshot.Metadata.PlayerName);
        Assert.Equal("NOV", snapshot.Metadata.PlayerTag);
        Assert.False(snapshot.Metadata.Ironman);
        Assert.Equal("Autosave", snapshot.Metadata.SaveLabel);

        var player = snapshot.Player;
        Assert.Equal("NOV", player.Tag);
        Assert.Equal(2020, player.CountryId);
        Assert.Equal("republic", player.GovernmentType);
        Assert.Contains("veche_republic", player.GovernmentReforms);
        Assert.Equal("catholic", player.Religion);
        Assert.Equal("novgorodian", player.Culture);
        Assert.Equal(197468.6, player.Treasury);
        Assert.Equal(383.7, player.Income);
        Assert.Equal(939.4, player.Expenses);
        Assert.Contains(player.ExpenseBreakdown, e => e.Name == "ArmyMaintenance");
        Assert.Equal(12.5, player.Debt);
        Assert.Equal(1, player.LoanCount);
        Assert.Equal(100, player.RepublicanTradition);
        Assert.Null(player.Legitimacy);
        Assert.Equal(16883848, player.Ruler?.CharacterId);
        Assert.Equal("name_alexis", player.Ruler?.FirstName);
        Assert.Equal("Semenov", player.Ruler?.LastName);
        Assert.Equal(2, player.LocationCount);
        Assert.Equal(2, player.ArmyStackCount);
        Assert.Equal(3, player.SubunitCount);
        Assert.True(player.GreatPower);
    }

    [Fact]
    public void Extracts_diplomacy_wars_estates_market_and_others()
    {
        var snapshot = ExtractFixture();

        Assert.Single(snapshot.Diplomacy.Rivals);
        Assert.Equal("SWE", snapshot.Diplomacy.Rivals[0].Tag);
        Assert.Single(snapshot.Diplomacy.Allies);
        Assert.Equal("SWE", snapshot.Diplomacy.Allies[0].Tag);
        Assert.Single(snapshot.Diplomacy.Subjects);
        Assert.Equal("vassal", snapshot.Diplomacy.Subjects[0].SubjectType);
        Assert.Equal(7, snapshot.Diplomacy.Relations[0].Opinion);
        Assert.Equal("friendly", snapshot.Diplomacy.Relations[0].Disposition);

        Assert.Single(snapshot.Wars);
        Assert.Equal("TEST_WAR", snapshot.Wars[0].Name);
        Assert.Equal("NOV", snapshot.Wars[0].OriginalAttackerTag);
        Assert.Equal("Attacker", snapshot.Wars[0].Participants.Single(p => p.Tag == "NOV").Side);

        Assert.Single(snapshot.Estates);
        Assert.Equal("nobles_estate", snapshot.Estates[0].Type);
        Assert.Equal(0.5, snapshot.Estates[0].Satisfaction);

        Assert.NotNull(snapshot.Market);
        Assert.Equal(7, snapshot.Market.MarketId);
        Assert.Equal(1.5, snapshot.Market.Price);
        Assert.Contains(snapshot.Market.ProducedGoods, g => g.Name == "fur");

        Assert.Contains(snapshot.OtherCountries, c => c.Tag == "SWE" && c.Rival);
        Assert.DoesNotContain(snapshot.OtherCountries, c => c.Tag == "DUMMY");
        Assert.All(snapshot.OtherCountries, c => Assert.False(c.Neighbor));
    }

    [Fact]
    public void Skips_dead_characters()
    {
        var snapshot = ExtractFixture();
        Assert.NotEqual(99, snapshot.Player.Ruler?.CharacterId);
    }

    private static Eu5Snapshot ExtractFixture()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Snapshot", "Fixtures", "mini_save.eu5");
        using var reader = File.OpenText(path);
        return new Eu5SnapshotExtractor().Extract(reader);
    }
}
