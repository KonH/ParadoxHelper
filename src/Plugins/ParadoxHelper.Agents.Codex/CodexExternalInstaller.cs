using System.Diagnostics;
using ParadoxHelper.Core.Agents;

namespace ParadoxHelper.Agents.Codex;

internal sealed class CodexExternalInstaller(Func<IReadOnlyList<string>, ProcessStartInfo> command, string skillsDestination)
{
    public async Task InstallAsync(McpServerSpec mcpServer, string skillsDirectory, CancellationToken cancellationToken)
    {
        if (!File.Exists(mcpServer.Command)) throw new FileNotFoundException("MCP executable not found.", mcpServer.Command);
        SkillComposer.Validate(skillsDirectory, "codex", skillsDestination);
        // Codex replaces an existing entry with the same name.
        await AgentProcess.RunAsync("Codex", command(["mcp", "add", "paradox-helper", "--", mcpServer.Command, .. mcpServer.Arguments]), cancellationToken);
        try { SkillComposer.Compose(skillsDirectory, "codex", skillsDestination); }
        catch (Exception exception)
        {
            throw new InvalidOperationException($"The MCP server was added to Codex, but the skills were not copied to {skillsDestination}: {exception.Message} Install again to finish.", exception);
        }
    }
}
