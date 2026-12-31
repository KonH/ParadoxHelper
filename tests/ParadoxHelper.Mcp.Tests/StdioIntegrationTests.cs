using System.Diagnostics;
using System.Text.Json;
using System.Text.RegularExpressions;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using ParadoxHelper.Eu5.Tests.Install;
using Xunit.Abstractions;

namespace ParadoxHelper.Mcp.Tests;

public sealed class StdioIntegrationTests(ITestOutputHelper output)
{
    [Fact, Trait("Category", "Integration")]
    public async Task RealServerLoadsEu5AndReadsReferenceSaveWithSharedDiskCache()
    {
        var root = Path.Combine(Path.GetTempPath(), "ParadoxHelper.StdioTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            CopyTree(Path.Combine(AppContext.BaseDirectory, "Payload", "Server"), root);
            var plugin = Path.Combine(root, "plugins", "eu5");
            CopyTree(Path.Combine(AppContext.BaseDirectory, "Payload", "Eu5"), plugin);
            Assert.True(File.Exists(Path.Combine(plugin, "rakaly", "rakaly.exe")), "Bundled rakaly missing. Run tools/fetch-rakaly.ps1, then rebuild.");
            File.WriteAllText(Path.Combine(plugin, "plugin.json"), "{\"id\":\"eu5\",\"coreAssemblies\":[\"ParadoxHelper.Eu5.dll\"],\"uiAssemblies\":[\"missing-ui.dll\"]}");
            var data = Path.Combine(root, "data");
            var game = Path.Combine(root, "eu5");
            CopyTree(Path.Combine(AppContext.BaseDirectory, "Eu5Fixtures", "Saves"), Path.Combine(game, "save games"));
            Assert.False(File.ReadAllText(Path.Combine(game, "save games", "reference.eu5")).StartsWith("version https://git-lfs", StringComparison.Ordinal),
                "Reference save is a Git LFS pointer. Run 'git lfs pull', then rebuild.");
            Directory.CreateDirectory(Path.Combine(game, "logs"));
            File.Copy(Path.Combine(AppContext.BaseDirectory, "Eu5Fixtures", "Logs", "game_events.log"), Path.Combine(game, "logs", "game.log"));
            File.Copy(Path.Combine(AppContext.BaseDirectory, "Eu5Fixtures", "Logs", "debug_state_transitions.log"), Path.Combine(game, "logs", "debug.log"));
            // No tool may find the EU5 of this machine.
            Directory.CreateDirectory(data);
            File.WriteAllText(Path.Combine(data, "settings.json"),
                JsonSerializer.Serialize(new { pluginSettings = new { eu5 = new { installPath = Path.Combine(root, "nothing") } } }));
            using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(3));
            var transport = new StdioClientTransport(new StdioClientTransportOptions
            {
                Command = "dotnet", Arguments = [Path.Combine(root, "ParadoxHelper.Mcp.dll")],
                EnvironmentVariables = new Dictionary<string, string?> { ["PARADOX_HELPER_DATA_DIR"] = data, ["PARADOX_HELPER_EU5_DIR"] = game },
                StandardErrorLines = line => output.WriteLine(line)
            });
            await using var client = await McpClient.CreateAsync(transport, cancellationToken: timeout.Token);
            Assert.Equal("paradox-helper", client.ServerInfo!.Name);
            var tools = await client.ListToolsAsync(cancellationToken: timeout.Token);
            Assert.Equal(17, tools.Count);
            Assert.Contains(tools, tool => tool.Name == "get_server_status");
            var server = await client.CallToolAsync("get_server_status", cancellationToken: timeout.Token);
            using var serverJson = Parse(server);
            Assert.Equal(0, serverJson.RootElement.GetProperty("failedPlugins").GetArrayLength());
            Assert.Equal("eu5", serverJson.RootElement.GetProperty("loadedPlugins")[0].GetProperty("id").GetString());
            var timer = Stopwatch.StartNew();
            var status = await client.CallToolAsync("eu5_get_status", cancellationToken: timeout.Token);
            var firstMs = timer.Elapsed.TotalMilliseconds;
            using var statusJson = Parse(status);
            Assert.True(statusJson.RootElement.GetProperty("rakalyPresent").GetBoolean());
            var age = statusJson.RootElement.GetProperty("dataAge");
            Assert.Equal("reference.eu5", age.GetProperty("saveName").GetString());
            Assert.Equal("1337.4.1", age.GetProperty("inGameDate").GetString());
            timer.Restart();
            var overview = await client.CallToolAsync("eu5_get_country_overview", cancellationToken: timeout.Token);
            var cachedMs = timer.Elapsed.TotalMilliseconds;
            using var overviewJson = Parse(overview);
            Assert.Equal("MOR", overviewJson.RootElement.GetProperty("data").GetProperty("player").GetProperty("tag").GetString());
            Assert.Equal(age.GetProperty("saveName").GetString(), overviewJson.RootElement.GetProperty("dataAge").GetProperty("saveName").GetString());
            Assert.Single(Directory.GetFiles(Path.Combine(data, "cache", "eu5"), "*.json"));
            var events = await client.CallToolAsync("eu5_get_recent_events", cancellationToken: timeout.Token);
            using var eventsJson = Parse(events);
            Assert.Contains("NEW YEAR: 1527", eventsJson.RootElement.GetRawText());
            output.WriteLine($"First call (melt): {firstMs:F1} ms; cached call: {cachedMs:F1} ms");

            var saves = Path.Combine(game, "save games");
            var reference = Path.Combine(saves, "reference.eu5");
            var time = File.GetLastWriteTimeUtc(reference);
            // RAG has sailors but neither manpower nor max_manpower.
            var ragusa = Regex.Replace(File.ReadAllText(reference), @"(played_country=\{\s*country=)1583", "${1}213");
            void AddSave(string name, string text, int hours)
            {
                var path = Path.Combine(saves, name);
                File.WriteAllText(path, text);
                File.SetLastWriteTimeUtc(path, time.AddHours(hours));
            }
            async Task<JsonElement> Call(string tool)
            {
                using var json = Parse(await client.CallToolAsync(tool, cancellationToken: timeout.Token));
                return json.RootElement.Clone();
            }

            AddSave("older.eu5", ragusa.Replace("gold=34.68822", "gold=34.68822 war_exhaustion=4.5").Replace("borrower=4", "borrower=213"), 1);
            AddSave("newer.eu5", ragusa, 2);
            string[] omitted = ["manpower", "maxManpower", "warExhaustion"];
            var military = (await Call("eu5_get_military")).GetProperty("data");
            Assert.All(omitted, name => Assert.Equal(0, military.GetProperty(name).GetDouble()));
            Assert.Contains("is not an EU5 install", military.GetProperty("levies").GetProperty("unavailable").GetString());
            var changes = (await Call("eu5_compare_saves")).GetProperty("metrics");
            Assert.Equal(-4.5, changes.GetProperty("warExhaustion").GetProperty("change").GetDouble());
            Assert.Equal(-18.15163, changes.GetProperty("debt").GetProperty("change").GetDouble());

            AddSave("unknown.eu5", ragusa.Replace("currency_data=", "unused=").Replace("loan_manager=", "unused="), 3);
            military = (await Call("eu5_get_military")).GetProperty("data");
            Assert.All(omitted, name => Assert.False(military.TryGetProperty(name, out _)));
            var finances = (await Call("eu5_get_finances")).GetProperty("data");
            Assert.False(finances.TryGetProperty("debt", out _));
            Assert.False(finances.TryGetProperty("loanCount", out _));

            // The install folder comes from the settings file that the App writes.
            var install = Path.Combine(root, "install");
            var fixtures = Path.Combine(AppContext.BaseDirectory, "Eu5Fixtures");
            foreach (var (name, folder) in new[] { ("definitions.txt", "game/in_game/map_data"), ("default.map", "game/in_game/map_data"), ("00_defines.txt", "game/loading_screen/common/defines") })
            {
                Directory.CreateDirectory(Path.Combine(install, folder));
                File.Copy(Path.Combine(fixtures, "Install", name), Path.Combine(install, folder, name));
            }
            Directory.CreateDirectory(Path.Combine(install, "binaries"));
            File.WriteAllText(Path.Combine(install, "binaries", "eu5.exe"), "0123456789abcdef0123456789abcdef01234567");
            AddSave("great_power.eu5", File.ReadAllText(Path.Combine(fixtures, "GreatPower", "great_power.eu5")), 4);
            async Task<JsonElement> GreatPower(string folder)
            {
                File.WriteAllText(Path.Combine(data, "settings.json"),
                    JsonSerializer.Serialize(new { pluginSettings = new { eu5 = new { installPath = folder } } }));
                return (await Call("eu5_great_power_gap")).GetProperty("data");
            }
            var gap = (await GreatPower(install)).GetProperty("areas");
            Assert.Equal(-13, gap.GetProperty("pointsAboveGreatPower").GetInt32());
            Assert.True(gap.GetProperty("check").GetProperty("sameGameBuild").GetBoolean());
            Assert.Equal("rich_area", gap.GetProperty("fewestLocationsRoute").GetProperty("areas")[0].GetString());

            CopyTree(Path.Combine(fixtures, "Install", "game"), Path.Combine(install, "game"));
            AddSave("levies.eu5", File.ReadAllText(Path.Combine(fixtures, "Levies", "levies.eu5")), 5);
            military = (await Call("eu5_get_military")).GetProperty("data");
            Assert.Equal(2081, military.GetProperty("levies").GetProperty("available").GetDouble());
            Assert.Equal(5529, military.GetProperty("levies").GetProperty("maximum").GetDouble());
            Assert.True(military.GetProperty("army").TryGetProperty("regulars", out _));
            File.Delete(Path.Combine(saves, "levies.eu5"));

            var map = Path.Combine(install, "game", "in_game", "map_data");
            var greatPower = File.ReadAllText(Path.Combine(fixtures, "GreatPower", "great_power.eu5"));
            var locations = Regex.Match(greatPower, @"locations=\{\s*([^}]*?)\s*\}").Groups[1].Value.Split(' ');
            Directory.CreateDirectory(Path.Combine(map, "named_locations"));
            File.WriteAllLines(Path.Combine(map, "named_locations", "00_default.txt"), locations.Select((name, index) => $"{name} = {index + 1:x6}"));
            File.WriteAllText(Path.Combine(map, "adjacencies.csv"), "From;To;Type;Through\n");
            // home_3 (PLR) touches home_5 (FOE), and home_4 (SUB) touches rich_1 (ALY).
            MapImage.Write(Path.Combine(map, "locations.png"), [[3, 6], [5, 14]]);
            AddSave("enemies.eu5", greatPower.Replace("diplomacy_manager={", "population={ database={ 1={ type=peasants size=1 } } }\n"
                + "subunit_manager={ database={ 1={ type=a_infantry owner=1 strength=2 } 2={ type=a_infantry owner=3 strength=0.5 } } }\ndiplomacy_manager={"), 6);
            var report = (await Call("eu5_weakest_enemies")).GetProperty("data");
            Assert.Equal(2000, report.GetProperty("you").GetProperty("total").GetDouble());
            Assert.Equal("ALY", report.GetProperty("yourAllies")[0].GetProperty("tag").GetString());
            var target = Assert.Single(report.GetProperty("targets").EnumerateArray());
            Assert.Equal(("FOE", 500d, 4d), (target.GetProperty("tag").GetString(), target.GetProperty("worstCase").GetProperty("total").GetDouble(), target.GetProperty("strengthRatio").GetDouble()));
            Assert.False(target.TryGetProperty("manpower", out _));
            Assert.Equal("alliance", report.GetProperty("blocked")[0].GetProperty("reason").GetString());
            File.Delete(Path.Combine(saves, "enemies.eu5"));

            Assert.Contains("no data on trade routes", (await Call("eu5_best_trades")).GetProperty("data").GetProperty("noTrade").GetString());
            AddSave("trade.eu5", greatPower.Replace("diplomacy_manager={", "current_age=age_1 start_date=1337.4.1 terra_incognita={ countries={ 1={ 0 40 } } }\n"
                + "market_manager={ database={ 0={ center=3 merchant={ country=1 capacity=2 used=2 } goods={ silk={ price=4 supplied={ Production=100000 } demanded={ Pops=100000 } possible=4 allowed_export_amount=4 } iron={ price=2 supplied={ Production=100000 } demanded={ Pops=100000 } possible=0 allowed_export_amount=0 } } } "
                + "1={ center=6 goods={ silk={ price=6 supplied={ Production=100000 } demanded={ Pops=100000 } possible=0 allowed_export_amount=0 } } } 2={ center=14 goods={ iron={ price=3 supplied={ Production=100000 } demanded={ Pops=100000 } possible=0 allowed_export_amount=0 } } } } }\n"
                + "trade_path_manager={ database={ 7={ from=0 to=2 } } market_pair_costs={ { from=0 to=1 } { from=0 to=2 } } }\n"
                + "trade_manager={ database={ 5={ trade_owner=1 capacity=0 size=2 effect=2 cached=2 which=iron trade_path=7 } } }\ndiplomacy_manager={"), 7);
            var trade = Assert.Single((await Call("eu5_best_trades")).GetProperty("data").GetProperty("routes").EnumerateArray());
            Assert.Equal(("Silk", "open", 4d, 2d), (trade.GetProperty("good").GetString(), trade.GetProperty("access").GetString(), trade.GetProperty("volume").GetDouble(), trade.GetProperty("capacity").GetDouble()));
            Assert.Equal("Iron", trade.GetProperty("replaces").GetProperty("trades")[0].GetProperty("good").GetString());
            Assert.Equal(6, trade.GetProperty("gain").GetDouble(), 0.05);
            Assert.Contains("no location in a market", (await Call("eu5_best_export_production")).GetProperty("data").GetProperty("noProduction").GetString());
            File.Delete(Path.Combine(saves, "trade.eu5"));

            var imports = greatPower.Replace("diplomacy_manager={", "current_age=age_1 start_date=1337.4.1 terra_incognita={ countries={ 1={ 0 40 } } }\n"
                + "market_manager={ database={ 0={ center=3 merchant={ country=1 capacity=10 used=0 } goods={ iron={ price=2 supplied={ Production=100000 } demanded={ Pops=100000 } possible=0 allowed_export_amount=0 } tools={ price=2 supplied={ Production=100000 } demanded={ Pops=100000 } possible=0 allowed_export_amount=0 } } } "
                + "1={ center=6 goods={ tools={ price=6 supplied={ Production=100000 } demanded={ Pops=100000 } possible=0 allowed_export_amount=0 } } } 2={ center=14 goods={ iron={ price=1.5 supplied={ Production=100000 } demanded={ Pops=100000 } possible=100 allowed_export_amount=100 } } } } }\n"
                + "trade_path_manager={ database={ } market_pair_costs={ { from=0 to=1 } { from=2 to=0 } } }\ndiplomacy_manager={")
                .Replace("country_type=location", "country_type=location researched_advances={ tools_advance=yes }");
            imports = new Regex(@"(\s3=\{\s+owner=1\s)").Replace(imports, "$1 market=0 rank=town market_access=1 population={ pop_stats={ burghers={ unemployed=1 population_ratio=1 } } }\n", 1);
            AddSave("imports.eu5", imports, 8);
            var production = (await Call("eu5_best_import_production")).GetProperty("data");
            var option = Assert.Single(production.GetProperty("options").EnumerateArray());
            Assert.Equal(("Tools", "tools_guild", "build"), (option.GetProperty("good").GetString(), option.GetProperty("building").GetString(), option.GetProperty("action").GetString()));
            var input = Assert.Single(option.GetProperty("inputs").EnumerateArray());
            Assert.Equal(("imported", 1d), (input.GetProperty("source").GetString(), input.GetProperty("import").GetProperty("volume").GetDouble()));
            Assert.Equal("open", option.GetProperty("export").GetProperty("access").GetString());
            var (total, alone) = (option.GetProperty("gain").GetDouble(), option.GetProperty("importAloneGain").GetDouble());
            Assert.True(alone > 0);
            Assert.Equal(total - alone, option.GetProperty("buildingGain").GetDouble(), 0.001);
            File.Delete(Path.Combine(saves, "imports.eu5"));

            var unavailable = await GreatPower(Path.Combine(root, "nothing"));
            Assert.Equal(2, unavailable.GetProperty("player").GetProperty("points").GetInt32());
            Assert.Contains("is not an EU5 install", unavailable.GetProperty("areasUnavailable").GetString());
            var enemies = await client.CallToolAsync("eu5_weakest_enemies", cancellationToken: timeout.Token);
            Assert.True(enemies.IsError);
            Assert.Contains("is not an EU5 install", string.Join("", enemies.Content.OfType<TextContentBlock>().Select(block => block.Text)));
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    [Fact, Trait("Category", "Integration")]
    public async Task RealServerLoadsTheSampleExtensionAndReportsABrokenOne()
    {
        var root = Path.Combine(Path.GetTempPath(), "ParadoxHelper.StdioTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            CopyTree(Path.Combine(AppContext.BaseDirectory, "Payload", "Server"), root);
            var plugin = Path.Combine(root, "plugins", "eu5");
            CopyTree(Path.Combine(AppContext.BaseDirectory, "Payload", "Eu5"), plugin);
            File.WriteAllText(Path.Combine(plugin, "plugin.json"), "{\"id\":\"eu5\",\"coreAssemblies\":[\"ParadoxHelper.Eu5.dll\"],\"uiAssemblies\":[]}");
            var data = Path.Combine(root, "data");
            // The second folder sorts after the first, so its goal is the duplicate.
            foreach (var id in new[] { "eu5-war-chest", "eu5-war-chest-copy" })
            {
                var extension = Path.Combine(data, "plugins", id);
                CopyTree(Path.Combine(AppContext.BaseDirectory, "Payload", "WarChest"), extension);
                File.WriteAllText(Path.Combine(extension, "plugin.json"),
                    JsonSerializer.Serialize(new { id, extends = "eu5", coreAssemblies = new[] { "Eu5WarChest.dll" }, uiAssemblies = Array.Empty<string>() }));
            }
            using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(1));
            var transport = new StdioClientTransport(new StdioClientTransportOptions
            {
                Command = "dotnet", Arguments = [Path.Combine(root, "ParadoxHelper.Mcp.dll")],
                EnvironmentVariables = new Dictionary<string, string?> { ["PARADOX_HELPER_DATA_DIR"] = data, ["PARADOX_HELPER_EU5_DIR"] = Path.Combine(root, "eu5") },
                StandardErrorLines = line => output.WriteLine(line)
            });
            await using var client = await McpClient.CreateAsync(transport, cancellationToken: timeout.Token);
            Assert.Equal(17, (await client.ListToolsAsync(cancellationToken: timeout.Token)).Count);
            using var status = Parse(await client.CallToolAsync("get_server_status", cancellationToken: timeout.Token));
            Assert.Equal(["eu5", "eu5-war-chest"], status.RootElement.GetProperty("loadedPlugins").EnumerateArray()
                .Select(loaded => loaded.GetProperty("id").GetString()));
            var failed = Assert.Single(status.RootElement.GetProperty("failedPlugins").EnumerateArray());
            Assert.StartsWith("Extension 'eu5-war-chest-copy' of 'eu5': Duplicate", failed.GetProperty("error").GetString());
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    private static JsonDocument Parse(CallToolResult result)
    {
        var text = string.Join("", result.Content.OfType<TextContentBlock>().Select(block => block.Text));
        Assert.False(result.IsError == true, text);
        return JsonDocument.Parse(text);
    }

    private static void CopyTree(string source, string target)
    {
        Directory.CreateDirectory(target);
        foreach (var file in Directory.GetFiles(source, "*", SearchOption.AllDirectories))
        {
            var destination = Path.Combine(target, Path.GetRelativePath(source, file));
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            File.Copy(file, destination);
        }
    }
}

