using System.Diagnostics;
using System.Text;
using ParadoxHelper.Eu5.Saves;

namespace ParadoxHelper.Eu5.Tests.Saves;

public sealed class RakalyRunnerTests
{
    private static string HelperPath => Path.Combine(AppContext.BaseDirectory, "test-processes", "StdoutThenFail.exe");

    [Fact]
    public async Task Disposing_mid_stream_kills_helper_process()
    {
        var start = new ProcessStartInfo(HelperPath)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
        };
        start.ArgumentList.Add("forever");
        using var process = Process.Start(start)!;
        var pid = process.Id;
        using var reader = new RakalyMeltTextReader(process, "stream.eu5");
        Assert.Equal(pid.ToString(), await Task.Run(reader.ReadLine).WaitAsync(TimeSpan.FromSeconds(5)));
        using var observed = Process.GetProcessById(pid);
        Assert.Equal('s', (char)reader.Peek());
        Assert.Equal('s', (char)reader.Read());
        reader.Dispose();
        await observed.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(5));
        Assert.True(observed.HasExited);
    }

    [Fact]
    public void Successful_stderr_warning_does_not_fail_and_peek_checks_eof()
    {
        using var reader = new RakalyRunner(HelperPath).Melt("success");
        Assert.Equal('s', (char)reader.Peek());
        Assert.Equal("successful-output", reader.ReadLine());
        Assert.Equal(-1, reader.Peek());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Version_cancellation_or_timeout_kills_process(bool cancel)
    {
        var directory = Path.Combine(Path.GetTempPath(), "ParadoxHelper.Eu5.Tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            foreach (var file in Directory.EnumerateFiles(Path.GetDirectoryName(HelperPath)!))
                File.Copy(file, Path.Combine(directory, Path.GetFileName(file)));
            var started = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
            using var watcher = new FileSystemWatcher(directory, "version-*.started");
            watcher.Created += (_, e) => started.TrySetResult(int.Parse(Path.GetFileNameWithoutExtension(e.Name!)[8..]));
            watcher.EnableRaisingEvents = true;
            using var stop = new CancellationTokenSource();
            var version = new RakalyRunner(Path.Combine(directory, "StdoutThenFail.exe")).GetVersionAsync(stop.Token);
            var pid = await started.Task.WaitAsync(TimeSpan.FromSeconds(5));
            using var observed = Process.GetProcessById(pid);
            if (cancel)
            {
                stop.Cancel();
                await Assert.ThrowsAnyAsync<OperationCanceledException>(() => version);
            }
            else
            {
                await Assert.ThrowsAsync<TimeoutException>(() => version.WaitAsync(TimeSpan.FromSeconds(15)));
            }
            await observed.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(5));
            Assert.True(observed.HasExited);
        }
        finally
        {
            await DeleteReleasedDirectoryAsync(directory);
        }
    }

    /// <summary>Windows can keep the files of an exited process locked for a moment.</summary>
    private static async Task DeleteReleasedDirectoryAsync(string directory)
    {
        var clock = Stopwatch.StartNew();
        while (true)
        {
            try
            {
                Directory.Delete(directory, true);
                return;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException && clock.Elapsed < TimeSpan.FromSeconds(10))
            {
                await Task.Delay(100);
            }
        }
    }

    [Fact]
    public void Missing_rakaly_throws_clear_message()
    {
        var missing = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"), "rakaly.exe");
        var runner = new RakalyRunner(missing);

        var ex = Assert.Throws<FileNotFoundException>(() => runner.EnsureRakalyPresent());

        Assert.Contains("run tools/fetch-rakaly.ps1", ex.Message, StringComparison.Ordinal);
        Assert.Equal(missing, ex.FileName);
    }

    [Fact]
    [Trait("Category", "Integration")]
    public void Melt_nonexistent_save_throws_with_stderr()
    {
        if (!File.Exists(RakalyRunner.ResolveDefaultRakalyPath()))
        {
            throw new FileNotFoundException(
                "Bundled rakaly is missing. Run tools/fetch-rakaly.ps1 before this test.",
                RakalyRunner.ResolveDefaultRakalyPath());
        }

        var runner = new RakalyRunner();
        var missingSave = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".eu5");

        using var reader = runner.Melt(missingSave);
        var ex = Assert.Throws<RakalyMeltException>(() =>
        {
            var buffer = new char[4096];
            while (reader.Read(buffer, 0, buffer.Length) > 0)
            {
            }
        });

        Assert.False(string.IsNullOrWhiteSpace(ex.Stderr));
    }

    [Fact]
    public void Throws_at_eof_when_process_emits_stdout_then_fails()
    {
        var exe = Path.Combine(AppContext.BaseDirectory, "test-processes", "StdoutThenFail.exe");
        if (!File.Exists(exe))
        {
            throw new FileNotFoundException(
                $"Test helper executable was not copied to output. Rebuild ParadoxHelper.Eu5.Tests: {exe}",
                exe);
        }

        var startInfo = new ProcessStartInfo
        {
            FileName = exe,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
        };

        using var process = Process.Start(startInfo)
            ?? throw new InvalidOperationException($"Failed to start test process '{exe}'.");
        using var reader = new RakalyMeltTextReader(process, "test.eu5");

        var collected = new StringBuilder();
        var ex = Assert.Throws<RakalyMeltException>(() =>
        {
            var buffer = new char[256];
            int read;
            while ((read = reader.Read(buffer, 0, buffer.Length)) > 0)
            {
                collected.Append(buffer, 0, read);
            }
        });

        Assert.Contains("partial-melt-output", collected.ToString(), StringComparison.Ordinal);
        Assert.Contains("melt-failed-stderr", ex.Stderr, StringComparison.Ordinal);
        Assert.Contains("exit 1", ex.Message, StringComparison.Ordinal);
        Assert.Contains("test.eu5", ex.Message, StringComparison.Ordinal);
    }
}
