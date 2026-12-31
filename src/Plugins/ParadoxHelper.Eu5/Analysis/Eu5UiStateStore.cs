using System.Text.Json;
using ParadoxHelper.Core;

namespace ParadoxHelper.Eu5.Analysis;

/// <summary>Persists EU5 UI choices (selected goal) under the App data directory. A corrupt file is an error, never reset.</summary>
public sealed class Eu5UiStateStore(string? filePath = null)
{
    public string FilePath { get; } = filePath ?? Path.Combine(AppPaths.DataDirectory, "eu5", "ui-state.json");

    /// <summary>Returns null when no state was saved yet.</summary>
    public string? LoadSelectedGoalId()
    {
        string json;
        try { json = File.ReadAllText(FilePath); }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException) { return null; }
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object || root.EnumerateObject().Any(p => p.Name != "selectedGoalId")
                || !root.TryGetProperty("selectedGoalId", out var goal) || goal.ValueKind is not (JsonValueKind.String or JsonValueKind.Null))
                throw new InvalidDataException("expected {\"selectedGoalId\": string or null}");
            return goal.GetString();
        }
        catch (Exception exception) when (exception is JsonException or InvalidDataException)
        {
            throw new InvalidDataException($"EU5 UI state file '{FilePath}' is corrupt ({exception.Message}). Fix or delete it.", exception);
        }
    }

    public void SaveSelectedGoalId(string? goalId)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        var temp = FilePath + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(new { selectedGoalId = goalId }));
        File.Move(temp, FilePath, overwrite: true);
    }
}
