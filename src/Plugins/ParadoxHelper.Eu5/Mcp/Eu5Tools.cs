using System.ComponentModel;
using System.Text.Json;
using System.Text.Json.Serialization;
using ModelContextProtocol;
using ModelContextProtocol.Server;
using ParadoxHelper.Eu5.Analysis;
using ParadoxHelper.Eu5.Logs;
using ParadoxHelper.Eu5.Runtime;
using ParadoxHelper.Eu5.Snapshot;

namespace ParadoxHelper.Eu5.Mcp;

[McpServerToolType]
public sealed class Eu5Tools(Eu5Plugin plugin)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() }
    };

    public const int MaxEventLimit = 500;

    [McpServerTool(Name = "eu5_get_status"), Description("Get EU5 process, phase, rakaly availability, latest save age/date and ironman flag. Check before analysis; snapshotError explains why the latest save cannot be read.")]
    public string GetStatus() => Run(() =>
    {
        var state = plugin.GetGameState();
        Eu5SaveSnapshot? save = null;
        string? snapshotError = null;
        try { save = plugin.Snapshots.LoadLatest(); }
        catch (Exception exception) when (exception is not OperationCanceledException) { snapshotError = exception.Message; }
        return new { processRunning = state.Running, phase = state.Phase,
            rakalyPresent = File.Exists(plugin.Rakaly.RakalyExecutablePath),
            dataAge = save is null ? null : Age(save), ironman = save?.Snapshot.Metadata.Ironman, snapshotError };
    });

    [McpServerTool(Name = "eu5_get_country_overview"), Description("Get player identity, government, ruler and country metrics from the latest save. Start country analysis here.")]
    public string GetCountryOverview() => Section(snapshot => new { metadata = snapshot.Metadata, player = snapshot.Player });

    [McpServerTool(Name = "eu5_get_finances"), Description("Get treasury, income, expenses, maintenance, debt and inflation from the latest save. Use for budget advice.")]
    public string GetFinances() => Section(snapshot => snapshot.Player.Finances);

    [McpServerTool(Name = "eu5_get_military"), Description("Get regular troops, raised levies, mercenaries, levies still available (estimate), manpower, sailors, expected forces and exhaustion. Use to assess military capacity.")]
    public string GetMilitary() => Section(snapshot => snapshot.Player.Military);

    [McpServerTool(Name = "eu5_get_diplomacy"), Description("Get player allies, subjects, overlord, rivals and selected relations. Use for diplomatic advice.")]
    public string GetDiplomacy() => Section(snapshot => snapshot.Diplomacy);

    [McpServerTool(Name = "eu5_get_wars"), Description("Get active player wars and participants from the latest save. Use for war analysis.")]
    public string GetWars() => Section(snapshot => snapshot.Wars);

    [McpServerTool(Name = "eu5_get_estates"), Description("Get player estate satisfaction and wealth. Use to assess estate health; influence is unavailable.")]
    public string GetEstates() => Section(snapshot => snapshot.Estates);

    [McpServerTool(Name = "eu5_get_market"), Description("Get capital market food price, per-good prices, and country goods output. Use for economic analysis.")]
    public string GetMarket() => Section(snapshot =>
    {
        var market = snapshot.Market;
        return new
        {
            marketId = market?.MarketId,
            centerLocationId = market?.CenterLocationId,
            foodPrice = market?.FoodPrice,
            population = market?.Population,
            goods = market?.Goods,
            producedGoods = snapshot.Player.ProducedGoods
        };
    });

    [McpServerTool(Name = "eu5_great_power_gap"), Description("Get great power status, points and the weakest great power from the latest save, plus projected area gains and risks from the installed game files. Use for 'how do I become or stay a great power'.")]
    public string GetGreatPowerGap() => Run(() =>
    {
        var loaded = plugin.Snapshots.LoadLatestWorld();
        return new { dataAge = Age(loaded.Save), data = Eu5GreatPower.Compute(loaded, plugin.GameFiles) };
    });

    [McpServerTool(Name = "eu5_weakest_enemies"), Description("Get neighbors ranked from the weakest: troops of each side with expected and worst-case helpers, possible truce, stored casus belli, and neighbors that cannot be attacked now. Needs the installed game. Use for 'whom can I attack'.")]
    public string GetWeakestEnemies() => Run(() =>
    {
        var loaded = plugin.Snapshots.LoadLatestWorld();
        return new { dataAge = Age(loaded.Save), data = Eu5Enemies.Compute(loaded, plugin.Snapshots.GameFiles) };
    });

    [McpServerTool(Name = "eu5_best_trades"), Description("Get the best new trades between markets, ranked by the monthly profit they add for the whole country: good, markets, volume, capacity, price effect and the current trades to replace. Needs the installed game. Use for 'what should I trade'.")]
    public string GetBestTrades() => Run(() =>
    {
        var loaded = plugin.Snapshots.LoadLatestWorld();
        return new { dataAge = Age(loaded.Save), data = Eu5BestTrades.Compute(loaded, plugin.Snapshots.GameFiles) };
    });

    [McpServerTool(Name = "eu5_best_export_production"), Description("Get the best export production from goods produced in the country's own markets, ranked by the monthly gain for the whole country: good, building, location, levels, method, inputs, output, export route and capacity. Needs the installed game. Use for 'what should I produce for export'.")]
    public string GetBestExportProduction() => Run(() =>
    {
        var loaded = plugin.Snapshots.LoadLatestWorld();
        return new { dataAge = Age(loaded.Save), data = Eu5BestExportProduction.Compute(loaded, plugin.Snapshots.GameFiles) };
    });

    [McpServerTool(Name = "eu5_best_import_production"), Description("Get the best export production from inputs brought in by new imports, ranked by what the building adds to the monthly gain of the whole country: total gain, what the imports earn without building, good, building, location, levels, method, local and imported inputs, import routes, export route and capacity. Needs the installed game. Use for 'what should I produce from imported resources'.")]
    public string GetBestImportProduction() => Run(() =>
    {
        var loaded = plugin.Snapshots.LoadLatestWorld();
        return new { dataAge = Age(loaded.Save), data = Eu5BestImportProduction.Compute(loaded, plugin.Snapshots.GameFiles) };
    });

    [McpServerTool(Name = "eu5_get_recent_events"), Description("Get newest game.log world events (war declarations, colonisation, revolts...) from the current session, optionally by category.")]
    public string GetRecentEvents(
        [Description("Optional category name, case-insensitive: General, WarDeclared, Colonisation, Exploration, NewYear, Religion, CivilWar, Revolt.")] string? category = null,
        [Description("Maximum events to return, newest first. Default 50, maximum 500.")] int limit = 50) => Run(() =>
    {
        if (limit is < 1 or > MaxEventLimit) throw new ArgumentException($"limit must be between 1 and {MaxEventLimit}.");
        GameLogEventCategory? filter = null;
        if (category is not null)
        {
            var name = Enum.GetNames<GameLogEventCategory>().FirstOrDefault(name => name.Equals(category, StringComparison.OrdinalIgnoreCase))
                ?? throw new ArgumentException($"Unknown category '{category}'. Use: {string.Join(", ", Enum.GetNames<GameLogEventCategory>())}.");
            filter = Enum.Parse<GameLogEventCategory>(name);
        }
        return new { events = plugin.GetRecentEvents(filter, limit) };
    });

    [McpServerTool(Name = "eu5_find_country"), Description("Find countries by tag or the player's localized name, with population, army and available levies (estimate). Other countries have no display names; countries without owned locations are omitted.")]
    public string FindCountry([Description("Exact country tag, or a substring of the player's localized name. Case-insensitive.")] string query) => Run(() =>
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(query);
        return Envelope(snapshot =>
        {
            var player = snapshot.Player;
            var playerName = snapshot.Metadata.PlayerName;
            var rows = snapshot.OtherCountries.Select(row => new
            {
                row.Tag, Name = (string?)null, row.CountryId, row.Treasury, row.Population, row.ExpectedArmySize,
                row.ExpectedNavySize, row.LocationCount, Rival = (bool?)row.Rival, AtWar = (bool?)row.AtWar,
                row.Army, row.Levies
            }).Append(new
            {
                player.Tag, Name = (string?)playerName, player.CountryId, Treasury = player.Finances.Treasury,
                player.Population, ExpectedArmySize = player.Military.ExpectedArmySize,
                ExpectedNavySize = player.Military.ExpectedNavySize, player.LocationCount,
                Rival = (bool?)null, AtWar = (bool?)(snapshot.Wars.Count > 0),
                player.Military.Army, player.Military.Levies
            });
            return rows.Where(row => row.Tag.Equals(query, StringComparison.OrdinalIgnoreCase)
                || row.Name?.Contains(query, StringComparison.OrdinalIgnoreCase) == true).ToArray();
        });
    });

    [McpServerTool(Name = "eu5_compare_saves"), Description("Compare player metrics and wars/allies/subjects/rivals. Defaults to previous versus latest; supply both file names for explicit comparison.")]
    public string CompareSaves(
        [Description("File name (not a path) of the older save, e.g. autosave.eu5. Supply together with newerSave, or omit both.")] string? olderSave = null,
        [Description("File name (not a path) of the newer save. Supply together with olderSave, or omit both.")] string? newerSave = null) => Run(() =>
    {
        if ((olderSave is null) != (newerSave is null))
            throw new ArgumentException("Provide both olderSave and newerSave, or neither for previous versus latest.");
        var result = olderSave is null
            ? Eu5SaveComparison.Compare(plugin.Snapshots, null, null)
            : Eu5SaveComparison.Compare(LoadNamed(nameof(olderSave), olderSave), LoadNamed(nameof(newerSave), newerSave!));
        return new { older = Age(result.Older), dataAge = Age(result.Newer),
            metrics = result.Metrics.ToDictionary(row => row.Metric, row => (object)new { before = row.Before, after = row.After, change = row.Change }),
            wars = Changes(result.Wars), allies = Changes(result.Allies), subjects = Changes(result.Subjects), rivals = Changes(result.Rivals) };
    });

    private Eu5SaveSnapshot LoadNamed(string parameter, string fileName)
    {
        try { return plugin.Snapshots.LoadSave(fileName); }
        catch (ArgumentException exception) { throw new ArgumentException($"{parameter}: {WithoutParameterSuffix(exception)}"); }
    }

    private static string WithoutParameterSuffix(Exception exception) =>
        exception is ArgumentException { ParamName: { } name } ? exception.Message.Replace($" (Parameter '{name}')", "") : exception.Message;

    private static object Changes(Eu5ListChange change) => new { added = change.Added, removed = change.Removed };

    private string Section(Func<Eu5Snapshot, object?> select) => Run(() => Envelope(select));

    private object Envelope(Func<Eu5Snapshot, object?> select)
    {
        var save = plugin.Snapshots.LoadLatest();
        return new { dataAge = Age(save), data = select(save.Snapshot) };
    }

    private static object Age(Eu5SaveSnapshot save) => new { saveName = save.Save.FileName,
        saveWriteTimeUtc = save.Save.LastWriteTimeUtc, ageSeconds = (DateTimeOffset.UtcNow - save.Save.LastWriteTimeUtc).TotalSeconds,
        inGameDate = save.Snapshot.Metadata.Date };

    private static string Run(Func<object> action)
    {
        try { return JsonSerializer.Serialize(action(), Json); }
        catch (Exception exception) when (exception is not McpException and not OperationCanceledException)
        {
            throw new McpException($"EU5: {exception.Message}", exception);
        }
    }
}
