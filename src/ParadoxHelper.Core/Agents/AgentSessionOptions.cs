namespace ParadoxHelper.Core.Agents;

/// <param name="SkillsDirectory">Shipped skills root with <c>shared/</c> and <c>agents/&lt;agent&gt;/</c> subfolders.</param>
/// <param name="ResponseLanguage">English name of the language the agent answers in unless the user asks for another; null adds no instruction.</param>
public sealed record AgentSessionOptions(
    string WorkingDirectory,
    IReadOnlyList<McpServerSpec> McpServers,
    string SkillsDirectory,
    string? ResponseLanguage = null);

public sealed record McpServerSpec(string Name, string Command, IReadOnlyList<string> Arguments);
