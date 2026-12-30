using System.Text.Json;

namespace ParadoxHelper.Agents.Codex;

/// <summary>
/// Restrictions of the embedded session. Codex has no tool allowlist, so every known tool group is switched off by name
/// and the result is read back before the first turn.
/// </summary>
internal static class CodexLockdown
{
    private const string FeaturePrefix = "features.";

    /// <summary>Codex setting to value. The values are valid both as TOML and as JSON.</summary>
    public static IReadOnlyDictionary<string, string> Settings { get; } = new Dictionary<string, string>
    {
        ["sandbox_mode"] = "\"read-only\"",
        ["approval_policy"] = "\"never\"",
        ["web_search"] = "\"disabled\"",
        ["agents.enabled"] = "false",
        ["notify"] = "[]",
        ["project_doc_max_bytes"] = "0",
        ["skills.include_instructions"] = "false",
        ["skills.bundled.enabled"] = "false",
        ["features.shell_tool"] = "false",
        ["features.view_image"] = "false",
        ["features.image_generation"] = "false",
        ["features.browser_use"] = "false",
        ["features.computer_use"] = "false",
        ["features.apps"] = "false",
        ["features.plugins"] = "false",
        ["features.hooks"] = "false",
        ["features.goals"] = "false",
        ["features.memories"] = "false",
        ["features.sleep_tool"] = "false",
        ["features.tool_suggest"] = "false"
    };

    public static void VerifyConfig(JsonElement config)
    {
        foreach (var (key, expected) in Settings.Where(setting => !setting.Key.StartsWith(FeaturePrefix, StringComparison.Ordinal)))
        {
            Require(config, key, expected, key);
        }
        // The file would replace Codex's base instructions, and no override can unset it.
        if (Find(config, "model_instructions_file") is { ValueKind: not JsonValueKind.Null } file)
            throw new InvalidOperationException(
                $"The Codex setting model_instructions_file ({file}) is not supported in ParadoxHelper. Remove it from config.toml to use Codex here.");
    }

    public static void VerifyFeatures(IReadOnlyDictionary<string, bool> features)
    {
        foreach (var key in Settings.Keys.Where(key => key.StartsWith(FeaturePrefix, StringComparison.Ordinal)))
            if (!features.TryGetValue(key[FeaturePrefix.Length..], out var enabled) || enabled)
                throw NotApplied(key, enabled ? "true" : null);
    }

    public static void VerifyThread(JsonElement started, string codexHome)
    {
        Require(started, "thread.ephemeral", "true", "ephemeral");
        Require(started, "approvalPolicy", Settings["approval_policy"], "approval_policy");
        Require(started, "sandbox.type", "\"readOnly\"", "sandbox_mode");
        Require(started, "sandbox.networkAccess", "false", "sandbox_mode");
        if (Find(started, "instructionSources") is not { ValueKind: JsonValueKind.Array } sources) throw NotApplied("project_doc_max_bytes", null);
        foreach (var source in sources.EnumerateArray())
            if (!string.Equals(Path.GetDirectoryName(source.GetString()), Path.TrimEndingDirectorySeparator(codexHome), StringComparison.OrdinalIgnoreCase))
                throw NotApplied("project_doc_max_bytes", source.GetString());
    }

    public static void VerifyServers(IEnumerable<JsonElement> servers, IReadOnlySet<string> own)
    {
        var missing = own.ToHashSet();
        foreach (var server in servers)
        {
            var name = server.GetProperty("name").GetString()!;
            var status = Find(server, "runtimeStatus")?.GetString();
            if (own.Contains(name))
            {
                if (status != "connected" || Find(server, "tools") is not { ValueKind: JsonValueKind.Object } tools || !tools.EnumerateObject().Any())
                    throw new InvalidOperationException($"Codex did not connect to the MCP server {name} (status: {status ?? "none"}, error: {Find(server, "toolsError")}).");
                missing.Remove(name);
            }
            else if (status != "disabled") throw NotApplied($"mcp_servers.{name}.enabled", status);
        }
        if (missing.Count > 0) throw new InvalidOperationException($"Codex did not start the MCP server {string.Join(", ", missing)}.");
    }

    private static void Require(JsonElement element, string path, string expected, string setting)
    {
        var actual = Find(element, path)?.GetRawText();
        if (actual != expected) throw NotApplied(setting, actual);
    }

    private static JsonElement? Find(JsonElement element, string path)
    {
        foreach (var part in path.Split('.'))
            if (element.ValueKind != JsonValueKind.Object || !element.TryGetProperty(part, out element)) return null;
        return element;
    }

    private static InvalidOperationException NotApplied(string setting, string? actual) =>
        new($"Codex did not apply the ParadoxHelper restriction {setting} (actual value: {actual ?? "none"}). The session was not started.");
}
