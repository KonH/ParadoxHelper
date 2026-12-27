using System.Diagnostics;
using System.Text;
using System.Text.Json;
using ParadoxHelper.Core.Agents;

namespace ParadoxHelper.Agents.Claude;

public static class ClaudeCommands
{
    public static string FindExecutable()
    {
        var name = OperatingSystem.IsWindows() ? "claude.exe" : "claude";
        foreach (var directory in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator))
        {
            var candidate = directory.Trim().Trim('"');
            if (string.IsNullOrWhiteSpace(candidate) || !Path.IsPathFullyQualified(candidate)) continue;
            var path = Path.Combine(candidate, name);
            if (File.Exists(path)) return path;
        }
        var native = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "bin", name);
        return File.Exists(native) ? native : throw new FileNotFoundException("Claude Code CLI was not found on PATH or in ~/.local/bin.");
    }

    public static ProcessStartInfo Create(string executable, IEnumerable<string> arguments, string? workingDirectory = null)
    {
        var info = new ProcessStartInfo(executable)
        {
            UseShellExecute = false, RedirectStandardInput = true, RedirectStandardOutput = true,
            RedirectStandardError = true, CreateNoWindow = true,
            StandardInputEncoding = new UTF8Encoding(false), StandardOutputEncoding = new UTF8Encoding(false),
            StandardErrorEncoding = new UTF8Encoding(false)
        };
        if (workingDirectory is not null) info.WorkingDirectory = workingDirectory;
        foreach (var argument in arguments) info.ArgumentList.Add(argument);
        return info;
    }

    public static async Task<string> RunAsync(ProcessStartInfo info, CancellationToken cancellationToken)
    {
        using var process = Process.Start(info) ?? throw new InvalidOperationException("Could not start Claude Code.");
        var output = process.StandardOutput.ReadToEndAsync(cancellationToken);
        var error = process.StandardError.ReadToEndAsync(cancellationToken);
        process.StandardInput.Close();
        try { await process.WaitForExitAsync(cancellationToken); }
        finally { if (!process.HasExited) process.Kill(entireProcessTree: true); }
        var stderr = await error;
        if (process.ExitCode != 0) throw new ClaudeCommandException(process.ExitCode, await output, stderr);
        return await output;
    }

    public static string McpConfig(IReadOnlyList<McpServerSpec> servers) => JsonSerializer.Serialize(new
    {
        mcpServers = servers.ToDictionary(s => s.Name, s => new { type = "stdio", command = s.Command, args = s.Arguments })
    });

    public static IReadOnlyList<string> SessionArguments(string configPath, string? model = null)
    {
        List<string> args = ["-p", "--input-format", "stream-json", "--output-format", "stream-json", "--verbose",
            "--include-partial-messages", "--mcp-config", configPath, "--strict-mcp-config",
            "--tools", "Read,Glob,Grep,Skill", "--allowedTools", "mcp__paradox-helper", "Read", "Glob", "Grep", "Skill",
            "--permission-mode", "dontAsk", "--setting-sources", "project", "--no-session-persistence"];
        if (model is not null) args.AddRange(["--model", model]);
        return args;
    }

    public static void RejectForeignProjectSettings(string workingDirectory)
    {
        foreach (var name in (string[])["settings.json", "settings.local.json"])
        {
            var path = Path.Combine(workingDirectory, ".claude", name);
            if (File.Exists(path))
                throw new InvalidOperationException(
                    $"Unexpected Claude project settings at {path}. The session workspace may contain only composed skills.");
        }
    }

    public static IReadOnlyList<string> InstallArguments(string mcpExecutable) =>
        ["mcp", "add", "--scope", "user", "paradox-helper", "--", mcpExecutable];

    public static IReadOnlyList<string> UninstallArguments => ["mcp", "remove", "--scope", "user", "paradox-helper"];
}
