using ParadoxHelper.Eu5.Logs;

namespace ParadoxHelper.Eu5.Tests.Logs;

public sealed class IncrementalLogTailerTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "ParadoxHelper.Eu5.Tests", Guid.NewGuid().ToString("N"));
    private readonly string _path;

    public IncrementalLogTailerTests()
    {
        Directory.CreateDirectory(_directory);
        _path = Path.Combine(_directory, "tail.log");
    }

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    [Fact]
    public void Reads_only_appended_lines()
    {
        File.WriteAllText(_path, "first\nsecond\n");
        var tailer = new IncrementalLogTailer();

        var firstRead = tailer.ReadNewLines(_path);
        File.AppendAllText(_path, "third\n");

        var secondRead = tailer.ReadNewLines(_path);

        Assert.Equal(["first", "second"], firstRead);
        Assert.Equal(["third"], secondRead);
        Assert.Equal(new FileInfo(_path).Length, tailer.GetOffset(_path));
    }

    [Fact]
    public void Restarts_from_beginning_when_file_truncated()
    {
        File.WriteAllText(_path, "old line\n");
        var tailer = new IncrementalLogTailer();
        tailer.ReadNewLines(_path);

        File.WriteAllText(_path, "x\n");
        var lines = tailer.ReadNewLines(_path);

        Assert.Equal(["x"], lines);
    }
}