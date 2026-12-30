namespace ParadoxHelper.Eu5.Snapshot;

public sealed partial class Eu5SnapshotExtractor
{
    private static void ReadOrganizations(Eu5SnapshotParse parse, State state) => parse.ReadDatabaseEntries(_ =>
    {
        string? type = null;
        int? target = null;
        var members = new List<int>();
        parse.ReadObject(field =>
        {
            switch (field)
            {
                case "type":
                    type = parse.ReadScalar();
                    break;
                case "target":
                    target = parse.ReadInt();
                    break;
                case "all_members":
                    parse.ReadObject(_ => parse.Skip(), member => members.Add(parse.ParseInt(member)));
                    break;
                default:
                    parse.Skip();
                    break;
            }
        }, onUnkeyedObject: parse.Skip); // map_color=rgb { 1 2 3 }
        state.Organizations.Add(new(type ?? throw parse.Error("international organization is missing type"), members, target));
    });

    private static void ReadCasusBelli(Eu5SnapshotParse parse, State state)
    {
        var node = parse.Value();
        var type = !node.TryGet("named_targets", out var targets) ? null : targets.Children()
            .Where(target => target.OptScalar("flag", parse) == "casus_belli")
            .Select(target => target.TryGet("target", out var value) ? value.OptScalar("object", parse) : null).FirstOrDefault();
        state.CasusBelli.Add(new(
            type ?? throw parse.Error("casus_belli is missing its type"),
            node.OptInt("first", parse) ?? throw parse.Error("casus_belli is missing first"),
            node.OptInt("second", parse) ?? throw parse.Error("casus_belli is missing second"),
            node.OptScalar("expiration_date", parse)));
    }

    private static Eu5WorldDiplomacy BuildDiplomacy(State state) => new(
        state.Links.Where(link => link.Kind != "dependency" && link.Relation is not null)
            .Select(link => new Eu5WorldRelation(link.Relation!, link.First, link.Second)).ToArray(),
        state.Organizations,
        state.CasusBelli,
        state.Wars.Select(war => new Eu5WorldWar(Side(war, "Attacker"), Side(war, "Defender"))).ToArray(),
        state.LastWars.Where(pair => pair.Key.From == state.PlayedCountryId)
            .Select(pair => new Eu5LastWar(pair.Key.To, pair.Value.Date, pair.Value.Score)).ToArray());

    private static int[] Side(WarDraft war, string side) => war.Participants
        .Where(country => country.Status == "Active" && country.Side == side).Select(country => country.CountryId).ToArray();

    private sealed partial class State
    {
        public List<Eu5WorldOrganization> Organizations { get; } = [];
        public List<Eu5CasusBelli> CasusBelli { get; } = [];
        public Dictionary<(int From, int To), (string Date, double? Score)> LastWars { get; } = new();
    }
}
