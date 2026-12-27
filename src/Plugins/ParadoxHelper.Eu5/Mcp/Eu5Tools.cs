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

    [McpServerTool(Name = "eu5_get_status"), Description("Get EU5 process, phase, latest save age/date, ironman flag and rakaly availability. Check before analysis.")]
    public string GetStatus() => Run(() =>
    {
        var state = plugin.GetGameState();
        var save = plugin.Snapshots.LoadLatest();
        return new { processRunning = state.Running, phase = state.Phase, dataAge = Age(save),
            ironman = save.Snapshot.Metadata.Ironman, rakalyPresent = File.Exists(plugin.Rakaly.RakalyExecutablePath) };
    });

    [McpServerTool(Name = "eu5_get_country_overview"), Description("Get player identity, government, ruler and country metrics from the latest save. Start country analysis here.")]
    public string GetCountryOverview() => Section(snapshot => new { metadata = snapshot.Metadata, player = snapshot.Player });

    [McpServerTool(Name = "eu5_get_finances"), Description("Get treasury, income, expenses, maintenance, debt and inflation from the latest save. Use for budget advice.")]
    public string GetFinances() => Section(snapshot => snapshot.Player.Finances);

    [McpServerTool(Name = "eu5_get_military"), Description("Get manpower, sailors, expected forces, unit stacks and exhaustion. Use to assess military capacity.")]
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

    [McpServerTool(Name = "eu5_get_recent_events"), Description("Get newest game.log events, optionally filtered by category. Use for developments since the last save.")]
    public string GetRecentEvents(string? category = null, int limit = 50) => Run(() =>
    {
        if (limit < 1) throw new ArgumentException("limit must be at least 1.");
        GameLogEventCategory? filter = null;
        if (category is not null)
        {
            if (!Enum.TryParse<GameLogEventCategory>(category, true, out var value) || !Enum.IsDefined(value))
                throw new ArgumentException($"Unknown category '{category}'. Use: {string.Join(", ", Enum.GetNames<GameLogEventCategory>())}.");
            filter = value;
        }
        return new { events = plugin.GetRecentEvents(filter, limit) };
    });

    [McpServerTool(Name = "eu5_find_country"), Description("Find countries by tag or the player's localized name. Other countries have no display names; dead tags are omitted.")]
    public string FindCountry(string query) => Section(snapshot =>
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(query);
        var player = snapshot.Player;
        var playerName = snapshot.Metadata.PlayerName;
        var rows = snapshot.OtherCountries.Select(row => new
        {
            row.Tag, Name = (string?)null, row.CountryId, row.Treasury, row.Population, row.ExpectedArmySize,
            row.ExpectedNavySize, row.LocationCount, row.Rival, row.AtWar
        }).Append(new
        {
            player.Tag, Name = (string?)playerName, player.CountryId, Treasury = player.Finances.Treasury,
            player.Population, ExpectedArmySize = player.Military.ExpectedArmySize,
            ExpectedNavySize = player.Military.ExpectedNavySize, player.LocationCount, Rival = false, AtWar = false
        });
        return rows.Where(row => row.Tag.Equals(query, StringComparison.OrdinalIgnoreCase)
            || row.Name?.Contains(query, StringComparison.OrdinalIgnoreCase) == true).ToArray();
    });

    [McpServerTool(Name = "eu5_compare_saves"), Description("Compare player metrics and wars/allies/subjects/rivals. Defaults to previous versus latest; supply both file names for explicit comparison.")]
    public string CompareSaves(string? olderSave = null, string? newerSave = null) => Run(() =>
    {
        var result = Eu5SaveComparison.Compare(plugin.Snapshots, olderSave, newerSave);
        return new { older = Age(result.Older), dataAge = Age(result.Newer),
            metrics = result.Metrics.ToDictionary(row => row.Metric, row => (object)new { before = row.Before, after = row.After, change = row.Change }),
            wars = Changes(result.Wars), allies = Changes(result.Allies), subjects = Changes(result.Subjects), rivals = Changes(result.Rivals) };
    });

    private static object Changes(Eu5ListChange change) => new { added = change.Added, removed = change.Removed };

    private string Section(Func<Eu5Snapshot, object?> select) => Run(() =>
    {
        var save = plugin.Snapshots.LoadLatest();
        return new { dataAge = Age(save), data = select(save.Snapshot) };
    });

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
