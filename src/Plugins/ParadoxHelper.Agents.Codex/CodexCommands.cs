using System.Runtime.InteropServices;
using System.Text.Json;
using ParadoxHelper.Core.Agents;

namespace ParadoxHelper.Agents.Codex;

public static class CodexCommands
{
    /// <summary>Codex refuses to start when it does not know one of the overrides, so a renamed restriction cannot get lost.</summary>
    public static IReadOnlyList<string> AppServerArguments { get; } =
        ["app-server", .. CodexLockdown.Settings.SelectMany(setting => new[] { "-c", $"{setting.Key}={setting.Value}" })];

    /// <summary>The restricted start with the model and effort of one session; null keeps the user's Codex default.</summary>
    public static IReadOnlyList<string> SessionArguments(string? model, string? effort)
    {
        List<string> arguments = [.. AppServerArguments];
        if (model is not null) arguments.AddRange(["-c", $"model={JsonSerializer.Serialize(model)}"]);
        if (effort is not null) arguments.AddRange(["-c", $"model_reasoning_effort={JsonSerializer.Serialize(effort)}"]);
        return arguments;
    }

    /// <summary>The user's Codex configuration folder; every <c>codex</c> command follows the same override.</summary>
    public static string HomeDirectory => Environment.GetEnvironmentVariable("CODEX_HOME") is { Length: > 0 } directory
        ? Path.GetFullPath(directory)
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".codex");

    public static string FindExecutable()
    {
        var name = OperatingSystem.IsWindows() ? "codex.exe" : "codex";
        foreach (var directory in AgentProcess.PathDirectories())
        {
            // The npm shim codex.cmd needs Node.js, so its native executable is started instead.
            string[] candidates = [Path.Combine(directory, name), .. NpmExecutables(directory)];
            if (candidates.FirstOrDefault(File.Exists) is { } path) return path;
        }
        var standalone = Path.Combine(HomeDirectory, "packages", "standalone", "current", "bin", name);
        return File.Exists(standalone) ? standalone : throw new FileNotFoundException(
            $"Codex CLI was not found on PATH, in an npm installation on PATH, or at {standalone}.");
    }

    private static IEnumerable<string> NpmExecutables(string directory)
    {
        if (!OperatingSystem.IsWindows() || !File.Exists(Path.Combine(directory, "codex.cmd"))) return [];
        var (package, target) = RuntimeInformation.OSArchitecture == Architecture.Arm64
            ? ("codex-win32-arm64", "aarch64-pc-windows-msvc")
            : ("codex-win32-x64", "x86_64-pc-windows-msvc");
        var scope = Path.Combine(directory, "node_modules", "@openai");
        return new[] { Path.Combine(scope, "codex", "node_modules", "@openai"), scope }
            .Select(root => Path.Combine(root, package, "vendor", target, "bin", "codex.exe"));
    }
}
