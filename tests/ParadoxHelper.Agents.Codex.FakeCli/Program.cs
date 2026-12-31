using System.Diagnostics;
using System.Text;
using System.Text.Json.Nodes;

// Stands in for the codex CLI in tests. Answers come from output recorded with codex-cli 0.180.0 (Fixtures/README.md);
// overrides, user settings and MCP servers change them the way the real CLI does. FAKE_CODEX_STATE holds one test's files.
Console.InputEncoding = Console.OutputEncoding = new UTF8Encoding(false);
var state = Environment.GetEnvironmentVariable("FAKE_CODEX_STATE") ?? throw new InvalidOperationException("FAKE_CODEX_STATE is not set.");
var scenario = JsonNode.Parse(File.ReadAllText(Path.Combine(state, "scenario.json")))!.AsObject();

switch (args.FirstOrDefault())
{
    case "--version":
        Console.WriteLine("codex-cli 0.180.0");
        return 0;
    case "mcp":
        File.AppendAllLines(Path.Combine(state, "commands.log"), [string.Join('|', args)]);
        if (scenario["createDuringMcpAdd"] is { } foreign)
        {
            Directory.CreateDirectory(Path.GetDirectoryName((string)foreign!)!);
            File.WriteAllText((string)foreign!, "foreign");
        }
        if (scenario["failMcpAdd"] is null) return 0;
        Console.Error.WriteLine("Error: cannot write config.toml");
        return 1;
    case null:
    case "mcp-server": // started below like a real MCP server
        while (Console.In.ReadLine() is not null) { }
        if (scenario["lingeringServer"] is not null) Thread.Sleep(TimeSpan.FromMinutes(1));
        return 0;
    case "app-server":
        return new AppServer(state, scenario).Run(args[1..]);
    default:
        throw new ArgumentException($"Unexpected command: {string.Join(' ', args)}");
}

internal sealed class AppServer(string state, JsonObject scenario)
{
    private readonly JsonObject config = Fixture("config-read.json")["config"]!.AsObject();
    private readonly Dictionary<string, (bool Enabled, bool Default)> features = JsonNode.Parse(ReadFixture("features.json"))!.AsArray()
        .ToDictionary(feature => (string)feature!["name"]!, feature => ((bool)feature!["defaultEnabled"]!, (bool)feature["defaultEnabled"]!));
    private readonly JsonObject servers = scenario["userServers"]?.DeepClone().AsObject() ?? [];
    private readonly List<Process> mcpServers = []; // keeps their input open
    private string? pendingQuestion;

    private static string ReadFixture(string name) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", name));
    private static JsonObject Fixture(string name) => JsonNode.Parse(ReadFixture(name))!.AsObject();
    private bool Ignores(string setting) => scenario["ignoredOverrides"]?.AsArray().Any(item => (string)item! == setting) == true;

    public int Run(string[] arguments)
    {
        if (scenario["userConfig"] is JsonObject userConfig)
            foreach (var (key, value) in userConfig) config[key] = value?.DeepClone();
        if (scenario["userFeatures"] is JsonObject userFeatures)
            foreach (var (name, enabled) in userFeatures) features[name] = ((bool)enabled!, features[name].Default);
        for (var index = 0; index < arguments.Length; index += 2)
        {
            if (arguments[index] != "-c") throw new ArgumentException(arguments[index]);
            var (key, value) = (arguments[index + 1].Split('=', 2)[0], JsonNode.Parse(arguments[index + 1].Split('=', 2)[1]));
            if (key.StartsWith("features.") && (!features.ContainsKey(key[9..]) || (string?)scenario["renamedFeature"] == key[9..]))
            {
                Console.Error.WriteLine($"Error: unknown configuration field `{key}` for -c/--config. Use a dedicated flag or set the key in config.toml.");
                return 1;
            }
            if (Ignores(key)) continue;
            if (key.StartsWith("features.")) features[key[9..]] = ((bool)value!, features[key[9..]].Default);
            else Set(config, key.Split('.'), value);
        }
        while (Console.ReadLine() is { } line)
        {
            File.AppendAllLines(Path.Combine(state, "requests.jsonl"), [line]);
            if (Handle(JsonNode.Parse(line)!.AsObject()) is { } exitCode) return exitCode;
        }
        return 0;
    }

