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
    }

    [Fact]
    public void Army_metrics_come_from_regiments_and_the_levy_estimate()
    {
        var snapshot = Fixture("mini_save.eu5");
        var metrics = Eu5Metrics.Compute(snapshot with
        {
            Player = snapshot.Player with
            {
                Military = snapshot.Player.Military with { Army = new Eu5Army(4646, 300, 200), Levies = new Eu5LevyEstimate(1500, 2000) }
            }
        });
        Assert.Equal(4646, metrics["regularTroops"]);
        Assert.Equal(1500, metrics["leviesAvailable"]);
        Assert.Equal(2000, metrics["leviesMaximum"]);
        Assert.Equal(["leviesAvailable", "leviesMaximum"], Eu5Metrics.All.Where(metric => metric.Approximate).Select(metric => metric.Id));
    }

    [Fact]
    public void MissingSnapshotDataStaysNull()
    {
        var metrics = Eu5Metrics.Compute(Fixture("monarchy_player.eu5"));
        Assert.Equal(1, metrics["treasury"]);
        Assert.Equal(80, metrics["governmentPower"]);
        Assert.Equal(0, metrics["activeWars"]);
        foreach (var id in new[] { "income", "balance", "debt", "stability", "lowestEstateSatisfaction", "population" })
            Assert.Null(metrics[id]);
        foreach (var id in new[] { "manpower", "maxManpower", "warExhaustion" })
            Assert.Equal(0, metrics[id]);
    }

    [Fact]
    public void EveryUnavailableMetricHasAReason()
    {
        var rich = Fixture("mini_save.eu5");
        rich = rich with
        {
            Player = rich.Player with
            {
                Military = rich.Player.Military with { Army = new Eu5Army(0, 0, 0), Levies = new Eu5LevyEstimate(0, 0) }
            }
        };
        var empty = rich with
        {
            Player = rich.Player with
            {
                Government = new Eu5Government([]), Finances = new Eu5Finances([], [], null), Military = new Eu5Military(0, 0) { Levies = new Eu5LevyEstimate(null, null, "the save was played with mods") },
                Population = null, Stability = null, Prestige = null
            },
            Estates = []
        };

        Assert.All(Eu5Metrics.All, metric => Assert.Null(Eu5Metrics.UnavailableReason(metric.Id, rich)));
        Assert.All(Eu5Metrics.All, metric =>
            Assert.Equal(metric.Read(empty) is null, !string.IsNullOrWhiteSpace(Eu5Metrics.UnavailableReason(metric.Id, empty))));
        Assert.Equal("war exhaustion is missing from the save", Eu5Metrics.UnavailableReason("warExhaustion", empty));
        Assert.Equal("regular army is missing from the save", Eu5Metrics.UnavailableReason("regularTroops", empty));
        Assert.Equal("the save was played with mods", Eu5Metrics.UnavailableReason("leviesAvailable", empty));
        Assert.Equal("the save was played with mods", Eu5Metrics.UnavailableReason("leviesMaximum", empty));
        Assert.Equal("monthly income and monthly expenses are missing from the save", Eu5Metrics.UnavailableReason("balance", empty));
        Assert.Equal("the save has no loan data", Eu5Metrics.UnavailableReason("debt", empty));
        Assert.Equal("the save has no loan data", Eu5Metrics.UnavailableReason("loanCount", empty));
        Assert.Equal("no estate has a recorded satisfaction", Eu5Metrics.UnavailableReason("lowestEstateSatisfaction", empty));
    }

    [Fact]
    public void UnknownMetricIsAnError() => Assert.Throws<ArgumentException>(() => Eu5Metrics.Get("nope"));
}
