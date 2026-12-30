using System.Diagnostics;
using ParadoxHelper.Eu5.Install;
using Xunit.Abstractions;

namespace ParadoxHelper.Eu5.Tests.Developer;

/// <summary>Checks the borders of the installed game map (read-only).</summary>
[Trait("Category", "Developer")]
public sealed class RealMapBordersTests(ITestOutputHelper output)
{
    [Fact]
    public void Known_neighbors_touch_on_the_installed_map()
    {
        var files = new Eu5GameFiles();
        var install = files.Locate();
        var ids = files.GetMap(install).LocationNames.Select((name, index) => (name, index)).ToDictionary(pair => pair.name, pair => pair.index + 1);
        var timer = Stopwatch.StartNew();

        var borders = files.GetBorders(install);

        output.WriteLine($"{borders.Land.Count} land borders, {borders.Straits.Count} straits, {timer.ElapsedMilliseconds} ms");
        Assert.Contains(Pair("stockholm", "norrtalje"), borders.Land);
        Assert.Contains(Pair("messina", "reggiocal"), borders.Straits);
        Assert.DoesNotContain(Pair("messina", "reggiocal"), borders.Land);
        var linked = borders.Land.Concat(borders.Straits).SelectMany(pair => new[] { pair.First, pair.Second }).ToHashSet();
        var ownable = files.GetMap(install).Areas.Sum(area => area.LocationIds.Count);
        output.WriteLine($"{linked.Count} of {ownable} ownable locations have a neighbor");
        Assert.True(linked.Count > ownable * 0.9);

        (int, int) Pair(string first, string second) => ids[first] < ids[second] ? (ids[first], ids[second]) : (ids[second], ids[first]);
    }
}
