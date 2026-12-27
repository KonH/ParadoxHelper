using ParadoxHelper.Core.Agents;
using ParadoxHelper.Core.Diagnostics;
using Xunit.Abstractions;

namespace ParadoxHelper.Agents.Claude.Tests;

public sealed class ClaudeLiveTests(ITestOutputHelper output)
{
    [Fact]
    [Trait("Category", "Live")]
    public async Task RealHaikuRemembersFirstTurnInOneProcess()
    {
        var root = Directory.CreateTempSubdirectory("paradox-claude-live-").FullName;
        List<string> protocol = [];
        try
        {
            var skills = Path.Combine(root, "skills");
            Directory.CreateDirectory(Path.Combine(skills, "shared"));
            Directory.CreateDirectory(Path.Combine(skills, "agents", "claude"));
            using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(2));
            var plugin = new ClaudeAgentPlugin(null, "haiku") { ObserveLine = protocol.Add };
            var version = await plugin.ConnectionChecks[0].RunAsync(timeout.Token);
            Assert.True(version.Status == CheckStatus.Ok, version.Message);
            await using var session = await plugin.StartSessionAsync(new AgentSessionOptions(root, [], skills), timeout.Token);
            var first = await Turn(session, "Remember codeword PINE. Reply only PINE.", timeout.Token);
            var second = await Turn(session, "What codeword did I give you? Reply only that word.", timeout.Token);
            Assert.Contains("PINE", string.Concat(first.OfType<AgentMessageEvent>().Select(e => e.Text)));
            Assert.Contains("PINE", string.Concat(second.OfType<AgentMessageEvent>().Select(e => e.Text)));
            output.WriteLine($"{version.Message}; same session, two completed turns; replies PINE / PINE; existing login authenticated by successful model calls.");
            var fixturePath = Environment.GetEnvironmentVariable("PARADOX_HELPER_CLAUDE_FIXTURE_OUTPUT");
            if (!string.IsNullOrWhiteSpace(fixturePath))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(fixturePath))!);
                await File.WriteAllLinesAsync(fixturePath, FixtureSanitizer.Sanitize(protocol, root), timeout.Token);
            }
        }
        finally { Directory.Delete(root, true); }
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
