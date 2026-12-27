namespace ParadoxHelper.Agents.Claude;

public sealed class ClaudeCommandException(int exitCode, string standardOutput, string standardError)
    : InvalidOperationException($"Claude exited with code {exitCode}: {standardOutput}\nStderr: {standardError}")
{
    public int ExitCode { get; } = exitCode;
    public string StandardOutput { get; } = standardOutput;
    public string StandardError { get; } = standardError;
}