    private static void Set(JsonObject target, string[] path, JsonNode? value)
    {
        foreach (var part in path[..^1]) target = (JsonObject)(target[part] as JsonObject ?? (target[part] = new JsonObject()));
        target[path[^1]] = value;
    }

    private int? Handle(JsonObject message)
    {
        var id = message["id"]?.DeepClone();
        var parameters = message["params"] as JsonObject;
        switch ((string?)message["method"])
        {
            case "initialize": Reply(id, Fixture("initialize.json")); break;
            case "initialized": break;
            case "account/read":
                Reply(id, new JsonObject { ["account"] = scenario["account"]?.DeepClone(), ["requiresOpenaiAuth"] = scenario["customProvider"] is null });
                break;
            case "config/read":
                config["mcp_servers"] = servers.DeepClone();
                Reply(id, new JsonObject { ["config"] = config.DeepClone() });
                break;
            case "thread/start": Reply(id, StartThread(parameters!)); break;
            case "experimentalFeature/list":
                Page(id, parameters!, [.. features.Select(feature => new JsonObject
                    { ["name"] = feature.Key, ["enabled"] = feature.Value.Enabled, ["defaultEnabled"] = feature.Value.Default })], 100);
                break;
            case "model/list": Page(id, parameters!, [.. Fixture("model-list.json")["data"]!.AsArray().Select(model => model!.DeepClone())], 4); break;
            case "mcpServerStatus/list":
                Page(id, parameters!, [.. servers.Select(server => Status(server.Key, server.Value!))], 1);
                if (scenario["stopsReading"] is not null) Thread.Sleep(TimeSpan.FromMinutes(1));
                break;
            case "turn/start": return Turn(id, (string)parameters!["input"]![0]!["text"]!);
            case "turn/interrupt":
                if (scenario["ignoreInterrupt"] is not null) break;
                Reply(id, []);
                CompleteTurn("interrupted", null);
                break;
            case null when pendingQuestion is not null && (string?)id == pendingQuestion:
                Delta("m1", (string)message["error"]!["message"]!);
                CompleteTurn("completed", null);
                break;
            default: Send(new() { ["id"] = id, ["error"] = new JsonObject { ["code"] = -32601, ["message"] = $"unknown method {message["method"]}" } }); break;
        }
        return null;
    }

    private JsonObject StartThread(JsonObject parameters)
    {
        // The real CLI drops the start-up feature overrides when a request brings its own features table.
        if (parameters["config"]?["features"] is not null)
            foreach (var name in features.Keys.ToArray()) features[name] = (features[name].Default, features[name].Default);
        foreach (var (name, entry) in parameters["config"]!["mcp_servers"]!.AsObject())
        {
            var merged = servers[name]?.DeepClone().AsObject() ?? [];
            if (!Ignores($"mcp_servers.{name}.enabled"))
                foreach (var (key, value) in entry!.AsObject()) merged[key] = value?.DeepClone();
            servers[name] = merged;
        }
        if (scenario["lateServer"] is { } late) servers[(string)late!] = new JsonObject { ["enabled"] = true };
        foreach (var (_, server) in servers)
            if ((bool?)server!["required"] == true)
            {
                var start = new ProcessStartInfo((string)server["command"]!) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true };
                foreach (var argument in server["args"]!.AsArray()) start.ArgumentList.Add((string)argument!);
                var process = Process.Start(start)!;
                mcpServers.Add(process);
                File.WriteAllText(Path.Combine(state, "mcp.pid"), process.Id.ToString());
            }

