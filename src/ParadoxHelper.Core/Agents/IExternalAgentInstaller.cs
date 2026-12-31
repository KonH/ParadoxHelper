namespace ParadoxHelper.Core.Agents;

/// <summary>Optional capability of an <see cref="IAgentPlugin"/>: makes ParadoxHelper available in the user's own agent, outside the App.</summary>
public interface IExternalAgentInstaller
{
    /// <summary>Registers the MCP server and installs the skills for the current user. A repeated call replaces the previous installation.</summary>
    Task InstallAsync(McpServerSpec mcpServer, string skillsDirectory, CancellationToken cancellationToken);
}
