using System.Text.Json;
using ParadoxHelper.Core.Agents;

namespace ParadoxHelper.Agents.Claude;

/// <summary>Reads the model list from the <c>initialize</c> control response of Claude Code.</summary>
internal static class ClaudeModelCatalog
{
    private const string DefaultValue = "default";

    public static AgentModelCatalog Parse(string output)
    {
        foreach (var line in output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            using var document = JsonDocument.Parse(line);
            var root = document.RootElement;
            if (root.GetProperty("type").GetString() != "control_response") continue;
            var response = root.GetProperty("response");
            if (response.GetProperty("subtype").GetString() != "success")
                throw new InvalidDataException($"Claude rejected the model list request: {line}");
            return Read(response.GetProperty("response").GetProperty("models"));
        }
        throw new InvalidDataException("Claude did not answer the model list request.");
    }

    private static AgentModelCatalog Read(JsonElement models)
    {
        List<(AgentModel Model, string? Resolved)> entries = [..models.EnumerateArray().Select(item => (
            new AgentModel(Text(item, "value"), Text(item, "displayName"),
                item.TryGetProperty("supportedEffortLevels", out var levels)
                    ? [..levels.EnumerateArray().Select(level => level.GetString()!)] : []),
            item.TryGetProperty("resolvedModel", out var resolved) ? resolved.GetString() : null))];
        var fallback = entries.SingleOrDefault(entry => entry.Model.Id == DefaultValue);
        if (fallback.Model is null) throw new InvalidDataException("Claude listed no default model.");
        var listed = entries.Where(entry => entry.Model.Id != DefaultValue).ToList();
        var name = listed.FirstOrDefault(entry => entry.Resolved == fallback.Resolved).Model?.DisplayName
            ?? fallback.Resolved ?? fallback.Model.DisplayName;
        return new(fallback.Model with { DisplayName = name }, [..listed.Select(entry => entry.Model)]);
    }

    private static string Text(JsonElement item, string name) =>
        item.GetProperty(name).GetString() ?? throw new InvalidDataException($"Claude listed a model without {name}.");
}
