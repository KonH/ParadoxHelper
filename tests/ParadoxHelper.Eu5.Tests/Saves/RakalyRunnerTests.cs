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
}