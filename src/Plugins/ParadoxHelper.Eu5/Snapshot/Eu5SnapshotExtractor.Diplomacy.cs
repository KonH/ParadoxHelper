using System.Globalization;
using ParadoxHelper.Eu5.Clausewitz;

namespace ParadoxHelper.Eu5.Snapshot;

public sealed partial class Eu5SnapshotExtractor
{
    private static void ReadOrganizations(Eu5SnapshotParse parse, State state) => parse.ReadDatabaseEntries(_ =>
    {
        string? type = null;
        int? target = null, leader = null;
        var members = new List<int>();
        var policies = new List<(string Date, string Policy)>();
        var statuses = new Dictionary<string, IReadOnlyList<int>>();
        List<string> variables = [];
        string[] modifiers = [];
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
                case "leader":
                    leader = parse.ReadInt();
                    break;
                case "all_members":
                    parse.ReadObject(_ => parse.Skip(), member => members.Add(parse.ParseInt(member)));
                    break;
                case "implemented_laws":
                    policies.AddRange(parse.Value().Children().Select(law => (
                        law.OptScalar("date", parse) ?? throw parse.Error("law of an international organization is missing date"),
                        law.OptScalar("object", parse) ?? throw parse.Error("law of an international organization is missing its policy"))));
                    break;
                case "countries_with_special_status_v2":
                    parse.ReadObject(status =>
                    {
                        var holders = new List<int>();
                        parse.ReadObject(_ => parse.Skip(), member => holders.Add(parse.ParseInt(member)));
                        statuses[status] = holders;
                    });
                    break;
                case "variables":
                    variables = ReadVariables(parse, state);
                    break;
                case "timed_modifiers":
                    modifiers = ModifierNames(parse.Value(), parse);
                    break;
                default:
                    parse.Skip();
                    break;
            }
        }, onUnkeyedObject: parse.Skip); // map_color=rgb { 1 2 3 }
        state.Organizations.Add(new(type ?? throw parse.Error("international organization is missing type"), members,
            policies.OrderBy(law => DateKey(law.Date)).Select(law => law.Policy).ToArray(), statuses, variables, modifiers, target, leader));
    });

    private static List<string> ReadVariables(Eu5SnapshotParse parse, State state)
    {
        var names = new List<string>();
        parse.ReadObject(field =>
        {
            if (field != "data")
            {
                parse.Skip();
                return;
            }

            parse.ReadObject(_ => parse.Skip(), onUnkeyedObject: () => parse.ReadObject(inner =>
            {
                if (inner == "flag")
                    names.Add(state.Shared(parse.ReadScalar()));
                else
                    parse.Skip();
            }));
        });
        return names;
    }

    private static string[] ModifierNames(ClausewitzNode node, Eu5SnapshotParse parse) => node.TryGet("timed_modifiers", out var modifiers)
        ? modifiers.Children().Select(modifier => modifier.OptScalar("modifier", parse) ?? throw parse.Error("timed modifier is missing its name")).ToArray()
        : [];

    private static long DateKey(string date)
    {
        long key = 0;
        foreach (var part in date.Split('.').Take(3))
            key = key * 100 + (int.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number : throw new InvalidDataException($"Expected a date, got '{date}'."));
        return key;
    }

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
        state.Wars.Select(war => new Eu5WorldWar(Side(war, "Attacker"), Side(war, "Defender"),
            war.CivilWar && war.Participants.Any(country => country.CountryId == war.OriginalAttacker && country.Status == "Active") ? war.OriginalAttacker : null)).ToArray(),
        // The two sides of a pair can disagree, so the later date of both counts.
        state.LastWars.Where(pair => pair.Key.From == state.PlayedCountryId || pair.Key.To == state.PlayedCountryId)
            .GroupBy(pair => pair.Key.From == state.PlayedCountryId ? pair.Key.To : pair.Key.From)
            .Select(pair => new Eu5LastWar(pair.Key, pair.MaxBy(war => DateKey(war.Value)).Value)).ToArray(),
        state.Countries.Values.Where(country => country.Variables.Count + country.Modifiers.Length + country.Reforms.Count > 0)
            .Select(country => new Eu5CountryFacts(country.Id, country.Variables, country.Modifiers, country.Reforms)).ToArray());

    private static int[] Side(WarDraft war, string side) => war.Participants
        .Where(country => country.Status == "Active" && country.Side == side).Select(country => country.CountryId).ToArray();

    private sealed partial class State
    {
        public List<Eu5WorldOrganization> Organizations { get; } = [];
        public List<Eu5CasusBelli> CasusBelli { get; } = [];
        public Dictionary<(int From, int To), string> LastWars { get; } = new();
    }
}
