using System.Text.RegularExpressions;
using ParadoxHelper.Eu5.Tests.Runtime;

namespace ParadoxHelper.Eu5.Tests.Analysis;

internal static partial class ComparisonFixture
{
    public static readonly DateTime PreviousTime = new(2026, 1, 1, 10, 0, 0, DateTimeKind.Utc);
    public static readonly DateTime LatestTime = new(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);

    /// <summary>Two saves with deterministic write times; the previous one has other metrics, wars and no diplomacy partners.</summary>
    public static void Prepare(RuntimeFixture fixture)
    {
        var previous = fixture.Save("previous.eu5");
        File.SetLastWriteTimeUtc(previous, PreviousTime);
        File.SetLastWriteTimeUtc(fixture.Save(), LatestTime);
        fixture.MeltOverride = _ => new StringReader(fixture.Text.Replace("197468.6", "197400.6")
            .Replace("NORMAL_WAR_NAME", "OLD_WAR").Replace("prestige=55", "prestige=50"));
        var snapshot = fixture.Service.LoadSave("previous.eu5").Snapshot;
        fixture.Cache.WriteAtomic(fixture.Cache.GetCacheFilePath(previous), snapshot with
        {
            Diplomacy = snapshot.Diplomacy with { Allies = [], Subjects = [], Rivals = [] }
        });
        fixture.MeltOverride = null;
    }

    public static string NormalizeAge(string json) => AgeSeconds().Replace(json, "\"ageSeconds\":0");

    [GeneratedRegex("\"ageSeconds\":[0-9.eE+-]+")]
    private static partial Regex AgeSeconds();
}
