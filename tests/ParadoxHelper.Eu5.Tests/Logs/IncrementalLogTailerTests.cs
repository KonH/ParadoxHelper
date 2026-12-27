using System.Text;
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
        var tailer = new IncrementalLogTailer(_path);

        var firstRead = tailer.ReadNewLines();
        File.AppendAllText(_path, "third\n");

        var secondRead = tailer.ReadNewLines();

        Assert.Equal(["first", "second"], firstRead.Lines);
        Assert.Equal(["third"], secondRead.Lines);
        Assert.Equal(new FileInfo(_path).Length, tailer.Offset);
    }

    [Fact]
    public void Holds_back_partial_last_line_until_newline_arrives()
    {
        File.WriteAllText(_path, "a\nb");
        var tailer = new IncrementalLogTailer(_path);

        Assert.Equal(["a"], tailer.ReadNewLines().Lines);

        File.AppendAllText(_path, "c\n");
        Assert.Equal(["bc"], tailer.ReadNewLines().Lines);
    }

    [Fact]
    public void Holds_back_utf8_multibyte_sequence_split_across_writes()
    {
        var bytes = Encoding.UTF8.GetBytes("line: 中文\n");
        var splitAt = bytes.Length - 3;
        File.WriteAllBytes(_path, bytes.AsSpan(0, splitAt));

        var tailer = new IncrementalLogTailer(_path);
        Assert.Empty(tailer.ReadNewLines().Lines);

        File.AppendAllBytes(_path, bytes.AsSpan(splitAt));
        Assert.Equal(["line: 中文"], tailer.ReadNewLines().Lines);
    }

    [Fact]
    public void Restarts_from_beginning_when_file_truncated()
    {
        File.WriteAllText(_path, "old line\n");
        var tailer = new IncrementalLogTailer(_path);
        tailer.ReadNewLines();

        File.WriteAllText(_path, "x\n");
        var read = tailer.ReadNewLines();

        Assert.True(read.Restarted);
        Assert.Equal(["x"], read.Lines);
    }

    [Fact]
    public void Restarts_from_beginning_when_file_is_recreated_with_longer_content()
    {
        File.WriteAllText(_path, "one\n");
        var tailer = new IncrementalLogTailer(_path);
        tailer.ReadNewLines();

        File.Delete(_path);
        File.WriteAllText(_path, "alpha\nbeta\ngamma\n");

        var read = tailer.ReadNewLines();
        Assert.True(read.Restarted);
        Assert.Equal(["alpha", "beta", "gamma"], read.Lines);
    }

    [Fact]
    public void Resets_offset_when_file_is_missing_then_recreated()
    {
        File.WriteAllText(_path, "old session\n");
        var tailer = new IncrementalLogTailer(_path);
        Assert.Equal(["old session"], tailer.ReadNewLines().Lines);

        File.Delete(_path);
        var missing = tailer.ReadNewLines();
        Assert.True(missing.Restarted);
        Assert.Empty(missing.Lines);
        Assert.Equal(0, tailer.Offset);
        Assert.False(tailer.ReadNewLines().Restarted);

        File.WriteAllText(_path, "fresh\n");
        Assert.Equal(["fresh"], tailer.ReadNewLines().Lines);
    }

    [Fact]
    public void Restarts_when_first_line_is_overwritten_in_place_past_old_offset()
    {
        File.WriteAllText(_path, "old\nunfinished");
        var tailer = new IncrementalLogTailer(_path);
        Assert.Equal(["old"], tailer.ReadNewLines().Lines);
        var oldOffset = tailer.Offset;

        using var writer = new FileStream(_path, FileMode.Open, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
        var identity = LogFileIdentity.FromPath(_path, writer);
        const string firstLine = "new session with a first line longer than the old offset";
        Assert.True(Encoding.UTF8.GetByteCount(firstLine) > oldOffset);
        writer.Write(Encoding.UTF8.GetBytes(firstLine + "\nsecond line\n"));
        writer.SetLength(writer.Position);
        writer.Flush();
        Assert.Equal(identity, LogFileIdentity.FromPath(_path, writer));

        var read = tailer.ReadNewLines();
        Assert.True(read.Restarted);
        Assert.Equal([firstLine, "second line"], read.Lines);
    }

    [Fact]
    public void Reads_while_another_handle_has_the_file_open_for_writing()
    {
        File.WriteAllText(_path, "first\n");
        using var writer = new FileStream(_path, FileMode.Open, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
        writer.Seek(0, SeekOrigin.End);
        var bytes = Encoding.UTF8.GetBytes("second\n");
        writer.Write(bytes, 0, bytes.Length);
        writer.Flush();

        var tailer = new IncrementalLogTailer(_path);
        var read = tailer.ReadNewLines();

        Assert.Equal(["first", "second"], read.Lines);
    }
}
