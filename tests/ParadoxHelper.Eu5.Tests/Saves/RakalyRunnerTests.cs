using System.Diagnostics;
using System.Text;
using ParadoxHelper.Eu5.Saves;

namespace ParadoxHelper.Eu5.Tests.Saves;

public sealed class RakalyRunnerTests
{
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
        using var reader = new RakalyMeltTextReader(process);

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
    }
}