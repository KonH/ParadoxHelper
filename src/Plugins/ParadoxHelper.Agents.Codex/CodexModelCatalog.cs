using System.Text.Json;
using ParadoxHelper.Core.Agents;

namespace ParadoxHelper.Agents.Codex;

internal static class CodexModelCatalog
{
    /// <summary>Efforts for work that the restricted session cannot do: task delegation and long-running tasks.</summary>
    private static readonly HashSet<string> UnsupportedEfforts = ["ultra", "persistent"];

    public static async Task<AgentModelCatalog> ReadAsync(AppServerClient client, JsonElement config, CancellationToken cancellationToken)
    {
        var listed = (await client.ListAsync("model/list", cursor => new { cursor }, cancellationToken))
            .Select(item => (Model: Read(item), IsDefault: item.GetProperty("isDefault").GetBoolean())).ToArray();
        // Codex runs the model from config.toml, else the one it marks as default.
        var configured = config.TryGetProperty("model", out var value) ? value.GetString() : null;
        var fallback = configured is null
            ? listed.FirstOrDefault(item => item.IsDefault).Model ?? throw new InvalidDataException("Codex listed no default model.")
            : listed.FirstOrDefault(item => item.Model.Id == configured).Model ?? new AgentModel(configured, configured, []);
        return new(fallback, [.. listed.Select(item => item.Model)]);
    }

    /// <summary>Codex accepts any model and effort name at the start and fails only when it asks the model.</summary>
    public static void Verify(AgentModelCatalog catalog, string? modelId, string? effort)
    {
        var model = modelId is null ? catalog.Default : catalog.Models.FirstOrDefault(item => item.Id == modelId)
            ?? throw new InvalidOperationException($"Codex does not offer the model {modelId}.");
        if (effort is not null && !model.Efforts.Contains(effort))
            throw new InvalidOperationException($"Codex does not offer the effort {effort} for {model.DisplayName}.");
    }

    private static AgentModel Read(JsonElement item) => new(
        item.GetProperty("model").GetString()!, item.GetProperty("displayName").GetString()!,
        [.. item.GetProperty("supportedReasoningEfforts").EnumerateArray()
            .Select(option => option.GetProperty("reasoningEffort").GetString()!).Where(effort => !UnsupportedEfforts.Contains(effort))]);
}
