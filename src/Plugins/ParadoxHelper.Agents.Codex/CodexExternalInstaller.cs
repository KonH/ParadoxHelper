using System.Diagnostics;
using ParadoxHelper.Core.Agents;

namespace ParadoxHelper.Agents.Codex;

internal sealed class CodexExternalInstaller(Func<IReadOnlyList<string>, ProcessStartInfo> command, string skillsDestination)
{
    public async Task InstallAsync(string mcpExecutable, string skillsDirectory, CancellationToken cancellationToken)
    {
        if (!File.Exists(mcpExecutable)) throw new FileNotFoundException("MCP executable not found.", mcpExecutable);
        SkillComposer.Validate(skillsDirectory, "codex", skillsDestination);
        // Codex replaces an existing entry with the same name.
        await AgentProcess.RunAsync("Codex", command(["mcp", "add", "paradox-helper", "--", mcpExecutable]), cancellationToken);
        try { SkillComposer.Compose(skillsDirectory, "codex", skillsDestination); }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new IOException($"The MCP server was added to Codex, but the skills were not copied to {skillsDestination}: {exception.Message} Install again to finish.", exception);
        }
    }
}
