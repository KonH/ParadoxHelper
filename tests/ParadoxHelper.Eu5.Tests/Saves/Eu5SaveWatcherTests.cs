using ParadoxHelper.Eu5.Saves;

namespace ParadoxHelper.Eu5.Tests.Saves;

public sealed class Eu5SaveWatcherTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "ParadoxHelper.Eu5.Tests", Guid.NewGuid().ToString("N"));

    public Eu5SaveWatcherTests() => Directory.CreateDirectory(_directory);

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    [Fact]
    public async Task Emits_one_event_after_incremental_write_completes()
    {
        var path = Path.Combine(_directory, "growing.eu5");
        using var watcher = new Eu5SaveWatcher(_directory);
        var events = new List<Eu5SaveInfo>();
        using var signal = new ManualResetEventSlim(false);

        watcher.SaveReady += (_, info) =>
        {
            lock (events)
            {
                events.Add(info);
            }

            signal.Set();
        };

        await File.WriteAllBytesAsync(path, "part-a"u8.ToArray());
        await Task.Delay(50);
        await File.AppendAllBytesAsync(path, "part-b"u8.ToArray());

        var completed = signal.Wait(TimeSpan.FromSeconds(10));
        await Task.Delay(1200);

        Assert.True(completed, "Watcher did not signal within timeout.");
        lock (events)
        {
            Assert.Single(events);
            Assert.Equal(path, events[0].FilePath);
        }
    }

}