using System.Text.RegularExpressions;

namespace ParadoxHelper.Agents.Claude;

/// <summary>A failed <c>claude</c> command. Claude colors its messages even when the output is redirected, so ANSI codes are removed.</summary>
public sealed partial class ClaudeCommandException : InvalidOperationException
{
    public ClaudeCommandException(int exitCode, string standardOutput, string standardError)
        : base($"Claude exited with code {exitCode}: {Plain(standardOutput)}\nStderr: {Plain(standardError)}")
    {
        ExitCode = exitCode;
        StandardOutput = Plain(standardOutput);
        StandardError = Plain(standardError);
    }

    public int ExitCode { get; }
    public string StandardOutput { get; }
    public string StandardError { get; }

    private static string Plain(string text) => AnsiCode().Replace(text, "");

    [GeneratedRegex(@"\x1B\[[0-9;]*m")]
    private static partial Regex AnsiCode();
}
