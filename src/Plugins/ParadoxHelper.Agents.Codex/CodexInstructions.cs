using System.Text;

namespace ParadoxHelper.Agents.Codex;

/// <summary>The restricted session has no file tool, so the shared skill texts are passed as session instructions.</summary>
internal static class CodexInstructions
{
    public static string Build(string skillsDirectory, string? responseLanguage)
    {
        var shared = Path.Combine(skillsDirectory, "shared");
        var files = Directory.EnumerateFiles(shared, "*.md", SearchOption.AllDirectories)
            .Select(file => Path.GetRelativePath(shared, file).Replace('\\', '/'))
            .Order(StringComparer.Ordinal).ToArray();
        if (files.Length == 0) throw new InvalidDataException($"No skill texts found in {shared}.");
        var text = new StringBuilder("""
            You are the game advisor inside the ParadoxHelper desktop app. Answer the player's questions with the paradox-helper MCP tools.
            This session has no shell and no file access: do not try to run commands or to read or write files.
            Follow the guides below. They are complete; links between them refer to the files in this message.

            """);
        foreach (var file in files)
            text.Append($"\n<file path=\"{file}\">\n{File.ReadAllText(Path.Combine(shared, file)).Trim()}\n</file>\n");
        if (responseLanguage is not null)
            text.Append($"\nWrite every answer in {responseLanguage}, even when the message, a guide or a tool result is in another language. " +
                "If the user asks for another language in the chat, use that language instead.\n");
        return text.ToString();
    }
}
