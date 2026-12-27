using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace ParadoxHelper.Agents.Claude.Tests;

internal static class FixtureSanitizer
{
    public static IEnumerable<string> Sanitize(IEnumerable<string> lines, string workingDirectory)
    {
        Dictionary<string, string> identifiers = [];
        foreach (var line in lines)
        {
            var root = JsonNode.Parse(line)!;
            SanitizeNode(root);
            yield return root.ToJsonString();
        }

        void SanitizeNode(JsonNode node)
        {
            if (node is JsonObject obj)
            {
                foreach (var property in obj.ToArray())
                {
                    if (property.Value is JsonValue value && value.TryGetValue<string>(out var text))
                    {
                        if (property.Key is "id" or "uuid" || property.Key.EndsWith("_id", StringComparison.Ordinal))
                        {
                            obj[property.Key] = Identifier(text);
                        }
                        else if (property.Key == "credential_expires_at") obj[property.Key] = "<TIMESTAMP>";
                        else obj[property.Key] = SanitizeText(text);
                    }
                    else if (property.Value is not null) SanitizeNode(property.Value);
                }
            }
            else if (node is JsonArray array)
            {
                for (var i = 0; i < array.Count; i++)
                {
                    if (array[i] is JsonValue value && value.TryGetValue<string>(out var text))
                        array[i] = SanitizeText(text);
                    else if (array[i] is { } child) SanitizeNode(child);
                }
            }
        }

        string SanitizeText(string text)
        {
            if (Path.IsPathFullyQualified(text) && !text.StartsWith(workingDirectory, StringComparison.OrdinalIgnoreCase))
                return "<PATH>";
            text = text.Replace(workingDirectory, "<WORKING_DIRECTORY>", StringComparison.OrdinalIgnoreCase)
                .Replace(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "<USER_PROFILE>", StringComparison.OrdinalIgnoreCase);
            text = Regex.Replace(text, @"[\w.+-]+@[\w.-]+\.[A-Za-z]{2,}", "<EMAIL>");
            return Regex.Replace(text, @"\b(?:msg_[A-Za-z0-9]+|[0-9a-fA-F]{8}(?:-[0-9a-fA-F]{4}){3}-[0-9a-fA-F]{12})\b", match => Identifier(match.Value));
        }

        string Identifier(string text)
        {
            if (!identifiers.TryGetValue(text, out var placeholder))
                identifiers[text] = placeholder = $"<id-{identifiers.Count + 1}>";
            return placeholder;
        }
    }
}
