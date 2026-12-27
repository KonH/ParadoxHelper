using ParadoxHelper.Core.Diagnostics;

namespace ParadoxHelper.Agents.Claude.Tests;

public sealed class ConnectionCheckTests
{
    [Theory]
    [InlineData("{\"loggedIn\":true}", CheckStatus.Ok, "authenticated")]
    [InlineData("{\"loggedIn\":false}", CheckStatus.Failed, "not authenticated")]
    [InlineData("{}", CheckStatus.Failed, "boolean loggedIn field")]
    [InlineData("{\"loggedIn\":\"yes\"}", CheckStatus.Failed, "boolean loggedIn field")]
    public async Task AuthCheckParsesStatusThroughRealSubprocess(string json, CheckStatus expected, string message)
    {
        using var cli = new ScriptCli($"if (($args -join ' ') -ne 'auth status') {{ throw 'Unexpected command' }}\n[Console]::Out.WriteLine('{json}')");
        var check = new ClaudeConnectionCheck("auth", true, null, cli.Command);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var result = await check.RunAsync(timeout.Token);
        Assert.Equal(expected, result.Status);
        Assert.Contains(message, result.Message);
    }

    [Fact]
    [Trait("Category", "Live")]
    public async Task RealReadOnlyAuthCheckPasses()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var plugin = new ClaudeAgentPlugin();
        var result = await plugin.ConnectionChecks[1].RunAsync(timeout.Token);
        Assert.True(result.Status == CheckStatus.Ok, result.Message);
    }
}
