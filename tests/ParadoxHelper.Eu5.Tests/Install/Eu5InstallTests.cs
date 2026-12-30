using ParadoxHelper.Core;
using ParadoxHelper.Eu5.Install;

namespace ParadoxHelper.Eu5.Tests.Install;

public sealed class Eu5InstallTests : IDisposable
{
    private readonly GameInstallFixture fixture = new();

    public void Dispose() => fixture.Dispose();

    [Fact]
    public void Install_is_found_in_the_steam_library_that_contains_the_game()
    {
        var steam = Path.Combine(fixture.Root, "steam");
        var library = Path.Combine(fixture.Root, "library");
        WriteFile(Path.Combine(steam, "steamapps", "libraryfolders.vdf"),
            $"\"libraryfolders\"\n{{\n\t\"0\"\n\t{{\n\t\t\"path\"\t\t\"{Escape(steam)}\"\n\t}}\n\t\"1\"\n\t{{\n\t\t\"path\"\t\t\"{Escape(library)}\"\n\t}}\n}}");
        var locator = new Eu5InstallLocator(() => null, () => steam);
        Assert.Contains("no Steam library contains it", Assert.Throws<Eu5InstallException>(locator.Locate).Message);

        WriteFile(Path.Combine(library, "steamapps", "appmanifest_3450310.acf"), "\"AppState\"\n{\n\t\"appid\"\t\t\"3450310\"\n\t\"installdir\"\t\t\"EU5\"\n}");
        Assert.Contains("is not an EU5 install", Assert.Throws<Eu5InstallException>(locator.Locate).Message);

        var game = Path.Combine(library, "steamapps", "common", "EU5");
        Directory.CreateDirectory(Path.GetDirectoryName(game)!);
        Directory.Move(fixture.Install.Root, game);
        Assert.Equal(game, locator.Locate().Root);
    }

    [Fact]
    public void Override_from_settings_wins_and_a_wrong_one_is_an_error()
    {
        Eu5Install Locate(string? value) => new Eu5InstallLocator(() => value, () => throw new InvalidOperationException("Steam must not be asked")).Locate();

        Assert.Equal(fixture.Install.Root, Locate(fixture.Install.Root).Root);
        Assert.Contains("must be an absolute path", Assert.Throws<Eu5InstallException>(() => Locate("EU5")).Message);
        Assert.Contains("is not an EU5 install", Assert.Throws<Eu5InstallException>(() => Locate(fixture.Root)).Message);
        Assert.Contains("Set the EU5 install folder", Assert.Throws<Eu5InstallException>(new Eu5InstallLocator(() => " ", () => null).Locate).Message);
    }

    [Fact]
    public void Plugin_setting_is_read_from_the_shared_settings_file()
    {
        var data = Path.Combine(fixture.Root, "data");
        string? Read() => PluginSettingsFile.ReadText("eu5", Eu5InstallLocator.SettingKey, data);

        Assert.Null(Read());
        WriteFile(Path.Combine(data, "settings.json"), "{\"pluginSettings\":{\"eu5\":{}}}");
        Assert.Null(Read());
        WriteFile(Path.Combine(data, "settings.json"), "{\"pluginSettings\":{\"eu5\":{\"installPath\":\"C:\\\\EU5\"}}}");
        Assert.Equal(@"C:\EU5", Read());
        WriteFile(Path.Combine(data, "settings.json"), "{\"pluginSettings\":{\"eu5\":{\"installPath\":5}}}");
        Assert.Throws<InvalidDataException>(Read);
        WriteFile(Path.Combine(data, "settings.json"), "{");
        var error = Assert.Throws<Eu5InstallException>(new Eu5InstallLocator(Read, () => null).Locate);
        Assert.Contains("settings.json", error.Message);
    }

    [Theory]
    [InlineData(0)]
    [InlineData((1 << 20) - 20)]
    [InlineData((1 << 20) + 5)]
    public void Build_is_recognized_by_the_code_hash_in_the_executable(int offset)
    {
        fixture.WriteExecutable(GameInstallFixture.CodeHash, offset);

        Assert.True(fixture.Install.IsBuild(GameInstallFixture.CodeHash));
        Assert.False(fixture.Install.IsBuild("f" + GameInstallFixture.CodeHash[1..]));
    }

    [Fact]
    public void Map_numbers_every_location_and_keeps_only_ownable_ones_in_areas()
    {
        var map = Eu5MapCatalog.Read(fixture.Install);

        Assert.Equal(36, map.LocationNames.Count);
        Assert.Equal(("home_1", "sea_1"), (map.LocationNames[0], map.LocationNames[35]));
        Assert.Equal(["home_area", "near_area", "rich_area", "mid_area", "other_area", "big_area"], map.Areas.Select(area => area.Name));
        // home_4 to home_6 share their province block with a flag; home_lake has id 4.
        Assert.Equal([1, 2, 3, 5, 6, 7], map.Areas[0].LocationIds);
        Assert.Equal("home_region", map.Areas[0].Region);
        Assert.Equal(new Eu5GreatPowerRules(15, 10, 5), map.GreatPower);
    }

    [Fact]
    public void Changed_game_files_are_read_again_and_broken_ones_are_an_error()
    {
        var files = fixture.Files;
        Assert.Same(files.GetMap(fixture.Install), files.GetMap(fixture.Install));

        File.WriteAllText(fixture.Install.DefinesPath, File.ReadAllText(fixture.Install.DefinesPath).Replace("POINTS_THRESHOLD = 15", "POINTS_THRESHOLD = 200"));
        Assert.Equal(200, files.GetMap(fixture.Install).GreatPower.GreatPowerPoints);

        File.WriteAllText(fixture.Install.DefinesPath, "NDiplomacy = { }");
        Assert.Contains("GREAT_POWER_POINTS_THRESHOLD", Assert.Throws<Eu5InstallException>(() => files.GetMap(fixture.Install)).Message);
        File.Delete(fixture.Install.DefinesPath);
        Assert.Contains("Cannot read the EU5 game file", Assert.Throws<Eu5InstallException>(() => files.GetMap(fixture.Install)).Message);
    }

    private static string Escape(string path) => path.Replace(@"\", @"\\");

    private static void WriteFile(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }
}
