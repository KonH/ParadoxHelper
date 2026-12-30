using System.Reflection;
using System.Text.Json;
using ModelContextProtocol;
using System.ComponentModel;
using ModelContextProtocol.Server;
using ParadoxHelper.Eu5.Mcp;
using ParadoxHelper.Eu5.Logs;
using ParadoxHelper.Eu5.Runtime;
using ParadoxHelper.Eu5.Saves;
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
        { nameof(Eu5Tools.GetGreatPowerGap), "\"areasUnavailable\":\"The installed EU5 game was not found" },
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
        Assert.DoesNotContain(":null", json);
    }

    public static TheoryData<string, string> SectionTools
    {
        get
        {
            var data = new TheoryData<string, string>();
            foreach (var row in SnapshotTools.Where(row => (string)row[0] != nameof(Eu5Tools.GetStatus)))
                data.Add((string)row[0], (string)row[1]);
            return data;
        }
    }

    [Theory, MemberData(nameof(SectionTools))]
    public void SnapshotToolsReportNoSaves(string method, string _)
    {
        using var fixture = new RuntimeFixture();
        var error = Assert.Throws<TargetInvocationException>(() => typeof(Eu5Tools).GetMethod(method)!.Invoke(new Eu5Tools(fixture.Plugin), null));
        Assert.Contains("No EU5 saves", Assert.IsType<McpException>(error.InnerException).Message);
    }

    [Fact]
    public void StatusReportsProcessAndRakalyWithSnapshotErrorWhenThereAreNoSaves()
    {
        using var fixture = new RuntimeFixture();
        using var doc = JsonDocument.Parse(new Eu5Tools(fixture.Plugin).GetStatus());
        var root = doc.RootElement;
        Assert.False(root.GetProperty("processRunning").GetBoolean());
        Assert.True(root.TryGetProperty("phase", out _));
        Assert.Equal(File.Exists(fixture.Plugin.Rakaly.RakalyExecutablePath), root.GetProperty("rakalyPresent").GetBoolean());
        Assert.Contains("No EU5 saves", root.GetProperty("snapshotError").GetString());
        Assert.False(root.TryGetProperty("dataAge", out _));
        Assert.False(root.TryGetProperty("ironman", out _));
    }

    [Fact]
    public void StatusReportsMissingRakalyAndMeltFailureWithoutLosingProcessState()
    {
        using var fixture = new RuntimeFixture();
        fixture.Save();
        File.WriteAllText(Path.Combine(fixture.Root, "debug.log"), "");
        var missing = new RakalyRunner(Path.Combine(fixture.Root, "missing-rakaly.exe"));
        var service = new Eu5SnapshotService(new Eu5SaveLocator(fixture.Root), fixture.Cache, missing.Melt);
        using (var doc = JsonDocument.Parse(new Eu5Tools(new Eu5Plugin(service, fixture.Root, rakaly: missing, processDetector: new Running())).GetStatus()))
        {
            var root = doc.RootElement;
            Assert.True(root.GetProperty("processRunning").GetBoolean());
            Assert.False(root.GetProperty("rakalyPresent").GetBoolean());
            Assert.Contains("Could not melt", root.GetProperty("snapshotError").GetString());
            Assert.False(root.TryGetProperty("dataAge", out _));
        }
        fixture.MeltOverride = _ => throw new IOException("melt exploded");
        using var failed = JsonDocument.Parse(new Eu5Tools(fixture.Plugin).GetStatus());
        Assert.Contains("melt exploded", failed.RootElement.GetProperty("snapshotError").GetString());
        Assert.False(failed.RootElement.TryGetProperty("dataAge", out _));
        fixture.MeltOverride = null;
        using var healthy = JsonDocument.Parse(new Eu5Tools(fixture.Plugin).GetStatus());
        Assert.False(healthy.RootElement.TryGetProperty("snapshotError", out _));
        Assert.Equal("latest.eu5", healthy.RootElement.GetProperty("dataAge").GetProperty("saveName").GetString());
    }

    [Fact]
    public void MarketOmitsMarketFieldsWhenCapitalHasNoMarket()
    {
        using var fixture = new RuntimeFixture();
        var save = fixture.Save();
        var snapshot = fixture.Service.LoadLatest().Snapshot;
        fixture.Cache.WriteAtomic(fixture.Cache.GetCacheFilePath(save), snapshot with { Market = null });
        var json = new Eu5Tools(fixture.Plugin).GetMarket();
        using var doc = JsonDocument.Parse(json);
        var data = doc.RootElement.GetProperty("data");
        foreach (var key in new[] { "marketId", "foodPrice", "goods" })
            Assert.False(data.TryGetProperty(key, out _), key);
        Assert.True(data.TryGetProperty("producedGoods", out _));
        Assert.DoesNotContain(":null", json);
    }

    [Fact]
    public void EveryToolParameterHasADescription()
    {
        var parameters = typeof(Eu5Tools).GetMethods().Where(method => method.GetCustomAttribute<McpServerToolAttribute>() is not null)
            .SelectMany(method => method.GetParameters()).ToArray();
        Assert.NotEmpty(parameters);
        Assert.All(parameters, parameter => Assert.NotNull(parameter.GetCustomAttribute<DescriptionAttribute>()));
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
    public void FindCountryAndMilitaryReportArmyAndLevies()
    {
        using var fixture = new RuntimeFixture();
        fixture.Save();
        var text = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Snapshot", "Fixtures", "levies.eu5"));
        fixture.MeltOverride = _ => new StringReader(text.Replace("provinces={",
            "construction_manager={ database={ 1={ type=ARMY country=1 levy=yes army={ values={ RawStrength=0.5 } } } } }\nprovinces={"));
        var tools = new Eu5Tools(fixture.Plugin);
        using var military = JsonDocument.Parse(tools.GetMilitary());
        var player = military.RootElement.GetProperty("data");
        using var found = JsonDocument.Parse(tools.FindCountry(fixture.Service.LoadLatest().Snapshot.Player.Tag));
        using var other = JsonDocument.Parse(tools.FindCountry("HRD"));

        const string army = "{\"regulars\":1250,\"raisedLevies\":600,\"mercenaries\":400,\"leviesBeingRaised\":500}";
        Assert.Equal(army, player.GetProperty("army").GetRawText());
        Assert.Equal(army, found.RootElement.GetProperty("data")[0].GetProperty("army").GetRawText());
        foreach (var row in new[] { player, found.RootElement.GetProperty("data")[0], other.RootElement.GetProperty("data")[0] })
        {
            Assert.Contains("install folder", row.GetProperty("levies").GetProperty("unavailable").GetString());
            Assert.False(row.GetProperty("levies").TryGetProperty("available", out _));
        }
    }

    [Fact]
    public void FindCountryRejectsEmptyQueryBeforeMelting()
    {
        using var fixture = new RuntimeFixture();
        fixture.Save();
        Assert.Throws<McpException>(() => new Eu5Tools(fixture.Plugin).FindCountry(" "));
        Assert.Equal(0, fixture.Melts);
    }

    [Fact]
    public void FindCountryPlayerRowReportsActiveWarAndOmitsRival()
    {
        using var fixture = new RuntimeFixture();
        fixture.Save();
        var tools = new Eu5Tools(fixture.Plugin);
        using var doc = JsonDocument.Parse(tools.FindCountry("NOV"));
        var player = Assert.Single(doc.RootElement.GetProperty("data").EnumerateArray());
        Assert.True(player.GetProperty("atWar").GetBoolean());
        Assert.False(player.TryGetProperty("rival", out _));
        using var other = JsonDocument.Parse(tools.FindCountry("SWE"));
        Assert.True(Assert.Single(other.RootElement.GetProperty("data").EnumerateArray()).TryGetProperty("rival", out _));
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
        Assert.Throws<McpException>(() => tools.GetRecentEvents("1"));
        Assert.Throws<McpException>(() => tools.GetRecentEvents(limit: 0));
        Assert.Throws<McpException>(() => tools.GetRecentEvents(limit: Eu5Tools.MaxEventLimit + 1));
        Assert.Contains("events", tools.GetRecentEvents(limit: Eu5Tools.MaxEventLimit));
        Assert.Contains("events", tools.GetRecentEvents("warDECLARED"));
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
        var bad = Assert.Throws<McpException>(() => tools.CompareSaves("previous.eu5", "../latest.eu5"));
        Assert.Contains("newerSave", bad.Message);
        Assert.DoesNotContain("(Parameter", bad.Message);
        Assert.Contains("olderSave", Assert.Throws<McpException>(() => tools.CompareSaves("../previous.eu5", "latest.eu5")).Message);
        using var swapped = JsonDocument.Parse(tools.CompareSaves("latest.eu5", "previous.eu5"));
        Assert.Equal("previous.eu5", swapped.RootElement.GetProperty("older").GetProperty("saveName").GetString());
        Assert.Equal("latest.eu5", swapped.RootElement.GetProperty("dataAge").GetProperty("saveName").GetString());
        Assert.Equal(68, swapped.RootElement.GetProperty("metrics").GetProperty("treasury").GetProperty("change").GetDouble(), 5);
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

    private sealed class Running : IEu5ProcessDetector { public bool IsRunning => true; }
}
