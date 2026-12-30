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
        Assert.Equal(20.4, metrics["maxManpower"]);
        Assert.Equal(1.4 / 20.4, metrics["manpowerRatio"]!.Value, 9);
    }

    [Fact]
    public void MissingSnapshotDataStaysNull()
    {
        var metrics = Eu5Metrics.Compute(Fixture("monarchy_player.eu5"));
        Assert.Equal(1, metrics["treasury"]);
        Assert.Equal(80, metrics["governmentPower"]);
        Assert.Equal(0, metrics["activeWars"]);
        foreach (var id in new[] { "income", "balance", "manpowerRatio", "lowestEstateSatisfaction", "population" })
            Assert.Null(metrics[id]);
        foreach (var id in new[] { "debt", "stability", "manpower", "maxManpower", "warExhaustion" })
            Assert.Equal(0, metrics[id]);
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
