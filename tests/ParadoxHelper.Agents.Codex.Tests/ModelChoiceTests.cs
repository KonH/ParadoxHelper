namespace ParadoxHelper.Agents.Codex.Tests;

public sealed class ModelChoiceTests
{
    [Fact]
    public async Task CatalogListsEveryModelWithTheEffortsThisSessionSupports()
    {
        using var codex = new FakeCodex();
        var catalog = await codex.Plugin.ListModelsAsync(CancellationToken.None);
        Assert.Equal(9, catalog.Models.Count);
        Assert.Equal("GPT-6.3-Astra", catalog.Default.DisplayName);
        Assert.Equal(["low", "medium", "high", "xhigh", "max"], catalog.Default.Efforts);
        Assert.Contains(catalog.Models, model => model is { Id: "gpt-6-luna", DisplayName: "GPT-6-Luna" });
    }

    [Theory]
    [InlineData("gpt-6-luna", "GPT-6-Luna", 5)]
    [InlineData("local-model", "local-model", 0)]
    public async Task DefaultIsTheModelFromTheUserConfiguration(string configured, string name, int efforts)
    {
        using var codex = new FakeCodex(new { userConfig = new { model = configured } });
        var catalog = await codex.Plugin.ListModelsAsync(CancellationToken.None);
        Assert.Equal((configured, name, efforts), (catalog.Default.Id, catalog.Default.DisplayName, catalog.Default.Efforts.Count));
        Assert.Equal(9, catalog.Models.Count);
    }

    [Theory]
    [InlineData("gpt-6-luna", "high")]
    [InlineData("gpt-6-luna", null)]
    [InlineData(null, "high")]
    public async Task ChosenModelAndEffortStartTheSession(string? model, string? effort)
    {
        using var codex = new FakeCodex(new { userConfig = new { model = "gpt-6-sol", model_reasoning_effort = "low" } });
        await using var session = await codex.StartAsync(options => options with { Model = model, Effort = effort });
        Assert.NotNull(session);
    }

    [Theory]
    [InlineData("removed-model", null, "does not offer the model removed-model")]
    [InlineData("gpt-6-luna", "ultra", "does not offer the effort ultra for GPT-6-Luna")]
    [InlineData(null, "bogus", "does not offer the effort bogus for GPT-6.3-Astra")]
    public Task ChoiceThatCodexDoesNotOfferStopsTheStart(string? model, string? effort, string expected) =>
        AssertStartFails(new { }, model, effort, expected);

    [Theory]
    [InlineData("model", "Codex did not apply the chosen model gpt-6-luna (actual value: gpt-6-sol)")]
    [InlineData("model_reasoning_effort", "Codex did not apply the chosen reasoningEffort high (actual value: low)")]
    public Task ChoiceThatCodexIgnoresStopsTheStart(string ignored, string expected) =>
        AssertStartFails(new
        {
            userConfig = new { model = "gpt-6-sol", model_reasoning_effort = "low" }, ignoredOverrides = new[] { ignored }
        }, "gpt-6-luna", "high", expected);

    private static async Task AssertStartFails(object scenario, string? model, string? effort, string expected)
    {
        using var codex = new FakeCodex(scenario);
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(async () =>
        {
            await using var _ = await codex.StartAsync(options => options with { Model = model, Effort = effort });
        });
        Assert.Contains(expected, exception.Message);
    }
}
