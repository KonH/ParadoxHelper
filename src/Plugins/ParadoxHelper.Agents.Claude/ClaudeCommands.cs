using System.Diagnostics;
using System.Text.Json;
using ParadoxHelper.Core.Agents;

namespace ParadoxHelper.Agents.Claude;

public static class ClaudeCommands
{
    public static string FindExecutable()
    {
        var name = OperatingSystem.IsWindows() ? "claude.exe" : "claude";
        foreach (var directory in AgentProcess.PathDirectories())
        {
            var path = Path.Combine(directory, name);
            if (File.Exists(path)) return path;
        }
        var native = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "bin", name);
        return File.Exists(native) ? native : throw new FileNotFoundException("Claude Code CLI was not found on PATH or in ~/.local/bin.");
    }

    /// <summary>The user's Claude Code configuration folder; <c>claude mcp add</c> follows the same override.</summary>
    public static string ConfigDirectory => Environment.GetEnvironmentVariable("CLAUDE_CONFIG_DIR") is { Length: > 0 } directory
        ? Path.GetFullPath(directory)
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".claude");

    public static Task<string> RunAsync(ProcessStartInfo info, CancellationToken cancellationToken, string? input = null) =>
        AgentProcess.RunAsync("Claude", info, cancellationToken, input);

    public static string McpConfig(IReadOnlyList<McpServerSpec> servers) => JsonSerializer.Serialize(new
    {
        mcpServers = servers.ToDictionary(s => s.Name, s => new { type = "stdio", command = s.Command, args = s.Arguments })
    });

    public static IReadOnlyList<string> SessionArguments(string configPath, string? model = null, string? responseLanguage = null, string? effort = null)
    {
        List<string> args = ["-p", "--input-format", "stream-json", "--output-format", "stream-json", "--verbose",
            "--include-partial-messages", "--mcp-config", configPath, "--strict-mcp-config",
            "--tools", "Read,Glob,Grep,Skill", "--allowedTools", "mcp__paradox-helper", "Skill",
            "--permission-mode", "dontAsk", "--setting-sources", "project", "--no-session-persistence"];
        if (model is not null) args.AddRange(["--model", model]);
        if (effort is not null) args.AddRange(["--effort", effort]);
        if (responseLanguage is not null) args.AddRange(["--append-system-prompt",
            $"Write every answer in {responseLanguage}, even when the message, a skill or a tool result is in another language. " +
            "If the user asks for another language in the chat, use that language instead."]);
        return args;
    }

    /// <summary>A session that only answers the <c>initialize</c> control request, which lists models without a model call.</summary>
    public static IReadOnlyList<string> CatalogArguments { get; } = ["-p", "--input-format", "stream-json", "--output-format", "stream-json",
        "--verbose", "--strict-mcp-config", "--tools", "", "--setting-sources", "project", "--no-session-persistence"];

    public static string CatalogRequest => """{"type":"control_request","request_id":"models","request":{"subtype":"initialize"}}""";

    public static void RejectForeignWorkspaceEntries(string workingDirectory)
    {
        foreach (var entry in Directory.EnumerateFileSystemEntries(workingDirectory))
            if (!IsNamedDirectory(entry, ".claude"))
                throw ForeignWorkspace(entry);
        var claude = Path.Combine(workingDirectory, ".claude");
        if (!Directory.Exists(claude)) return;
        foreach (var entry in Directory.EnumerateFileSystemEntries(claude))
            if (!IsNamedDirectory(entry, "skills"))
                throw ForeignWorkspace(entry);
    }

    private static bool IsNamedDirectory(string path, string name) =>
        Directory.Exists(path) && Path.GetFileName(path).Equals(name, StringComparison.OrdinalIgnoreCase);

    private static InvalidOperationException ForeignWorkspace(string path) =>
        new($"Unexpected workspace entry at {path}. The session workspace may contain only composed skills under .claude/skills/.");

    public static IReadOnlyList<string> InstallArguments(McpServerSpec mcpServer) =>
        ["mcp", "add", "--scope", "user", "paradox-helper", "--", mcpServer.Command, .. mcpServer.Arguments];

    public static IReadOnlyList<string> UninstallArguments => ["mcp", "remove", "--scope", "user", "paradox-helper"];

    public static IReadOnlyList<string> GetArguments => ["mcp", "get", "paradox-helper"];
}
