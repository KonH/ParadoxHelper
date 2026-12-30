namespace ParadoxHelper.Core.Agents;

/// <param name="SkillsDirectory">Shipped skills root with <c>shared/</c> and <c>agents/&lt;agent&gt;/</c> subfolders.</param>
public sealed record AgentSessionOptions(
    string WorkingDirectory,
    IReadOnlyList<McpServerSpec> McpServers,
    string SkillsDirectory)
{
    /// <summary>English name of the language the agent answers in unless the user asks for another; null adds no instruction.</summary>
    public string? ResponseLanguage { get; init; }
    /// <summary><see cref="AgentModel.Id"/> to run; null passes no model.</summary>
    public string? Model { get; init; }
    /// <summary>One of the model's efforts; null passes none. Valid without <see cref="Model"/>.</summary>
    public string? Effort { get; init; }
}

public sealed record McpServerSpec(string Name, string Command, IReadOnlyList<string> Arguments);
