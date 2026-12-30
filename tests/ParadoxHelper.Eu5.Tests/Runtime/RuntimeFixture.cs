using ParadoxHelper.Eu5.Install;
using ParadoxHelper.Eu5.Logs;
using ParadoxHelper.Eu5.Runtime;
using ParadoxHelper.Eu5.Saves;
using ParadoxHelper.Eu5.Snapshot;

namespace ParadoxHelper.Eu5.Tests.Runtime;

public sealed class RuntimeFixture : IDisposable
{
    public string Root { get; } = Path.Combine(Path.GetTempPath(), "ParadoxHelper.RuntimeTests", Guid.NewGuid().ToString("N"));
    public string Text { get; } = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Snapshot", "Fixtures", "mini_save.eu5"));
    public Eu5SnapshotCache Cache { get; }
    public Eu5SnapshotService Service { get; }
    public Eu5Plugin Plugin { get; }
    public int Melts { get; private set; }
    public Func<string, TextReader>? MeltOverride { get; set; }

    public RuntimeFixture()
    {
        Directory.CreateDirectory(Root);
        Cache = new Eu5SnapshotCache(Path.Combine(Root, "cache"));
        Service = new(new Eu5SaveLocator(Root), Cache, path =>
        {
            Melts++;
            return MeltOverride is null ? new StringReader(Text) : MeltOverride(path);
        });
        File.Copy(Path.Combine(AppContext.BaseDirectory, "Logs", "Fixtures", "game_events.log"), Path.Combine(Root, "game.log"));
        Plugin = new(Service, Root, new StoppedProcess(), gameFiles: new Eu5GameFiles(new Eu5InstallLocator(() => null, () => null)));
    }

    public string Save(string name = "latest.eu5", int daysAgo = 0)
    {
        var path = Path.Combine(Root, name);
        File.WriteAllText(path, "fixture save");
        File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddDays(-daysAgo));
        return path;
    }

    public void Dispose() => Directory.Delete(Root, true);
    private sealed class StoppedProcess : IEu5ProcessDetector { public bool IsRunning => false; }
}
