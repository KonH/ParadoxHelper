using ParadoxHelper.Core.Diagnostics;
using ParadoxHelper.Eu5.Diagnostics;
using ParadoxHelper.Eu5.Saves;

namespace ParadoxHelper.Eu5.Tests.Diagnostics;

public sealed class ConnectionCheckTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "ParadoxHelper.Eu5.Tests", Guid.NewGuid().ToString("N"));
    public ConnectionCheckTests() => Directory.CreateDirectory(_directory);
    public void Dispose() => Directory.Delete(_directory, true);

    [Theory]
    [InlineData(true, CheckStatus.Ok)]
    [InlineData(false, CheckStatus.Failed)]
    public async Task Folder_check_uses_injected_directory(bool exists, CheckStatus status)
    {
        var path = exists ? _directory : Path.Combine(_directory, "missing");
        var result = await new Eu5SaveFolderConnectionCheck(path).RunAsync(default);
        Assert.Equal(status, result.Status);
        Assert.Contains(path, result.Message);
    }

    [Theory]
    [InlineData(1, CheckStatus.Ok)]
    [InlineData(8, CheckStatus.Warning)]
    public async Task Latest_save_checks_age(int days, CheckStatus status)
    {
        var path = Path.Combine(_directory, "autosave.eu5");
        File.WriteAllText(path, "save");
        File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddDays(-days));
        var result = await new Eu5LatestSaveAgeConnectionCheck(new Eu5SaveLocator(_directory)).RunAsync(default);
        Assert.Equal(status, result.Status);
        Assert.Contains("autosave.eu5", result.Message);
    }

    [Fact]
    public async Task Empty_folder_warns_with_path_and_next_step()
    {
        var result = await new Eu5LatestSaveAgeConnectionCheck(new Eu5SaveLocator(_directory)).RunAsync(default);
        Assert.Equal(CheckStatus.Warning, result.Status);
        Assert.Contains(_directory, result.Message);
        Assert.Contains("Save the game in EU5", result.Message);
    }

    [Fact]
    public async Task Missing_folder_fails_with_path()
    {
        var missing = Path.Combine(_directory, "missing");
        var result = await new Eu5LatestSaveAgeConnectionCheck(new Eu5SaveLocator(missing)).RunAsync(default);
        Assert.Equal(CheckStatus.Failed, result.Status);
        Assert.Contains(missing, result.Message);
    }

    [Fact]
    public async Task Missing_rakaly_fails_with_fetch_hint()
    {
        var missing = Path.Combine(_directory, "rakaly.exe");
        var result = await new Eu5RakalyConnectionCheck(new RakalyRunner(missing)).RunAsync(default);
        Assert.Equal(CheckStatus.Failed, result.Status);
        Assert.Contains(missing, result.Message);
        Assert.Contains("tools/fetch-rakaly.ps1", result.Message);
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task Rakaly_check_reports_version()
    {
        var result = await new Eu5RakalyConnectionCheck().RunAsync(default);
        Assert.Equal(CheckStatus.Ok, result.Status);
        Assert.Equal("0.8.29", result.Message);
    }
}
