using System.Text.Json.Serialization;

namespace ParadoxHelper.Eu5.Snapshot;

/// <summary>Markets, goods and trades of the whole world. The rules to turn them into profit come from the installed game.</summary>
/// <param name="GameRules">Active settings of the game rules.</param>
/// <param name="Trades">Existing trades of every country.</param>
/// <param name="Routes">Only routes from or to a market where the player has trade capacity.</param>
/// <param name="SourceNames">Things that can modify trade, as <c>game folder/name</c>.</param>
/// <param name="Countries">The player, market owners and owners of land on <paramref name="Routes"/>.</param>
public sealed record Eu5TradeData(
    string Age,
    string StartDate,
    IReadOnlyList<string> GameRules,
    bool Automated,
    IReadOnlyList<Eu5TradeMarket> Markets,
    IReadOnlyList<Eu5Trade> Trades,
    IReadOnlyList<Eu5TradeRoute> Routes,
    IReadOnlyList<string> SourceNames,
    IReadOnlyList<Eu5TradeCountry> Countries);

/// <param name="OwnerId">Owner of the center location.</param>
/// <param name="Food">Food in stock.</param>
/// <param name="Discovered">The player knows the center location.</param>
/// <param name="Goods">Goods that have a price, supply, demand or an exportable amount; the others are at their base price.</param>
/// <param name="EventDemands">Demand that events added to the market; its amounts are the <c>Temporary</c> demand of the goods.</param>
public sealed record Eu5TradeMarket(
    int Id,
    int CenterId,
    int OwnerId,
    double Food,
    bool Discovered,
    IReadOnlyList<Eu5Merchant> Merchants,
    IReadOnlyList<Eu5MarketGood> Goods,
    string? Dialect = null,
    IReadOnlyList<Eu5EventDemand>? EventDemands = null);

/// <param name="Type">Entry of the game's <c>goods_demand</c> folder, which names the goods.</param>
/// <param name="Months">Months left; negative when there is no end date.</param>
public sealed record Eu5EventDemand(string Type, int Months);

/// <param name="Capacity">Trade capacity of the country in the market; <paramref name="Used"/> is assigned to trades.</param>
public sealed record Eu5Merchant(
    int CountryId,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] double Power = 0,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] double Capacity = 0,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] double Used = 0);

/// <param name="Price">Null when the save has none: the good is at its base price.</param>
/// <param name="Supply">By source, such as <c>Production</c>, <c>Trade</c> and <c>BurgherTrades</c>.</param>
/// <param name="Demand">By use, such as <c>Pops</c>, <c>Building</c>, <c>Trade</c> and <c>Temporary</c>.</param>
/// <param name="Possible">Amount that can be exported this month, including what trades already take.</param>
/// <param name="AllowedExport">Limit on further exports.</param>
public sealed record Eu5MarketGood(
    string Good,
    double? Price = null,
    IReadOnlyDictionary<string, double>? Supply = null,
    IReadOnlyDictionary<string, double>? Demand = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] double Possible = 0,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] double AllowedExport = 0);

/// <param name="CapacityMarketId">Market whose capacity the trade uses: an export when it is <paramref name="FromId"/>, otherwise an import.</param>
/// <param name="Assigned">Capacity assigned to the trade.</param>
/// <param name="Moved">Goods moved last month.</param>
/// <param name="CapacityUsed">Capacity that moving them took.</param>
public sealed record Eu5Trade(
    int OwnerId,
    int CapacityMarketId,
    int FromId,
    int ToId,
    string Good,
    double Assigned,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] double Moved = 0,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] double CapacityUsed = 0);

/// <summary>The path that the game keeps between two markets, with its costs by kind.</summary>
/// <param name="Crossed">Other countries that own land on the path.</param>
/// <param name="Undiscovered">The player does not know some location on the path.</param>
/// <param name="TollOwnerId">Owner of the sound toll on the path.</param>
public sealed record Eu5TradeRoute(
    int FromId,
    int ToId,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] double Sea = 0,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] double Land = 0,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] double Port = 0,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] double Mixed = 0,
    IReadOnlyList<int>? Crossed = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool Undiscovered = false,
    int? TollOwnerId = null);

/// <param name="Sources">Indexes into <see cref="Eu5TradeData.SourceNames"/>.</param>
/// <param name="ScaledSources">Sources that apply in part or several times.</param>
/// <param name="ExportTariffs">Rates by good that foreign merchants pay; negative rates are subventions.</param>
/// <param name="ImportTariffs">The same for imports.</param>
public sealed record Eu5TradeCountry(
    int CountryId,
    IReadOnlyList<int> Sources,
    IReadOnlyList<Eu5NamedAmount> ScaledSources,
    IReadOnlyDictionary<string, double>? ExportTariffs = null,
    IReadOnlyDictionary<string, double>? ImportTariffs = null,
    string? CourtLanguage = null,
    int? CapitalMarketId = null);
