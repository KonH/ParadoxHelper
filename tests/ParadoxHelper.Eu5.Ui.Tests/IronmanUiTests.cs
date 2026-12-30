using Avalonia.Headless.XUnit;
using ParadoxHelper.Eu5.Analysis;
using ParadoxHelper.Eu5.Runtime;
using ParadoxHelper.Eu5.Saves;
using ParadoxHelper.Eu5.Snapshot;

namespace ParadoxHelper.Eu5.Ui.Tests;

[Trait("Category", "Integration")]
public sealed class IronmanUiTests
{
    [AvaloniaTheory]
    [InlineData("ironman.eu5", "Ironman")]
    [InlineData("not_ironman.eu5", "Not ironman")]
    public async Task PageShowsIronmanStateOfBinarySaveThroughRealRakaly(string fileName, string expected)
    {
        using var fixture = new UiFixture();
        File.Copy(Path.Combine(AppContext.BaseDirectory, "Saves", "Fixtures", fileName), Path.Combine(fixture.Root, fileName));
        var service = new Eu5SnapshotService(new Eu5SaveLocator(fixture.Root), new Eu5SnapshotCache(Path.Combine(fixture.Root, "real-cache")));
        var plugin = new Eu5Plugin(service, fixture.Root, fixture.Process);
        var ui = new Eu5GameUi();
        using var session = ui.GetSession(plugin, new RecordingContext(), new Eu5SessionOptions
        {
            Store = new Eu5UiStateStore(Path.Combine(fixture.Root, "ui-state.json")),
            SaveGamesDirectory = fixture.Root
        });

        ui.CreateMainView(plugin, new RecordingContext());
        await session.RefreshTask;

        Assert.Null(session.Error);
        Assert.Equal(expected, session.IronmanText);
    }
}
