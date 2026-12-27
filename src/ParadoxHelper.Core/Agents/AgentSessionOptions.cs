namespace ParadoxHelper.Core.Agents;

/// <param name="SkillsDirectory">Shipped skills root with <c>shared/</c> and <c>agents/&lt;agent&gt;/</c> subfolders.</param>
public sealed record AgentSessionOptions(
    string WorkingDirectory,
    IReadOnlyList<McpServerSpec> McpServers,
    string SkillsDirectory);

public sealed record McpServerSpec(string Name, string Command, IReadOnlyList<string> Arguments);
