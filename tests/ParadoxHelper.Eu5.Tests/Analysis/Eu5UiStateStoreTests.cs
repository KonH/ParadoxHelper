using ParadoxHelper.Eu5.Analysis;

namespace ParadoxHelper.Eu5.Tests.Analysis;

public sealed class Eu5UiStateStoreTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "ParadoxHelper.UiStateTests", Guid.NewGuid().ToString("N"));

    [Fact]
    public void RoundTripsSelectedGoal()
    {
        var store = new Eu5UiStateStore(Path.Combine(root, "eu5", "ui-state.json"));
        Assert.Null(store.LoadSelectedGoalId());
        store.SaveSelectedGoalId("expand");
        Assert.Equal("expand", new Eu5UiStateStore(store.FilePath).LoadSelectedGoalId());
        store.SaveSelectedGoalId(null);
        Assert.Null(store.LoadSelectedGoalId());
        Assert.Single(Directory.GetFiles(Path.GetDirectoryName(store.FilePath)!));
    }

    [Theory]
    [InlineData("{not json")]
    [InlineData("[]")]
    [InlineData("{\"selectedGoalId\":5}")]
    [InlineData("{\"goal\":\"expand\"}")]
    public void CorruptFileIsReportedAndKept(string content)
    {
        var store = new Eu5UiStateStore(Path.Combine(root, "ui-state.json"));
        Directory.CreateDirectory(root);
        File.WriteAllText(store.FilePath, content);
        var error = Assert.Throws<InvalidDataException>(store.LoadSelectedGoalId);
        Assert.Contains(store.FilePath, error.Message);
        Assert.Equal(content, File.ReadAllText(store.FilePath));
    }

    [Fact]
    public void DefaultsToEu5FolderInDataDirectory() =>
        Assert.Equal(Path.Combine(ParadoxHelper.Core.AppPaths.DataDirectory, "eu5", "ui-state.json"), new Eu5UiStateStore().FilePath);

    public void Dispose()
    {
        if (Directory.Exists(root)) Directory.Delete(root, true);
    }
}
