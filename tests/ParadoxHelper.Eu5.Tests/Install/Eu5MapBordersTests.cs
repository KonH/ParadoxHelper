using ParadoxHelper.Eu5.Install;

namespace ParadoxHelper.Eu5.Tests.Install;

public sealed class Eu5MapBordersTests : IDisposable
{
    private readonly GameInstallFixture fixture = new();

    public void Dispose() => fixture.Dispose();

    [Fact]
    public void Borders_join_touching_locations_and_straits_but_not_across_water_waste_or_canals()
    {
        // The first and last column touch too: the map wraps around.
        Draw(
            "home_1 home_1 home_2 home_lake home_3 sea_1 near_1",
            "home_1 home_1 home_2 home_lake home_3 sea_1 near_1",
            "home_4 home_4 home_2 home_lake home_3 sea_1 sea_1",
            "home_4 home_5 home_5 home_lake home_3 sea_1 sea_1",
            "sea_1 sea_1 sea_1 sea_1 sea_1 sea_1 sea_1",
            "other_1 other_waste other_2 other_2 other_3 other_3 sea_1",
            "other_1 other_waste other_2 other_2 other_3 other_3 sea_1");

        var borders = fixture.Files.GetBorders(fixture.Install);

        Assert.Equal(["home_1-home_2", "home_1-home_4", "home_1-near_1", "home_2-home_4", "home_2-home_5", "home_4-home_5", "other_2-other_3"], Names(borders.Land));
        Assert.Equal(["home_3-near_1"], Names(borders.Straits));
    }

    [Fact]
    public void Broken_map_files_are_errors()
    {
        Assert.Contains("00_default.txt", Error());

        Draw("home_1 home_2");
        File.WriteAllText(fixture.Install.AdjacenciesPath, "From;To;Type\nhome_1;atlantis;sea\n");
        Assert.Contains("'home_1' - 'atlantis'", Error());

        MapImage.Write(fixture.Install.LocationImagePath, [[1, 2]], colorType: 6);
        Assert.Contains("8-bit RGB PNG", Error());

        File.WriteAllText(fixture.Install.LocationImagePath, "not an image at all");
        Assert.Contains("not a PNG image", Error());

        File.WriteAllText(fixture.Install.LocationColorsPath, "home_1 = 000001\nhome_2 = 000001\n");
        Assert.Contains("1 of 36 locations have their own color", Error());

        string Error() => Assert.Throws<Eu5InstallException>(() => fixture.Files.GetBorders(fixture.Install)).Message;
    }

    private void Draw(params string[] rows)
    {
        var names = fixture.Files.GetMap(fixture.Install).LocationNames;
        Directory.CreateDirectory(Path.GetDirectoryName(fixture.Install.LocationColorsPath)!);
        File.WriteAllLines(fixture.Install.LocationColorsPath, names.Select((name, index) => $"{name} = {Color(index):x} # comment").Prepend("#Test"));
        File.WriteAllText(fixture.Install.AdjacenciesPath, "From;To;Type;Through\nnear_1;home_3;sea;sea_1\nhome_1;other_1;canal;sea_1\n");
        MapImage.Write(fixture.Install.LocationImagePath, rows.Select(row => row.Split(' ').Select(name => Color(names.ToList().IndexOf(name))).ToArray()).ToArray());

        static int Color(int index) => (index + 1) * 0x0F1B07 & 0xFFFFFF;
    }

    private string[] Names(IEnumerable<(int First, int Second)> pairs)
    {
        var names = fixture.Files.GetMap(fixture.Install).LocationNames;
        return pairs.Select(pair => $"{names[pair.First - 1]}-{names[pair.Second - 1]}").Order(StringComparer.Ordinal).ToArray();
    }
}
