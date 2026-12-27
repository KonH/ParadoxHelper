using System.Threading.Channels;
using ParadoxHelper.Eu5.Saves;

namespace ParadoxHelper.Eu5.Tests.Saves;

public sealed class Eu5SaveWatcherTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "ParadoxHelper.Eu5.Tests", Guid.NewGuid().ToString("N"));
    private readonly Channel<Eu5SaveInfo> _events = Channel.CreateUnbounded<Eu5SaveInfo>();
    private readonly Channel<Exception> _errors = Channel.CreateUnbounded<Exception>();
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan QuietWindow = TimeSpan.FromMilliseconds(850);

    public Eu5SaveWatcherTests() => Directory.CreateDirectory(_directory);
    public void Dispose() => Directory.Delete(_directory, recursive: true);

    private Eu5SaveWatcher Watch()
    {
        var watcher = new Eu5SaveWatcher(_directory);
        watcher.SaveReady += (_, info) => _events.Writer.TryWrite(info);
        watcher.Error += (_, e) => _errors.Writer.TryWrite(e.GetException());
        return watcher;
    }

    private async Task<Eu5SaveInfo> NextAsync() => await _events.Reader.ReadAsync().AsTask().WaitAsync(Timeout);

    private async Task AssertQuietAsync()
    {
        using var stop = new CancellationTokenSource(QuietWindow);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await _events.Reader.ReadAsync(stop.Token));
        Assert.False(_errors.Reader.TryRead(out var error), error?.ToString());
    }

    private string Write(string name, DateTime timestamp)
    {
        var path = Path.Combine(_directory, name);
        File.WriteAllText(path, "first");
        File.SetLastWriteTimeUtc(path, timestamp);
        return path;
    }

    [Fact]
    public async Task Writer_must_close_before_exactly_one_event()
    {
        using var watcher = Watch();
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        watcher.StabilityCheckStarted += () => started.TrySetResult();
        var path = Path.Combine(_directory, "growing.eu5");
        await using (var writer = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.Read))
        {
            await writer.WriteAsync("first"u8.ToArray());
            await writer.FlushAsync();
            File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddMinutes(1));
            await started.Task.WaitAsync(Timeout);
            await AssertQuietAsync();
            await writer.WriteAsync("second"u8.ToArray());
        }
        Assert.Equal(path, (await NextAsync()).FilePath);
        await AssertQuietAsync();
    }

    [Fact]
    public async Task Append_after_check_started_emits_exactly_once()
    {
        using var watcher = Watch();
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        watcher.StabilityCheckStarted += () => started.TrySetResult();
        var path = Write("append.eu5", DateTime.UtcNow.AddMinutes(1));
        await started.Task.WaitAsync(Timeout);
        await File.AppendAllTextAsync(path, "second");
        File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddMinutes(2));
        Assert.Equal(path, (await NextAsync()).FilePath);
        await AssertQuietAsync();
    }

    [Fact]
    public async Task Rotation_copy_and_non_save_rename_do_not_emit()
    {
        var old = Write("autosave_x.eu5", DateTime.UtcNow.AddDays(-1));
        using var watcher = Watch();
        var rotated = Path.Combine(_directory, "autosave_x_1.eu5");
        File.Move(old, rotated);
        var copy = Path.Combine(_directory, "copy.eu5");
        File.Copy(rotated, copy);
        File.SetLastWriteTimeUtc(copy, File.GetLastWriteTimeUtc(rotated));
        File.Move(copy, copy + ".bak");
        await AssertQuietAsync();
    }

    [Fact]
    public async Task Rewrite_existing_save_emits_once()
    {
        var path = Write("manual.eu5", DateTime.UtcNow.AddDays(-1));
        using var watcher = Watch();
        await File.WriteAllTextAsync(path, "updated");
        File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddMinutes(1));
        Assert.Equal(path, (await NextAsync()).FilePath);
        await AssertQuietAsync();
    }

    [Fact]
    public async Task Older_save_and_unchanged_timestamp_do_not_emit_after_newest()
    {
        using var watcher = Watch();
        var newest = Write("newest.eu5", DateTime.UtcNow.AddMinutes(2));
        Assert.Equal(newest, (await NextAsync()).FilePath);
        var timestamp = File.GetLastWriteTimeUtc(newest);
        File.SetLastWriteTimeUtc(newest, timestamp);
        Write("older.eu5", DateTime.UtcNow.AddMinutes(1));
        await AssertQuietAsync();
    }

    [Fact]
    public async Task Dispose_cancels_locked_check_and_prevents_events()
    {
        using var watcher = Watch();
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        watcher.StabilityCheckStarted += () => started.TrySetResult();
        var path = Path.Combine(_directory, "locked.eu5");
        using (var writer = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.Read))
        {
            writer.Write("first"u8);
            writer.Flush();
            File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddMinutes(1));
            await started.Task.WaitAsync(Timeout);
            watcher.Dispose();
        }
        Write("after-dispose.eu5", DateTime.UtcNow.AddMinutes(2));
        await AssertQuietAsync();
    }

    [Fact]
    public async Task Throwing_save_handler_reports_error()
    {
        using var watcher = Watch();
        var expected = new InvalidOperationException("handler failed");
        watcher.SaveReady += (_, _) => throw expected;
        Write("failure.eu5", DateTime.UtcNow.AddMinutes(1));
        Assert.Same(expected, await _errors.Reader.ReadAsync().AsTask().WaitAsync(Timeout));
    }

    [Fact]
    public void Missing_folder_throws_with_path()
    {
        var missing = Path.Combine(_directory, "missing");
        Assert.Contains(missing, Assert.Throws<DirectoryNotFoundException>(() => new Eu5SaveWatcher(missing)).Message);
    }
}