        var result = Fixture("thread-start.json");
        result["thread"]!["ephemeral"] = scenario["savesThreads"] is null && (bool)parameters["ephemeral"]!;
        result["approvalPolicy"] = config["approval_policy"]?.DeepClone();
        result["model"] = config["model"]?.DeepClone() ?? result["model"]!.DeepClone();
        result["reasoningEffort"] = config["model_reasoning_effort"]?.DeepClone();
        if (scenario["threadSandbox"] is { } sandbox) result["sandbox"] = sandbox.DeepClone();
        var home = (string)Fixture("initialize.json")["codexHome"]!;
        result["instructionSources"] = new JsonArray([$@"{home}\AGENTS.md", .. scenario["projectInstructions"] is { } project ? new[] { (JsonNode?)(string)project! } : []]);
        if (scenario["withoutThreadField"] is { } path)
        {
            var parts = ((string)path!).Split('.');
            parts[..^1].Aggregate(result, (parent, part) => parent[part]!.AsObject()).Remove(parts[^1]);
        }
        return result;
    }

    private JsonObject Status(string name, JsonNode server)
    {
        var status = Fixture("mcp-status.json");
        status["name"] = name;
        if (scenario["withoutServerStatus"] is not null)
        {
            status.Remove("runtimeStatus");
            return status;
        }
        if ((bool?)server["enabled"] != false && scenario["unavailableServer"] is null) return status;
        status["runtimeStatus"] = (bool?)server["enabled"] == false ? "disabled" : "failed";
        status["tools"] = new JsonObject();
        return status;
    }

    private void Page(JsonNode? id, JsonObject parameters, JsonNode[] items, int size)
    {
        var start = parameters["cursor"] is { } cursor ? int.Parse((string)cursor!) : 0;
        var next = start + size < items.Length ? (start + size).ToString() : null;
        Reply(id, new JsonObject { ["data"] = new JsonArray([.. items.Skip(start).Take(size)]), ["nextCursor"] = next });
    }

    private int? Turn(JsonNode? id, string text)
    {
        if (text == "no answer") return null;
        Reply(id, new JsonObject { ["turn"] = new JsonObject { ["id"] = Recorded.TurnId, ["status"] = "inProgress" } });
        switch (text)
        {
            case "recorded":
                foreach (var line in File.ReadLines(Path.Combine(AppContext.BaseDirectory, "Fixtures", "turn-events.jsonl"))) Console.WriteLine(line);
                break;
            case "two messages":
                Delta("m1", "Checking.");
                Delta("m2", "Done.");
                CompleteTurn("completed", null);
                break;
            case "hang": Delta("m1", "ready"); break;
            case "gated":
                File.WriteAllText(Path.Combine(state, "turn-waiting"), "");
                if (!SpinWait.SpinUntil(() => File.Exists(Path.Combine(state, "release-turn")), TimeSpan.FromSeconds(20)))
                    throw new TimeoutException("The test did not release the turn.");
                Delta("m1", "Reply received while away.");
                CompleteTurn("completed", null);
                break;
            case var prompt when prompt.StartsWith("Advise from the EU5 advisor skill.", StringComparison.Ordinal):
                Delta("m1", "The playbook opened a fresh session.\n\n| Resource | Count |\n|---|---|\n| Gold | 7 |");
                CompleteTurn("completed", null);
                break;
            case "usage limit":
                CompleteTurn("failed", new JsonObject { ["message"] = "You've hit your usage limit." });
                break;
            case "ask permission":
                pendingQuestion = "question-1";
                Send(new() { ["id"] = pendingQuestion, ["method"] = "item/commandExecution/requestApproval", ["params"] = new JsonObject() });
                break;
            case "garbage": Console.WriteLine("not json"); break;
            case "crash":
                Console.Error.WriteLine("diagnostic evidence");
                return 17;
            default: throw new ArgumentException(text);
        }
        return null;
    }

    private static void Delta(string item, string text) => Send(new()
    {
        ["method"] = "item/agentMessage/delta",
        ["params"] = new JsonObject { ["threadId"] = "t", ["turnId"] = Recorded.TurnId, ["itemId"] = item, ["delta"] = text }
    });

    private static void CompleteTurn(string status, JsonObject? error) => Send(new()
    {
        ["method"] = "turn/completed",
        ["params"] = new JsonObject { ["threadId"] = "t", ["turn"] = new JsonObject { ["id"] = Recorded.TurnId, ["status"] = status, ["error"] = error } }
    });

    private static void Reply(JsonNode? id, JsonObject result) => Send(new() { ["id"] = id, ["result"] = result });
    private static void Send(JsonObject message) => Console.WriteLine(message.ToJsonString());
}

internal static class Recorded
{
    public static string TurnId { get; } = (string)JsonNode.Parse(File.ReadLines(Path.Combine(AppContext.BaseDirectory, "Fixtures", "turn-events.jsonl")).First())!["params"]!["turn"]!["id"]!;
}
