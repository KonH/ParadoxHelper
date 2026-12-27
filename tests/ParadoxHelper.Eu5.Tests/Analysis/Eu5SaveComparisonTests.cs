using ParadoxHelper.Eu5.Analysis;
using ParadoxHelper.Eu5.Mcp;
using ParadoxHelper.Eu5.Tests.Runtime;

namespace ParadoxHelper.Eu5.Tests.Analysis;

public sealed class Eu5SaveComparisonTests
{
    // Captured from eu5_compare_saves before the comparison moved into Analysis (ageSeconds normalized).
    private const string DefaultOutput = @"{""older"":{""saveName"":""previous.eu5"",""saveWriteTimeUtc"":""2026-01-01T10:00:00+00:00"",""ageSeconds"":0,""inGameDate"":""1530.4.1""},""dataAge"":{""saveName"":""latest.eu5"",""saveWriteTimeUtc"":""2026-01-01T12:00:00+00:00"",""ageSeconds"":0,""inGameDate"":""1530.4.1""},""metrics"":{""treasury"":{""before"":197400.6,""after"":197468.6,""change"":68},""income"":{""before"":383.7,""after"":383.7,""change"":0},""expenses"":{""before"":939.4,""after"":939.4,""change"":0},""debt"":{""before"":12.5,""after"":12.5,""change"":0},""stability"":{""before"":28.9,""after"":28.9,""change"":0},""prestige"":{""before"":50,""after"":55,""change"":5},""manpower"":{""before"":1.4,""after"":1.4,""change"":0},""sailors"":{""before"":2.9,""after"":2.9,""change"":0},""population"":{""before"":5179.3,""after"":5179.3,""change"":0},""locationCount"":{""before"":2,""after"":2,""change"":0},""expectedArmySize"":{""before"":16.3,""after"":16.3,""change"":0},""expectedNavySize"":{""before"":7,""after"":7,""change"":0},""warExhaustion"":{""before"":0.09,""after"":0.09,""change"":0},""inflation"":{""before"":0.001,""after"":0.001,""change"":0}},""wars"":{""added"":[""NORMAL_WAR_NAME:NOV:SWE:NOV,SWE""],""removed"":[""OLD_WAR:NOV:SWE:NOV,SWE""]},""allies"":{""added"":[""SWE""],""removed"":[]},""subjects"":{""added"":[""SWE:vassal""],""removed"":[]},""rivals"":{""added"":[""SWE""],""removed"":[]}}";
    private const string ReversedOutput = @"{""older"":{""saveName"":""latest.eu5"",""saveWriteTimeUtc"":""2026-01-01T12:00:00+00:00"",""ageSeconds"":0,""inGameDate"":""1530.4.1""},""dataAge"":{""saveName"":""previous.eu5"",""saveWriteTimeUtc"":""2026-01-01T10:00:00+00:00"",""ageSeconds"":0,""inGameDate"":""1530.4.1""},""metrics"":{""treasury"":{""before"":197468.6,""after"":197400.6,""change"":-68},""income"":{""before"":383.7,""after"":383.7,""change"":0},""expenses"":{""before"":939.4,""after"":939.4,""change"":0},""debt"":{""before"":12.5,""after"":12.5,""change"":0},""stability"":{""before"":28.9,""after"":28.9,""change"":0},""prestige"":{""before"":55,""after"":50,""change"":-5},""manpower"":{""before"":1.4,""after"":1.4,""change"":0},""sailors"":{""before"":2.9,""after"":2.9,""change"":0},""population"":{""before"":5179.3,""after"":5179.3,""change"":0},""locationCount"":{""before"":2,""after"":2,""change"":0},""expectedArmySize"":{""before"":16.3,""after"":16.3,""change"":0},""expectedNavySize"":{""before"":7,""after"":7,""change"":0},""warExhaustion"":{""before"":0.09,""after"":0.09,""change"":0},""inflation"":{""before"":0.001,""after"":0.001,""change"":0}},""wars"":{""added"":[""OLD_WAR:NOV:SWE:NOV,SWE""],""removed"":[""NORMAL_WAR_NAME:NOV:SWE:NOV,SWE""]},""allies"":{""added"":[],""removed"":[""SWE""]},""subjects"":{""added"":[],""removed"":[""SWE:vassal""]},""rivals"":{""added"":[],""removed"":[""SWE""]}}";

    [Fact]
    public void ToolOutputIsUnchanged()
    {
        using var fixture = new RuntimeFixture();
        ComparisonFixture.Prepare(fixture);
        var tools = new Eu5Tools(fixture.Plugin);
        Assert.Equal(DefaultOutput, ComparisonFixture.NormalizeAge(tools.CompareSaves()));
        Assert.Equal(ReversedOutput, ComparisonFixture.NormalizeAge(tools.CompareSaves("latest.eu5", "previous.eu5")));
    }

    [Fact]
    public void ReturnsTypedResult()
    {
        using var fixture = new RuntimeFixture();
        ComparisonFixture.Prepare(fixture);
        var result = Eu5SaveComparison.Compare(fixture.Service, null, null);
        Assert.Equal("previous.eu5", result.Older.Save.FileName);
        Assert.Equal("latest.eu5", result.Newer.Save.FileName);
        Assert.Equal(Eu5SaveComparison.MetricIds, result.Metrics.Select(m => m.Metric));
        var treasury = result.Metrics.Single(m => m.Metric == "treasury");
        Assert.Equal(68, treasury.Change, 6);
        Assert.Equal(["SWE"], result.Allies.Added);
        Assert.Empty(result.Allies.Removed);
        Assert.Single(result.Wars.Added);
        Assert.Single(result.Wars.Removed);
    }

    [Fact]
    public void OmitsMetricsMissingOnEitherSideAndRejectsOtherPlaythroughs()
    {
        using var fixture = new RuntimeFixture();
        ComparisonFixture.Prepare(fixture);
        var older = fixture.Service.LoadSave("previous.eu5");
        var newer = fixture.Service.LoadSave("latest.eu5");
        var withoutDebt = newer with { Snapshot = newer.Snapshot with { Player = newer.Snapshot.Player with {
            Finances = newer.Snapshot.Player.Finances with { Debt = null } } } };
        Assert.DoesNotContain(Eu5SaveComparison.Compare(older, withoutDebt).Metrics, m => m.Metric == "debt");
        var other = newer with { Snapshot = newer.Snapshot with { Metadata = newer.Snapshot.Metadata with { PlaythroughId = "other" } } };
        Assert.Throws<InvalidOperationException>(() => Eu5SaveComparison.Compare(older, other));
        Assert.Throws<ArgumentException>(() => Eu5SaveComparison.Compare(fixture.Service, "previous.eu5", null));
    }

    [Fact]
    public void DefaultComparisonNeedsTwoSaves()
    {
        using var fixture = new RuntimeFixture();
        fixture.Save();
        Assert.Contains("At least two EU5 saves", Assert.Throws<InvalidOperationException>(() => Eu5SaveComparison.Compare(fixture.Service, null, null)).Message);
    }
}
