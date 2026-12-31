using System.Globalization;
using System.Text;
using ParadoxHelper.Eu5.Analysis;
using ParadoxHelper.Eu5.Install;
using ParadoxHelper.Eu5.Runtime;
using ParadoxHelper.Eu5.Saves;
using ParadoxHelper.Eu5.Snapshot;
using ParadoxHelper.Eu5.Tests.Install;

namespace ParadoxHelper.Eu5.Tests.Analysis;

/// <summary>A generated save on the map of <see cref="GameInstallFixture"/>: PLR produces in market 0, can export to market 1 and may import from market 2.</summary>
public abstract class ProductionSaveTests : IDisposable
{
    protected const int Home = 1, Near = 8, Far = 14;
    protected const int Plr = 1, Foe = 2, Oth = 3;

    private protected readonly GameInstallFixture fixture = new();
    protected readonly List<string> homeGoods = [];
    protected readonly List<string> nearGoods = [];
    protected readonly List<string> farGoods = [];
    protected readonly List<(int Capacity, int From, int To, string Good, double Size)> trades = [];
    protected string buildings = "";
    protected string advances = "tools_advance=yes silk_advance=yes";
    protected string rank = "town";
    protected string wars = "";
    protected double unemployed = 1;
    protected double capacity = 10;
    protected double used;
    protected double farCapacity;
    protected double farUsed;
    protected double nearCapacity;
    protected int farOwner = Foe;
    protected bool route = true;
    protected bool importRoute;
    protected string date = "1400.1.1";
    public void Dispose() => fixture.Dispose();

    protected void StockHome()
    {
        homeGoods.Add(Good("iron", 2, 10, 1));
        homeGoods.Add(Good("tools", 2, 0, 0));
        homeGoods.Add(Good("stone", 1, 0, 0, trade: 8));
    }

    protected void OfferExport(string good, double buy, double sell)
    {
        if (homeGoods.All(item => !item.StartsWith(good + "=", StringComparison.Ordinal)))
            homeGoods.Add(Good(good, buy, 0, 0));
        nearGoods.Add(Good(good, sell, 0, 0));
    }

    protected static string Good(string good, double price, double production, double demand, double trade = 0) =>
        string.Create(CultureInfo.InvariantCulture,
            $"{good}={{ price={price} supplied={{ Production={production + 100000} Trade={trade} }} demanded={{ Pops={demand + 100000} }} possible={Math.Max(0, production + trade - demand)} allowed_export_amount={Math.Max(0, production + trade - demand)} }}");

    protected static string Shallow(string good, double price, double production, double demand, double trade = 0, double tradeDemand = 0) =>
        string.Create(CultureInfo.InvariantCulture,
            $"{good}={{ price={price} supplied={{ Production={production} Trade={trade} }} demanded={{ Pops={demand} Trade={tradeDemand} }} possible={Math.Max(0, production + trade - demand - tradeDemand)} allowed_export_amount={Math.Max(0, production + trade - demand - tradeDemand)} }}");

    protected Eu5SaveWorld World()
    {
        var save = new StringBuilder("SAV0\nmetadata={\n");
        save.Append($"date={date} version=\"1.4.10\" code_version_info={{ game_code_info={{ code_hash_long=\"{GameInstallFixture.CodeHash}\" }} }}\n");
        save.Append($"compatibility={{ locations={{ {string.Join(' ', fixture.Files.GetMap(fixture.Install).LocationNames)} }} }} }}\n");
        save.Append("current_age=age_1\nstart_date=1337.4.1\n");
        save.Append($"countries={{ tags={{ 1=PLR 2=FOE 3=OTH }} database={{\n1={{ country_name=\"PLR\" capital={Home} researched_advances={{ {advances} }} }}\n2={{ country_name=\"FOE\" }}\n3={{ country_name=\"OTH\" }}\n}} }}\n");
        save.Append($"market_manager={{ database={{\n0={{ center={Home} food=100 merchant={{ country={Plr} power=5 capacity={capacity.ToString(CultureInfo.InvariantCulture)} used={used.ToString(CultureInfo.InvariantCulture)} }} goods={{ {string.Join(' ', homeGoods)} }} }}\n");
        save.Append($"1={{ center={Near} food=100 merchant={{ country={Plr} power=5 capacity={nearCapacity.ToString(CultureInfo.InvariantCulture)} used={nearCapacity.ToString(CultureInfo.InvariantCulture)} }} goods={{ {string.Join(' ', nearGoods)} }} }}\n");
        if (farGoods.Count > 0)
            save.Append($"2={{ center={Far} food=100 merchant={{ country={Plr} power=5 capacity={farCapacity.ToString(CultureInfo.InvariantCulture)} used={farUsed.ToString(CultureInfo.InvariantCulture)} }} goods={{ {string.Join(' ', farGoods)} }} }}\n");
        save.Append("} }\n");
        var paths = new List<string>();
        var orders = new List<string>();
        foreach (var (index, trade) in trades.Index())
        {
            paths.Add($"{100 + index}={{ from={trade.From} to={trade.To} }}");
            orders.Add(string.Create(CultureInfo.InvariantCulture, $"{200 + index}={{ trade_owner={Plr} capacity={trade.Capacity} size={trade.Size} effect={trade.Size} cached={trade.Size} which={trade.Good} trade_path={100 + index} }}"));
        }

        var pairs = new List<string>();
        if (route)
            pairs.Add($"{{ from=0 to=1 path={{ {Home} {Near} }} cost=1 }}");
        if (route && farGoods.Count > 0)
            pairs.Add($"{{ from=0 to=2 path={{ {Home} {Far} }} cost=1 trade_land_cost=140 }}");
        if (importRoute)
            pairs.Add($"{{ from=2 to=0 path={{ {Far} {Home} }} cost=1 }}");
        save.Append($"trade_manager={{ database={{ {string.Join(' ', orders)} }} }}\n");
        save.Append($"trade_path_manager={{ database={{ {string.Join(' ', paths)} }} market_pair_costs={{ {string.Join(' ', pairs)} }} }}\n");
        save.Append($"war_manager={{ database={{ {wars} }} }}\n");
        save.Append($"terra_incognita={{ countries={{ {Plr}={{ 0 40 }} }} }}\n");
        save.Append($"locations={{ locations={{ {Home}={{ owner={Plr} market=0 rank={rank} development=10 market_access=1 raw_material=iron population={{ pop_stats={{ burghers={{ unemployed={unemployed.ToString(CultureInfo.InvariantCulture)} population_ratio=1 }} peasants={{ unemployed=2 population_ratio=2 }} }} }} }} {Near}={{ owner={Foe} market=1 rank=town }}{(farGoods.Count > 0 ? $" {Far}={{ owner={farOwner} market=2 rank=town }}" : "")} }} }}\n");
        if (buildings.Length > 0)
            save.Append($"building_manager={{ database={{ {buildings} }} }}\n");
        save.Append($"played_country={{ country={Plr} }}\n");
        var (snapshot, world) = new Eu5SnapshotExtractor().ExtractAll(new StringReader(save.ToString()));
        return new(new(new Eu5SaveInfo("test.eu5", default, false), snapshot), world);
    }
}
