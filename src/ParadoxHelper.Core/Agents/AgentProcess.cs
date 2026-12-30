using System.Diagnostics;
using System.Text;

namespace ParadoxHelper.Core.Agents;

public static class AgentProcess
{
    public static IEnumerable<string> PathDirectories() =>
        (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator)
            .Select(directory => directory.Trim().Trim('"'))
            .Where(directory => !string.IsNullOrWhiteSpace(directory) && Path.IsPathFullyQualified(directory));

    public static ProcessStartInfo CreateStartInfo(string executable, IEnumerable<string> arguments, string? workingDirectory = null)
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

    /// <summary>Runs a command to completion, with <paramref name="input"/> as its only input line, and returns its standard output.</summary>
    /// <exception cref="AgentCommandException">The command exited with a non-zero code.</exception>
    public static async Task<string> RunAsync(string agentName, ProcessStartInfo info, CancellationToken cancellationToken, string? input = null)
    {
        using var process = Process.Start(info) ?? throw new InvalidOperationException($"Could not start {agentName}.");
        var output = process.StandardOutput.ReadToEndAsync(cancellationToken);
        var error = process.StandardError.ReadToEndAsync(cancellationToken);
        try
        {
            if (input is not null) await process.StandardInput.WriteLineAsync(input.AsMemory(), cancellationToken);
            process.StandardInput.Close();
            await process.WaitForExitAsync(cancellationToken);
        }
        finally { if (!process.HasExited) process.Kill(entireProcessTree: true); }
        var stderr = await error;
        if (process.ExitCode != 0) throw new AgentCommandException(agentName, process.ExitCode, await output, stderr);
        return await output;
    }
}
