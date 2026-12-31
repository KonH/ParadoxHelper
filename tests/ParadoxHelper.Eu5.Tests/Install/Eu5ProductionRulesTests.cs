using ParadoxHelper.Eu5.Install;

namespace ParadoxHelper.Eu5.Tests.Install;

public sealed class Eu5ProductionRulesTests : IDisposable
{
    private readonly GameInstallFixture fixture = new();

    public void Dispose() => fixture.Dispose();

    [Fact]
    public void A_missing_rules_folder_is_an_error()
    {
        Directory.Delete(Path.Combine(fixture.Install.Root, "game", "in_game", "common", "building_types"), true);

        var error = Assert.Throws<Eu5InstallException>(() => Eu5ProductionRules.Read(fixture.Install));

        Assert.Contains("building_types", error.Message);
    }

    [Fact]
    public void A_missing_employment_size_is_an_error()
    {
        var path = Path.Combine(fixture.Install.Root, "game", "in_game", "common", "building_types", "buildings.txt");
        File.WriteAllText(path, File.ReadAllText(path).Replace("\temployment_size = 0.1\r\n", "", StringComparison.Ordinal).Replace("\temployment_size = 0.1\n", "", StringComparison.Ordinal));

        var error = Assert.Throws<Eu5InstallException>(() => Eu5ProductionRules.Read(fixture.Install));

        Assert.Contains("employment_size", error.Message);
    }

    [Fact]
    public void A_produced_method_without_output_is_an_error()
    {
        var path = Path.Combine(fixture.Install.Root, "game", "in_game", "common", "building_types", "buildings.txt");
        File.WriteAllText(path, File.ReadAllText(path).Replace("produced = tools output = 1", "produced = tools", StringComparison.Ordinal));

        var error = Assert.Throws<Eu5InstallException>(() => Eu5ProductionRules.Read(fixture.Install));

        Assert.Contains("output", error.Message);
    }

    [Fact]
    public void An_unknown_script_value_is_an_error()
    {
        var path = Path.Combine(fixture.Install.Root, "game", "in_game", "common", "building_types", "buildings.txt");
        File.WriteAllText(path, File.ReadAllText(path).Replace("employment_size = 0.1", "employment_size = missing_employment", StringComparison.Ordinal));

        var error = Assert.Throws<Eu5InstallException>(() => Eu5ProductionRules.Read(fixture.Install));

        Assert.Contains("missing_employment", error.Message);
    }
}
