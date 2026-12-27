using ParadoxHelper.Core.Agents;
using ParadoxHelper.Core.Diagnostics;

namespace ParadoxHelper.Agents.Claude.Tests;

[CollectionDefinition("Claude environment", DisableParallelization = true)]
public sealed class ClaudeEnvironmentCollection;

[Collection("Claude environment")]
public sealed class ClaudeIntegrationTests
{
    [Fact]
    [Trait("Category", "Integration")]
    public async Task RealHaikuRemembersFirstTurnAndConnectionChecksPass()
    {
        var isolatedConfig = Environment.GetEnvironmentVariable("PARADOX_HELPER_CLAUDE_TEST_CONFIG");
        Assert.True(!string.IsNullOrWhiteSpace(isolatedConfig) && Directory.Exists(isolatedConfig),
            "Set PARADOX_HELPER_CLAUDE_TEST_CONFIG to an isolated authenticated Claude config directory. Tests must not modify ~/.claude.");
        var userConfig = Path.GetFullPath(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".claude"));
        Assert.False(Path.GetFullPath(isolatedConfig!).TrimEnd(Path.DirectorySeparatorChar).Equals(userConfig, StringComparison.OrdinalIgnoreCase),
            "The real user Claude config directory is not permitted in this test.");
        var previousConfig = Environment.GetEnvironmentVariable("CLAUDE_CONFIG_DIR");
        var previousUpdater = Environment.GetEnvironmentVariable("DISABLE_AUTOUPDATER");
        var root = Directory.CreateTempSubdirectory("paradox-claude-integration-").FullName;
        try
        {
            Environment.SetEnvironmentVariable("CLAUDE_CONFIG_DIR", isolatedConfig);
            Environment.SetEnvironmentVariable("DISABLE_AUTOUPDATER", "1");
            var skills = Path.Combine(root, "skills");
            Directory.CreateDirectory(Path.Combine(skills, "shared"));
            Directory.CreateDirectory(Path.Combine(skills, "agents", "claude"));
            using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(2));
            var plugin = new ClaudeAgentPlugin(null, "haiku");
            foreach (var check in plugin.ConnectionChecks)
            {
                var result = await check.RunAsync(timeout.Token);
                Assert.True(result.Status == CheckStatus.Ok, $"{check.Name}: {result.Message}");
            }
            await using var session = await plugin.StartSessionAsync(new AgentSessionOptions(root, [], skills), timeout.Token);
            var first = await Turn(session, "Remember codeword PINE. Reply only PINE.", timeout.Token);
            var second = await Turn(session, "What codeword did I give you? Reply only that word.", timeout.Token);
            Assert.Contains("PINE", string.Concat(first.OfType<AgentMessageEvent>().Select(e => e.Text)));
            Assert.Contains("PINE", string.Concat(second.OfType<AgentMessageEvent>().Select(e => e.Text)));
        }
        finally
        {
            Environment.SetEnvironmentVariable("CLAUDE_CONFIG_DIR", previousConfig);
            Environment.SetEnvironmentVariable("DISABLE_AUTOUPDATER", previousUpdater);
            Directory.Delete(root, true);
        }
    }

    private static async Task<List<AgentEvent>> Turn(IAgentSession session, string prompt, CancellationToken cancellationToken)
    {
        List<AgentEvent> events = [];
        await foreach (var evt in session.SendAsync(prompt, cancellationToken)) events.Add(evt);
        Assert.NotEmpty(events.OfType<AgentMessageEvent>());
        Assert.IsType<AgentTurnCompletedEvent>(events[^1]);
        Assert.Single(events.OfType<AgentTurnCompletedEvent>());
        return events;
    }
}
