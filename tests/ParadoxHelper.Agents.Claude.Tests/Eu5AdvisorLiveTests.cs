using System.Text.Json;
using ParadoxHelper.Core.Agents;
using ParadoxHelper.Core.Diagnostics;
using Xunit.Abstractions;

namespace ParadoxHelper.Agents.Claude.Tests;

public sealed class Eu5AdvisorLiveTests(ITestOutputHelper output)
{
    [Fact]
    [Trait("Category", "Live")]
    public async Task InitListsComposedEu5AdvisorSkill()
    {
        var root = System.IO.Directory.CreateTempSubdirectory("paradox-eu5-advisor-live-").FullName;
        List<string> protocol = [];
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(2));
            var plugin = new ClaudeAgentPlugin(null, "haiku") { ObserveLine = protocol.Add };
            var version = await plugin.ConnectionChecks[0].RunAsync(timeout.Token);
            Assert.True(version.Status == CheckStatus.Ok, version.Message);
            await using var session = await plugin.StartSessionAsync(
                new AgentSessionOptions(root, [], RepoSkills.Directory()), timeout.Token);
            var composed = Path.Combine(root, ".claude", "skills", "eu5-advisor", "SKILL.md");
            Assert.True(File.Exists(composed), composed);
            var events = new List<AgentEvent>();
            await foreach (var evt in session.SendAsync("Reply only OK.", timeout.Token)) events.Add(evt);
            Assert.IsType<AgentTurnCompletedEvent>(events[^1]);

            JsonDocument? init = null;
            foreach (var line in protocol)
            {
                var document = JsonDocument.Parse(line);
                if (document.RootElement.TryGetProperty("type", out var type) && type.GetString() == "system" &&
                    document.RootElement.TryGetProperty("subtype", out var subtype) && subtype.GetString() == "init")
                    init = document;
                else document.Dispose();
            }
            Assert.NotNull(init);
            using (init)
            {
                var names = SkillNames(init.RootElement);
                output.WriteLine($"init skills: {string.Join(", ", names)}");
                Assert.Contains("eu5-advisor", names);
                var bundled = BundledFixtureSkills();
                Assert.Equal(bundled.Order(StringComparer.Ordinal), names.Where(n => n != "eu5-advisor").Order(StringComparer.Ordinal));
                if (init.RootElement.TryGetProperty("plugins", out var plugins) && plugins.ValueKind == JsonValueKind.Array)
                    foreach (var pluginEntry in plugins.EnumerateArray())
                    {
                        var path = pluginEntry.TryGetProperty("path", out var p) ? p.GetString() : null;
                        var source = pluginEntry.TryGetProperty("source", out var s) ? s.GetString() : null;
                        Assert.True(path == "builtin" || source?.Contains("@builtin", StringComparison.Ordinal) == true, source);
                    }
            }
        }
        finally { System.IO.Directory.Delete(root, true); }
    }

    private static string[] BundledFixtureSkills()
    {
        var line = File.ReadLines(Path.Combine(AppContext.BaseDirectory, "Fixtures", "haiku-two-turns.jsonl")).First();
        using var document = JsonDocument.Parse(line);
        return [.. SkillNames(document.RootElement)];
    }

    private static List<string> SkillNames(JsonElement root)
    {
        if (!root.TryGetProperty("skills", out var skills) || skills.ValueKind != JsonValueKind.Array) return [];
        List<string> names = [];
        foreach (var item in skills.EnumerateArray())
        {
            if (item.ValueKind == JsonValueKind.String && item.GetString() is { } name) names.Add(name);
            else if (item.ValueKind == JsonValueKind.Object && item.TryGetProperty("name", out var named) && named.GetString() is { } objectName)
                names.Add(objectName);
        }
        return names;
    }
}
