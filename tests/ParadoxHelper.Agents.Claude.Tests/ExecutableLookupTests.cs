namespace ParadoxHelper.Agents.Claude.Tests;

[CollectionDefinition("Process environment", DisableParallelization = true)]
public sealed class ProcessEnvironmentCollection;

[Collection("Process environment")]
public sealed class ExecutableLookupTests
{
    [Fact]
    public void LookupSkipsEmptyQuotedAndRelativePathEntries()
    {
        var root = Directory.CreateTempSubdirectory("paradox-claude-path-").FullName;
        var previousDirectory = Environment.CurrentDirectory;
        var previousPath = Environment.GetEnvironmentVariable("PATH");
        try
        {
            var absolute = Directory.CreateDirectory(Path.Combine(root, "absolute")).FullName;
            var relative = Directory.CreateDirectory(Path.Combine(root, "relative")).FullName;
            var name = OperatingSystem.IsWindows() ? "claude.exe" : "claude";
            File.WriteAllText(Path.Combine(root, name), "foreign current-directory executable");
            File.WriteAllText(Path.Combine(relative, name), "foreign relative executable");
            File.WriteAllText(Path.Combine(absolute, name), "expected absolute executable");
            Environment.CurrentDirectory = root;
            Environment.SetEnvironmentVariable("PATH", string.Join(Path.PathSeparator, "", " ", "\"\"", ".", "relative", absolute, ""));
            Assert.Equal(Path.Combine(absolute, name), ClaudeCommands.FindExecutable());
        }
        finally
        {
            Environment.CurrentDirectory = previousDirectory;
            Environment.SetEnvironmentVariable("PATH", previousPath);
            Directory.Delete(root, true);
        }
    }
}
