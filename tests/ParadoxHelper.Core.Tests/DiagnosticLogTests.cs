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

    public void Dispose()
    {
        if (Directory.Exists(root))
            Directory.Delete(root, true);
    }
}
