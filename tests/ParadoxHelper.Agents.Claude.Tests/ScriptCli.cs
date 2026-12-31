using System.Diagnostics;
using System.Text;
using ParadoxHelper.Core.Agents;
using ParadoxHelper.Tests;

namespace ParadoxHelper.Agents.Claude.Tests;

internal sealed class ScriptCli : IDisposable
{
    public string Root { get; } = Directory.CreateTempSubdirectory("paradox-claude-script-cli-").FullName;
    private readonly string scriptPath;

    public ScriptCli(string script)
    {
        scriptPath = Path.Combine(Root, "cli.ps1");
        File.WriteAllText(scriptPath, """
            $ErrorActionPreference = 'Stop'
            [Console]::InputEncoding = New-Object System.Text.UTF8Encoding($false)
            [Console]::OutputEncoding = New-Object System.Text.UTF8Encoding($false)

            """ + script, new UTF8Encoding(true));
    }

    public ProcessStartInfo Command(IReadOnlyList<string> arguments)
    {
        var executable = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "WindowsPowerShell", "v1.0", "powershell.exe");
        return AgentProcess.CreateStartInfo(executable, ["-NoProfile", "-NonInteractive", "-File", scriptPath, .. arguments], Root);
    }

    public void Dispose() => ReleasedDirectory.Delete(Root);
}
