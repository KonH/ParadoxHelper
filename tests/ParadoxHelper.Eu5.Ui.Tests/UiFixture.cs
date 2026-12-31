using ParadoxHelper.Eu5;
using ParadoxHelper.Eu5.Install;
using ParadoxHelper.Eu5.Logs;
using ParadoxHelper.Eu5.Runtime;
using ParadoxHelper.Eu5.Saves;
using ParadoxHelper.Eu5.Snapshot;
using ParadoxHelper.Ui;

namespace ParadoxHelper.Eu5.Ui.Tests;

public sealed class UiFixture : IDisposable
{
    public string Root { get; } = Path.Combine(Path.GetTempPath(), "ParadoxHelper.Eu5.Ui.Tests", Guid.NewGuid().ToString("N"));
    public string Text { get; } = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Snapshot", "Fixtures", "mini_save.eu5"));
    public Eu5SnapshotCache Cache { get; }
    public Eu5SnapshotService Service { get; }
    public Eu5Plugin Plugin { get; }
    public MutableProcess Process { get; }
    public Func<string, TextReader>? MeltOverride { get; set; }

    public UiFixture(bool gameRunning = false, Func<string?>? installPath = null)
    {
        Directory.CreateDirectory(Root);
        Cache = new Eu5SnapshotCache(Path.Combine(Root, "cache"));
        Service = new(new Eu5SaveLocator(Root), Cache, path =>
        {
            MeltCount++;
            if (MeltOverride is not null) return MeltOverride(path);
            return new StringReader(Text);
        }, new Eu5GameFiles(new Eu5InstallLocator(installPath ?? (() => null), () => null)));
        File.Copy(Path.Combine(AppContext.BaseDirectory, "Logs", "Fixtures", "game_events.log"), Path.Combine(Root, "game.log"));
        File.Copy(Path.Combine(AppContext.BaseDirectory, "Logs", "Fixtures", "debug_state_transitions.log"), Path.Combine(Root, "debug.log"));
        Process = new MutableProcess { IsRunning = gameRunning };
        var playbooks = Directory.CreateDirectory(Path.Combine(Root, "playbooks")).FullName;
        File.WriteAllText(Path.Combine(playbooks, "war-readiness.md"), "# War readiness");
        Plugin = new(Service, Root, Process, playbooksDirectory: playbooks);
    }

    public int MeltCount { get; private set; }

    public string Save(string name = "latest.eu5", int daysAgo = 0)
    {
        var path = Path.Combine(Root, name);
        File.WriteAllText(path, "fixture save");
        File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddDays(-daysAgo));
        return path;
    }

    public void Dispose()
    {
        if (Directory.Exists(Root)) Directory.Delete(Root, true);
    }

    public sealed class MutableProcess : IEu5ProcessDetector
    {
        public bool IsRunning { get; set; }
    }
}

public sealed class RecordingContext : IGameUiContext
{
    public List<string> Prompts { get; } = [];
    public List<bool> StartNewSession { get; } = [];
    public bool Busy { get; set; }

    public Task SendToAgentAsync(string prompt, bool newSession = false)
    {
        Prompts.Add(prompt);
        StartNewSession.Add(newSession);
        if (Busy && !newSession) throw new InvalidOperationException("A turn is already running.");
        return Task.CompletedTask;
    }
}
