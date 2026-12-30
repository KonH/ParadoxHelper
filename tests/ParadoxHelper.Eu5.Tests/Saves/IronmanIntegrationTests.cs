using System.Text.Json;
using ParadoxHelper.Eu5.Logs;
using ParadoxHelper.Eu5.Mcp;
using ParadoxHelper.Eu5.Runtime;
using ParadoxHelper.Eu5.Saves;
using ParadoxHelper.Eu5.Snapshot;

namespace ParadoxHelper.Eu5.Tests.Saves;

[Trait("Category", "Integration")]
public sealed class IronmanIntegrationTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "ParadoxHelper.IronmanTests", Guid.NewGuid().ToString("N"));

    [Theory]
    [InlineData("ironman.eu5", true)]
    [InlineData("not_ironman.eu5", false)]
    public void Status_reports_ironman_of_binary_save_through_real_rakaly(string fileName, bool expected)
    {
        ReferenceSave.RequireRakaly();
        Directory.CreateDirectory(_root);
        File.Copy(Path.Combine(AppContext.BaseDirectory, "Saves", "Fixtures", fileName), Path.Combine(_root, fileName));
        var service = new Eu5SnapshotService(new Eu5SaveLocator(_root), new Eu5SnapshotCache(Path.Combine(_root, "cache")));
        var plugin = new Eu5Plugin(service, _root, processDetector: new Stopped());

        using var status = JsonDocument.Parse(new Eu5Tools(plugin).GetStatus());

        Assert.Equal(expected, status.RootElement.GetProperty("ironman").GetBoolean());
        Assert.Equal(expected, service.LoadLatest().Snapshot.Metadata.Ironman);
    }

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
    }

    private sealed class Stopped : IEu5ProcessDetector
    {
        public bool IsRunning => false;
    }
}
