using ParadoxHelper.Eu5.Analysis;
using ParadoxHelper.Eu5.Snapshot;

namespace ParadoxHelper.Eu5.Tests.Analysis;

public sealed class Eu5MetricsTests
{
    internal static Eu5Snapshot Fixture(string name)
    {
        using var reader = File.OpenText(Path.Combine(AppContext.BaseDirectory, "Snapshot", "Fixtures", name));
        return new Eu5SnapshotExtractor().Extract(reader);
    }

    [Fact]
    public void ComputesEveryMetricFromRichFixture()
    {
        var metrics = Eu5Metrics.Compute(Fixture("mini_save.eu5"));
        Assert.Equal(Eu5Metrics.All.Select(m => m.Id), metrics.Keys);
        Assert.Equal(197468.6, metrics["treasury"]);
        Assert.Equal(383.7 - 939.4, metrics["balance"]!.Value, 6);
        Assert.Equal(12.5, metrics["debt"]);
        Assert.Equal(1, metrics["loanCount"]);
        Assert.Equal(28.9, metrics["stability"]);
        Assert.Equal(55, metrics["prestige"]);
        Assert.Equal(0.09, metrics["warExhaustion"]);
        Assert.Equal(1, metrics["activeWars"]);
        Assert.Equal(1, metrics["allies"]);
        Assert.Equal(1, metrics["subjects"]);
        Assert.Equal(1, metrics["rivals"]);
        Assert.Equal(2, metrics["locationCount"]);
        Assert.Equal(0.5, metrics["lowestEstateSatisfaction"]);
        Assert.Equal(20_400, metrics["maxManpower"]);
        Assert.Equal(1.4 / 20.4, metrics["manpowerRatio"]!.Value, 9);
    }

    [Fact]
    public void MissingSnapshotDataStaysNull()
    {
        var metrics = Eu5Metrics.Compute(Fixture("monarchy_player.eu5"));
        Assert.Equal(1, metrics["treasury"]);
        Assert.Equal(80, metrics["governmentPower"]);
        Assert.Equal(0, metrics["activeWars"]);
        foreach (var id in new[] { "income", "balance", "debt", "stability", "manpowerRatio", "lowestEstateSatisfaction", "population" })
            Assert.Null(metrics[id]);
        foreach (var id in new[] { "manpower", "maxManpower", "warExhaustion" })
            Assert.Equal(0, metrics[id]);
    }

    [Fact]
    public void EveryUnavailableMetricHasAReason()
    {
        var rich = Fixture("mini_save.eu5");
        var empty = rich with
        {
            Player = rich.Player with
            {
                Government = new Eu5Government([]), Finances = new Eu5Finances([], [], null), Military = new Eu5Military(0, 0),
                Population = null, Stability = null, Prestige = null
            },
            Estates = []
        };

        Assert.All(Eu5Metrics.All, metric => Assert.Null(Eu5Metrics.UnavailableReason(metric.Id, rich)));
        Assert.All(Eu5Metrics.All, metric =>
            Assert.Equal(metric.Read(empty) is null, !string.IsNullOrWhiteSpace(Eu5Metrics.UnavailableReason(metric.Id, empty))));
        Assert.Equal("war exhaustion is missing from the save", Eu5Metrics.UnavailableReason("warExhaustion", empty));
        Assert.Equal("manpower and max manpower are missing from the save", Eu5Metrics.UnavailableReason("manpowerRatio", empty));
        Assert.Equal("monthly income and monthly expenses are missing from the save", Eu5Metrics.UnavailableReason("balance", empty));
        Assert.Equal("the save has no loan data", Eu5Metrics.UnavailableReason("debt", empty));
        Assert.Equal("the save has no loan data", Eu5Metrics.UnavailableReason("loanCount", empty));
        Assert.Equal("no estate has a recorded satisfaction", Eu5Metrics.UnavailableReason("lowestEstateSatisfaction", empty));
    }

    [Theory]
    [InlineData(null, 10d, "manpower is missing from the save")]
    [InlineData(5d, null, "max manpower is missing from the save")]
    [InlineData(null, 0d, "manpower is missing from the save")]
    [InlineData(5d, 0d, "max manpower is 0")]
    [InlineData(5d, -1d, "max manpower is negative")]
    public void ManpowerRatioReasonNamesTheCause(double? manpower, double? max, string reason)
    {
        var snapshot = Fixture("mini_save.eu5");
        snapshot = snapshot with
        {
            Player = snapshot.Player with { Military = snapshot.Player.Military with { Manpower = manpower, MaxManpower = max } }
        };
        Assert.Equal(reason, Eu5Metrics.UnavailableReason("manpowerRatio", snapshot));
    }

    [Fact]
    public void ManpowerRatioNeedsPositiveMaximum()
    {
        var snapshot = Fixture("mini_save.eu5");
        Eu5Snapshot With(double? max) => snapshot with
        {
            Player = snapshot.Player with { Military = snapshot.Player.Military with { Manpower = 5, MaxManpower = max } }
        };
        Assert.Equal(0.25, Eu5Metrics.Get("manpowerRatio").Read(With(20)));
        Assert.Null(Eu5Metrics.Get("manpowerRatio").Read(With(0)));
        Assert.Throws<ArgumentException>(() => Eu5Metrics.Get("nope"));
    }
}
