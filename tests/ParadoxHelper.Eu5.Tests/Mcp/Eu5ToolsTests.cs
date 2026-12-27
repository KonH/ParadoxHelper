using System.Reflection;
using System.Text.Json;
using ModelContextProtocol;
using ParadoxHelper.Eu5.Mcp;
using ParadoxHelper.Eu5.Tests.Runtime;

namespace ParadoxHelper.Eu5.Tests.Mcp;

public sealed class Eu5ToolsTests
{
    public static TheoryData<string, string> SnapshotTools => new()
    {
        { nameof(Eu5Tools.GetCountryOverview), "\"tag\":\"NOV\"" },
        { nameof(Eu5Tools.GetFinances), "\"treasury\":197468.6" },
        { nameof(Eu5Tools.GetMilitary), "\"unitCount\":2" },
        { nameof(Eu5Tools.GetDiplomacy), "\"allies\"" },
        { nameof(Eu5Tools.GetWars), "NORMAL_WAR_NAME" },
        { nameof(Eu5Tools.GetEstates), "nobles_estate" },
        { nameof(Eu5Tools.GetMarket), "\"marketId\":3" },
        { nameof(Eu5Tools.GetStatus), "\"processRunning\":false" }
    };

    [Theory, MemberData(nameof(SnapshotTools))]
    public void SnapshotToolsReturnSectionAndAge(string method, string expected)
    {
        using var fixture = new RuntimeFixture();
        fixture.Save();
        var json = (string)typeof(Eu5Tools).GetMethod(method)!.Invoke(new Eu5Tools(fixture.Plugin), null)!;
        Assert.Contains(expected, json);
        using var doc = JsonDocument.Parse(json);
        var age = doc.RootElement.GetProperty("dataAge");
        Assert.Equal("latest.eu5", age.GetProperty("saveName").GetString());
        Assert.Equal("1530.4.1", age.GetProperty("inGameDate").GetString());
        Assert.Equal(TimeSpan.Zero, age.GetProperty("saveWriteTimeUtc").GetDateTimeOffset().Offset);
        Assert.True(age.GetProperty("ageSeconds").GetDouble() >= 0);
        Assert.DoesNotContain("\"legitimacy\":null", json);
    }

    [Theory, MemberData(nameof(SnapshotTools))]
    public void SnapshotToolsReportNoSaves(string method, string _)
    {
        using var fixture = new RuntimeFixture();
        var error = Assert.Throws<TargetInvocationException>(() => typeof(Eu5Tools).GetMethod(method)!.Invoke(new Eu5Tools(fixture.Plugin), null));
        Assert.Contains("No EU5 saves", Assert.IsType<McpException>(error.InnerException).Message);
    }

    [Fact]
    public void FindCountryMatchesTagsAndPlayerName()
    {
        using var fixture = new RuntimeFixture();
        fixture.Save();
        var tools = new Eu5Tools(fixture.Plugin);
        Assert.Contains("SWE", tools.FindCountry("swe"));
        Assert.Contains("NOV", tools.FindCountry("novgorod"));
        Assert.Contains("dataAge", tools.FindCountry("missing"));
        Assert.Throws<McpException>(() => tools.FindCountry(""));
    }

    [Fact]
    public void RecentEventsFilterNewestFirstAndRemainAvailableAcrossCalls()
    {
        using var fixture = new RuntimeFixture();
        var tools = new Eu5Tools(fixture.Plugin);
        Assert.Equal(tools.GetRecentEvents(limit: 2), tools.GetRecentEvents(limit: 2));
        using var doc = JsonDocument.Parse(tools.GetRecentEvents("WarDeclared"));
        var row = Assert.Single(doc.RootElement.GetProperty("events").EnumerateArray());
        Assert.Equal("WarDeclared", row.GetProperty("category").GetString());
        Assert.Throws<McpException>(() => tools.GetRecentEvents("garbage"));
        Assert.Throws<McpException>(() => tools.GetRecentEvents(limit: 0));
        File.Delete(Path.Combine(fixture.Root, "game.log"));
        Assert.Throws<McpException>(() => tools.GetRecentEvents());
    }

    [Fact]
    public void CompareUsesPreviousAndLatestAndReportsMetricAndListChanges()
    {
        using var fixture = new RuntimeFixture();
        var previous = fixture.Save("previous.eu5", 1);
        fixture.Save();
        fixture.MeltOverride = _ => new StringReader(fixture.Text.Replace("197468.6", "197400.6").Replace("NORMAL_WAR_NAME", "OLD_WAR"));
        var previousSnapshot = fixture.Service.LoadSave("previous.eu5").Snapshot;
        fixture.Cache.WriteAtomic(fixture.Cache.GetCacheFilePath(previous), previousSnapshot with
        {
            Diplomacy = previousSnapshot.Diplomacy with { Allies = [], Subjects = [], Rivals = [] }
        });
        fixture.MeltOverride = null;
        var tools = new Eu5Tools(fixture.Plugin);
        using var doc = JsonDocument.Parse(tools.CompareSaves());
        var root = doc.RootElement;
        Assert.Equal("previous.eu5", root.GetProperty("older").GetProperty("saveName").GetString());
        Assert.Equal(68, root.GetProperty("metrics").GetProperty("treasury").GetProperty("change").GetDouble(), 5);
        Assert.Contains("NORMAL_WAR_NAME", root.GetProperty("wars").GetProperty("added")[0].GetString());
        Assert.Contains("OLD_WAR", root.GetProperty("wars").GetProperty("removed")[0].GetString());
        foreach (var list in new[] { "allies", "subjects", "rivals" })
            Assert.Single(root.GetProperty(list).GetProperty("added").EnumerateArray());
        Assert.Contains("dataAge", tools.CompareSaves("previous.eu5", "latest.eu5"));
        Assert.Throws<McpException>(() => tools.CompareSaves("../previous.eu5", "latest.eu5"));
        Assert.Throws<McpException>(() => tools.CompareSaves("previous.eu5"));
    }

    [Fact]
    public void FindAndCompareReportMissingSaves()
    {
        using var fixture = new RuntimeFixture();
        var tools = new Eu5Tools(fixture.Plugin);
        Assert.Throws<McpException>(() => tools.FindCountry("NOV"));
        Assert.Throws<McpException>(() => tools.CompareSaves());
        fixture.Save();
        Assert.Throws<McpException>(() => tools.CompareSaves());
    }
}
