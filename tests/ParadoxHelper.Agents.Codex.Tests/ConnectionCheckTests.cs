using ParadoxHelper.Core.Diagnostics;

namespace ParadoxHelper.Agents.Codex.Tests;

public sealed class ConnectionCheckTests
{
    [Fact]
    public async Task VersionAndLoginAreReported()
    {
        using var codex = new FakeCodex(new { account = new { type = "chatgpt" } });
        var results = await RunChecks(codex);
        Assert.Equal(new CheckResult(CheckStatus.Ok, "codex-cli 0.180.0"), results[0]);
        Assert.Equal(new CheckResult(CheckStatus.Ok, "Codex is signed in."), results[1]);
    }

    [Fact]
    public async Task MissingLoginFails()
    {
        using var codex = new FakeCodex();
        Assert.Equal(new CheckResult(CheckStatus.Failed, "Codex is not signed in. Run codex login."), (await RunChecks(codex))[1]);
    }

    [Fact]
    public async Task CustomProviderNeedsNoLogin()
    {
        using var codex = new FakeCodex(new { customProvider = true });
        Assert.Equal(CheckStatus.Ok, (await RunChecks(codex))[1].Status);
    }

    [Fact]
    public async Task MissingCliFailsWithTheReason()
    {
        var plugin = new CodexAgentPlugin(_ => throw new FileNotFoundException("Codex CLI was not found"));
        foreach (var check in plugin.ConnectionChecks)
            Assert.Equal(new CheckResult(CheckStatus.Failed, "Codex CLI was not found"), await check.RunAsync(CancellationToken.None));
    }

    private static async Task<CheckResult[]> RunChecks(FakeCodex codex)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        return await Task.WhenAll(new CodexAgentPlugin(codex.Command).ConnectionChecks.Select(check => check.RunAsync(timeout.Token)));
    }
}
