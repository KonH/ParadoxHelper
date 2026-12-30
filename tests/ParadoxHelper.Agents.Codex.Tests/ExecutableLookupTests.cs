namespace ParadoxHelper.Agents.Codex.Tests;

[CollectionDefinition("Process environment", DisableParallelization = true)]
public sealed class ProcessEnvironmentCollection;

[Collection("Process environment")]
public sealed class ExecutableLookupTests : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("paradox-codex-path-").FullName;
    private readonly string? path = Environment.GetEnvironmentVariable("PATH");
    private readonly string? home = Environment.GetEnvironmentVariable("CODEX_HOME");

    public ExecutableLookupTests()
    {
        Environment.SetEnvironmentVariable("CODEX_HOME", Path.Combine(root, "home"));
        Environment.SetEnvironmentVariable("PATH", string.Join(Path.PathSeparator, "relative", Path.Combine(root, "npm"), Path.Combine(root, "native")));
    }

    [Fact]
    public void NpmShimResolvesToItsNativeExecutableInPathOrder()
    {
        Create("native/codex.exe");
        Create("npm/codex.cmd");
        Assert.Equal(Full("native/codex.exe"), CodexCommands.FindExecutable());
        var (package, target) = System.Runtime.InteropServices.RuntimeInformation.OSArchitecture == System.Runtime.InteropServices.Architecture.Arm64
            ? ("codex-win32-arm64", "aarch64-pc-windows-msvc") : ("codex-win32-x64", "x86_64-pc-windows-msvc");
        var hoisted = $"npm/node_modules/@openai/{package}/vendor/{target}/bin/codex.exe";
        Create(hoisted);
        Assert.Equal(Full(hoisted), CodexCommands.FindExecutable());
        var nested = $"npm/node_modules/@openai/codex/node_modules/@openai/{package}/vendor/{target}/bin/codex.exe";
        Create(nested);
        Assert.Equal(Full(nested), CodexCommands.FindExecutable());
    }

    [Fact]
    public void StandaloneInstallationIsUsedWhenPathHasNoCodex()
    {
        Assert.Contains("not found", Assert.Throws<FileNotFoundException>(CodexCommands.FindExecutable).Message);
        Create("home/packages/standalone/current/bin/codex.exe");
        Assert.Equal(Full("home/packages/standalone/current/bin/codex.exe"), CodexCommands.FindExecutable());
    }

    private string Full(string relative) => Path.GetFullPath(Path.Combine(root, relative));

    private void Create(string relative)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Full(relative))!);
        File.WriteAllText(Full(relative), "");
    }

    public void Dispose()
    {
        Environment.SetEnvironmentVariable("PATH", path);
        Environment.SetEnvironmentVariable("CODEX_HOME", home);
        Directory.Delete(root, recursive: true);
    }
}
