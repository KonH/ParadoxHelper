using ParadoxHelper.Core;

namespace ParadoxHelper.Core.Tests;

public sealed class DiagnosticLogTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "ParadoxHelper.Core.Tests", Guid.NewGuid().ToString("N"));

    [Fact]
    public void SecondStartKeepsPreviousLogUnderRotatedNameAndOpensFreshCurrent()
    {
        var logs = Path.Combine(root, "logs");
        string firstPath;
        using (var first = DiagnosticLog.Open(logs))
        {
            first.Write("first-start");
            firstPath = first.CurrentPath;
            Assert.Equal(Path.Combine(logs, DiagnosticLog.CurrentFileName), firstPath);
        }

        Assert.Contains("first-start", File.ReadAllText(firstPath));

        string secondPath;
        using (var second = DiagnosticLog.Open(logs))
        {
            second.Write("second-start");
            secondPath = second.CurrentPath;
        }

        var rotated = Directory.GetFiles(logs, $"{DiagnosticLog.RotatedFilePrefix}*.log");
        var previous = Assert.Single(rotated);
        Assert.Contains("first-start", File.ReadAllText(previous));
        Assert.DoesNotContain("second-start", File.ReadAllText(previous));

        var currentText = File.ReadAllText(secondPath);
        Assert.Contains("second-start", currentText);
        Assert.DoesNotContain("first-start", currentText);
        Assert.Equal(DiagnosticLog.CurrentFileName, Path.GetFileName(secondPath));
    }

    [Fact]
    public void SecondRunningAppGetsItsOwnLogAndTheFirstKeepsWriting()
    {
        var logs = Path.Combine(root, "logs");
        using (var first = DiagnosticLog.Open(logs))
        using (var second = DiagnosticLog.Open(logs))
        {
            first.Write("from-first");
            second.Write("from-second");
        }

        Assert.Contains("from-second", File.ReadAllText(Path.Combine(logs, DiagnosticLog.CurrentFileName)));
        var rotated = Assert.Single(Directory.GetFiles(logs, $"{DiagnosticLog.RotatedFilePrefix}*.log"));
        Assert.Contains("from-first", File.ReadAllText(rotated));
    }

    [Fact]
    public async Task AppsStartedAtTheSameMomentAllGetTheirOwnLog()
    {
        const int apps = 5;
        for (var round = 0; round < 10; round++)
        {
            var logs = Path.Combine(root, $"round-{round}");
            using var together = new Barrier(apps);
            await Task.WhenAll(Enumerable.Range(0, apps).Select(app => Task.Factory.StartNew(() =>
            {
                together.SignalAndWait();
                using var log = DiagnosticLog.Open(logs);
                log.Write($"app-{app}");
            }, TaskCreationOptions.LongRunning)));

            var texts = Directory.GetFiles(logs).Select(File.ReadAllText).ToArray();
            Assert.Equal(apps, texts.Length);
            Assert.All(Enumerable.Range(0, apps), app => Assert.Single(texts, text => text.Contains($"app-{app}")));
        }
    }

    [Fact]
    public void RetentionKeepsTheLogOfARunningApp()
    {
        var logs = Path.Combine(root, "logs");
        using (var running = DiagnosticLog.Open(logs))
        {
            running.Write("still-running");
            for (var start = 0; start < DiagnosticLog.RetentionCount + 2; start++)
                DiagnosticLog.Open(logs).Dispose();
            running.Write("still-writing");
        }

        Assert.Single(Directory.GetFiles(logs), path => File.ReadAllText(path) is var text && text.Contains("still-running") && text.Contains("still-writing"));
    }

    [Fact]
    public void MissingLogsFolderIsCreatedAndUnusablePathFailsLoudly()
    {
        var logs = Path.Combine(root, "created", "logs");
        using (DiagnosticLog.Open(logs))
            Assert.True(Directory.Exists(logs));

        var blocked = Path.Combine(root, "blocked");
        File.WriteAllText(blocked, "not-a-folder");
        var error = Assert.Throws<InvalidOperationException>(() => DiagnosticLog.Open(blocked));
        Assert.Contains("Could not create diagnostic logs folder", error.Message);
    }

    [Fact]
    public void LockedExpiredLogDoesNotBlockStartAndIsReportedInTheNewLog()
    {
        var logs = Path.Combine(root, "logs");
        Directory.CreateDirectory(logs);
        for (var day = 1; day <= DiagnosticLog.RetentionCount + 2; day++)
            File.WriteAllText(Path.Combine(logs, $"{DiagnosticLog.RotatedFilePrefix}202601{day:00}-000000000.log"), "old");
        var locked = Path.Combine(logs, $"{DiagnosticLog.RotatedFilePrefix}20260101-000000000.log");
        var deletable = Path.Combine(logs, $"{DiagnosticLog.RotatedFilePrefix}20260102-000000000.log");

        using (new FileStream(locked, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            string current;
            using (var log = DiagnosticLog.Open(logs))
                current = log.CurrentPath;
            Assert.Contains($"Could not delete expired diagnostic log '{locked}'", File.ReadAllText(current));
        }

        Assert.True(File.Exists(locked));
        Assert.False(File.Exists(deletable));
    }

    public void Dispose()
    {
        if (Directory.Exists(root))
            Directory.Delete(root, true);
    }
}
