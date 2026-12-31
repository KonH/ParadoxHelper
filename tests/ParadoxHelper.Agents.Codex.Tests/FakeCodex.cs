using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;
using ParadoxHelper.Core.Agents;

namespace ParadoxHelper.Agents.Codex.Tests;

/// <summary>One test's fake <c>codex</c> CLI: a real process that speaks the app-server protocol.</summary>
internal sealed class FakeCodex : IDisposable
{
    private static readonly string Executable = Path.Combine(AppContext.BaseDirectory, "fake-codex.exe");
    private readonly string root = Directory.CreateTempSubdirectory("paradox-codex-tests-").FullName;

    public FakeCodex(object? scenario = null)
    {
        Directory.CreateDirectory(Workspace);
        Directory.CreateDirectory(Path.Combine(Skills, "shared", "advisor", "references"));
        Directory.CreateDirectory(Path.Combine(Skills, "agents", "codex", "advisor"));
        File.WriteAllText(Path.Combine(Skills, "shared", "advisor", "GUIDE.md"), "guide text");
        File.WriteAllText(Path.Combine(Skills, "shared", "advisor", "references", "debt.md"), "debt text");
        File.WriteAllText(Path.Combine(Skills, "agents", "codex", "advisor", "SKILL.md"), "wrapper text");
        SetScenario(scenario ?? new { });
    }

    public string Workspace => Path.Combine(root, "workspace");
    public string Skills => Path.Combine(root, "skills");
    public string UserSkills => Path.Combine(root, "user-skills");
    public CodexAgentPlugin Plugin => new(Command, UserSkills);
    public AgentSessionOptions Options => new(Workspace, [new("paradox-helper", Executable, ["mcp-server"])], Skills);
    public JsonObject[] Requests => [.. File.ReadAllLines(Path.Combine(root, "requests.jsonl")).Select(line => JsonNode.Parse(line)!.AsObject())];
    public string[] Commands => File.Exists(Path.Combine(root, "commands.log")) ? File.ReadAllLines(Path.Combine(root, "commands.log")) : [];
    public Process McpServer => Process.GetProcessById(int.Parse(File.ReadAllText(Path.Combine(root, "mcp.pid"))));

    public JsonObject Request(string method) => Requests.Single(request => (string?)request["method"] == method)["params"]!.AsObject();

    public void SetScenario(object scenario) => File.WriteAllText(Path.Combine(root, "scenario.json"), JsonSerializer.Serialize(scenario));

    private ProcessStartInfo Command(IReadOnlyList<string> arguments)
    {
        var info = AgentProcess.CreateStartInfo(Executable, arguments, root);
        info.Environment["FAKE_CODEX_STATE"] = root;
        return info;
    }

    public async Task<CodexSession> StartAsync(Func<AgentSessionOptions, AgentSessionOptions>? change = null)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        return (CodexSession)await Plugin.StartSessionAsync(change?.Invoke(Options) ?? Options, timeout.Token);
    }

    // Windows releases the folder of a killed process a moment after it has exited.
    public void Dispose()
    {
        var clock = Stopwatch.StartNew();
        while (true)
        {
            try
            {
                Directory.Delete(root, recursive: true);
                return;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException && clock.Elapsed < TimeSpan.FromSeconds(10))
            {
                Thread.Sleep(100);
            }
        }
    }
}
