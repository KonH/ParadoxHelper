using System.Diagnostics;
using System.Security;

namespace ParadoxHelper.App.Tests;

public sealed class BuildPayloadTests : IDisposable
{
    private readonly string scratch = Path.Combine(Path.GetTempPath(), "ParadoxHelper.PayloadTests", Guid.NewGuid().ToString("N"));
    private static string Repository
    {
        get
        {
            var directory = new DirectoryInfo(AppContext.BaseDirectory);
            while (!File.Exists(Path.Combine(directory.FullName, "ParadoxHelper.slnx"))) directory = directory.Parent!;
            return directory.FullName;
        }
    }

    [Theory]
    [InlineData("PAYLOAD")]
    [InlineData("different-size")]
    public async Task BuildRejectsMcpCollisionBeforeChangingOutput(string content)
    {
        Directory.CreateDirectory(scratch);
        var host = Path.Combine(scratch, "host.dll");
        var payload = Path.Combine(scratch, "payload.dll");
        File.WriteAllText(host, "payload");
        File.WriteAllText(payload, content);
        var output = Path.Combine(scratch, "output");
        Directory.CreateDirectory(output);
        File.Copy(host, Path.Combine(output, "shared.dll"));
        var task = SecurityElement.Escape(Path.Combine(Repository, "src", "ParadoxHelper.App", "ShellPayloadTask.targets"));
        var project = Path.Combine(scratch, "collision.proj");
        File.WriteAllText(project, $"""
            <Project DefaultTargets="Build">
              <Import Project="{task}" />
              <ItemGroup>
                <Host Include="host.dll"><RelativePath>shared.dll</RelativePath></Host>
                <Payload Include="payload.dll"><RelativePath>shared.dll</RelativePath></Payload>
              </ItemGroup>
              <Target Name="Build">
                <CopyShellPayload Files="@(Payload)" HostFiles="@(Host)" DestinationDirectory="output" ManifestDirectory="manifests" />
              </Target>
            </Project>
            """);
        var result = await RunAsync(scratch, "msbuild", project, "-nologo", "-v:quiet");
        Assert.NotEqual(0, result.ExitCode);
        Assert.Contains("MCP payload collision", result.Log);
        Assert.Equal("payload", File.ReadAllText(Path.Combine(output, "shared.dll")));
    }

    [Fact]
    public async Task CopyShellPayloadKeepsHostFrameworkAssemblyWhenMcpCopyDiffers()
    {
        Directory.CreateDirectory(scratch);
        var host = Path.Combine(scratch, "host.dll");
        var payload = Path.Combine(scratch, "payload.dll");
        File.WriteAllText(host, "runtime-pack");
        File.WriteAllText(payload, "nuget");
        var output = Path.Combine(scratch, "output");
        Directory.CreateDirectory(output);
        File.Copy(host, Path.Combine(output, "System.Diagnostics.DiagnosticSource.dll"));
        var task = SecurityElement.Escape(Path.Combine(Repository, "src", "ParadoxHelper.App", "ShellPayloadTask.targets"));
        var project = Path.Combine(scratch, "framework.proj");
        File.WriteAllText(project, $"""
            <Project DefaultTargets="Build">
              <Import Project="{task}" />
              <ItemGroup>
                <Host Include="host.dll"><RelativePath>System.Diagnostics.DiagnosticSource.dll</RelativePath></Host>
                <Payload Include="payload.dll"><RelativePath>System.Diagnostics.DiagnosticSource.dll</RelativePath></Payload>
              </ItemGroup>
              <Target Name="Build">
                <CopyShellPayload Files="@(Payload)" HostFiles="@(Host)" DestinationDirectory="output" ManifestDirectory="manifests" />
              </Target>
            </Project>
            """);
        var result = await RunAsync(scratch, "msbuild", project, "-nologo", "-v:quiet");
        Assert.True(result.ExitCode == 0, result.Log);
        Assert.Equal("runtime-pack", File.ReadAllText(Path.Combine(output, "System.Diagnostics.DiagnosticSource.dll")));
    }

    [Fact]
    public async Task CopyShellPayloadRemovesSeededRidTreeAndKeepsNestedSkills()
    {
        Directory.CreateDirectory(scratch);
        var host = Path.Combine(scratch, "host.dll");
        var guide = Path.Combine(scratch, "GUIDE.md");
        File.WriteAllText(host, "host");
        File.WriteAllText(guide, "skill");
        var output = Path.Combine(scratch, "output");
        Directory.CreateDirectory(Path.Combine(output, "win-x64", "nested"));
        File.WriteAllText(Path.Combine(output, "win-x64", "stale.dll"), "old rid tree");
        Directory.CreateDirectory(Path.Combine(output, "runtimes", "win-x64", "native"));
        File.WriteAllText(Path.Combine(output, "runtimes", "win-x64", "native", "keep.dll"), "runtime");
        var task = SecurityElement.Escape(Path.Combine(Repository, "src", "ParadoxHelper.App", "ShellPayloadTask.targets"));
        var project = Path.Combine(scratch, "payload.proj");
        File.WriteAllText(project, $"""
            <Project DefaultTargets="Build">
              <Import Project="{task}" />
              <ItemGroup>
                <Host Include="host.dll"><RelativePath>ParadoxHelper.dll</RelativePath></Host>
                <Payload Include="GUIDE.md"><RelativePath>skills/shared/eu5-advisor/GUIDE.md</RelativePath></Payload>
              </ItemGroup>
              <Target Name="Build">
                <CopyShellPayload Files="@(Payload)" HostFiles="@(Host)" DestinationDirectory="output" ManifestDirectory="manifests" />
              </Target>
            </Project>
            """);
        var result = await RunAsync(scratch, "msbuild", project, "-nologo", "-v:quiet");
        Assert.True(result.ExitCode == 0, result.Log);
        Assert.False(Directory.Exists(Path.Combine(output, "win-x64")));
        Assert.True(File.Exists(Path.Combine(output, "skills", "shared", "eu5-advisor", "GUIDE.md")));
        Assert.Equal("runtime", File.ReadAllText(Path.Combine(output, "runtimes", "win-x64", "native", "keep.dll")));
    }

    [Fact, Trait("Category", "Integration")]
    public async Task RidThenPlainPublishContainsOnlyCurrentOutputItems()
    {
        Directory.CreateDirectory(scratch);
        var app = Path.Combine(Repository, "src", "ParadoxHelper.App", "ParadoxHelper.App.csproj");
        var reused = Path.Combine(scratch, "reused");
        var rid = await RunAsync(Repository, "publish", app, "-c", "Release", "-r", "win-x64", "--self-contained", "false", "-o", reused, "--nologo", "-v", "quiet");
        Assert.True(rid.ExitCode == 0, rid.Log);
        var sentinelName = "stale-payload-" + Guid.NewGuid().ToString("N") + ".dll";
        var seeded = new List<string>();
        try
        {
            foreach (var project in new[] { "ParadoxHelper.Mcp", "Plugins/ParadoxHelper.Eu5.Ui", "Plugins/ParadoxHelper.Agents.Claude" })
            {
                var bin = Path.Combine(Repository, "src", project, "bin", "Release", "net10.0");
                Directory.CreateDirectory(bin);
                var sentinel = Path.Combine(bin, sentinelName);
                File.WriteAllText(sentinel, "Old renamed dependency must never ship");
                seeded.Add(sentinel);
            }
            Directory.CreateDirectory(Path.Combine(reused, "win-x64", "nested"));
            File.WriteAllText(Path.Combine(reused, "win-x64", "stale.dll"), "stale rid tree");
            var plain = await RunAsync(Repository, "publish", app, "-c", "Release", "--no-self-contained", "-o", reused, "--nologo", "-v", "quiet");
            Assert.True(plain.ExitCode == 0, plain.Log);
            var fresh = Path.Combine(scratch, "fresh");
            var repeated = await RunAsync(Repository, "publish", app, "-c", "Release", "--no-self-contained", "-o", fresh, "--nologo", "-v", "quiet");
            Assert.True(repeated.ExitCode == 0, repeated.Log);
            var currentFiles = FilesUnder(reused);
            var freshFiles = FilesUnder(fresh);
            Assert.Equal(freshFiles, currentFiles);
            Assert.DoesNotContain(currentFiles, path => path.Contains(sentinelName, StringComparison.Ordinal));
            Assert.False(Directory.Exists(Path.Combine(reused, "win-x64")));
            Assert.DoesNotContain(currentFiles, path => new[] { "win-x64/", "plugins/eu5/win-x64/", "plugins/claude/win-x64/" }
                .Any(prefix => path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)));
            foreach (var relative in new[] { "ParadoxHelper.Mcp.exe", "ParadoxHelper.Mcp.deps.json", "plugins/eu5/plugin.json", "plugins/eu5/ParadoxHelper.Eu5.dll", "plugins/eu5/ParadoxHelper.Eu5.Ui.dll", "plugins/claude/plugin.json", "plugins/claude/ParadoxHelper.Agents.Claude.dll", "skills/shared/eu5-advisor/GUIDE.md" })
                Assert.Contains(relative, currentFiles);
            Assert.Contains("skills/shared/eu5-advisor/GUIDE.md", freshFiles);
            Assert.DoesNotContain(currentFiles, path => path.StartsWith("plugins/", StringComparison.OrdinalIgnoreCase) &&
                (Path.GetFileName(path).StartsWith("Avalonia", StringComparison.OrdinalIgnoreCase) ||
                 Path.GetFileName(path).StartsWith("CommunityToolkit.Mvvm", StringComparison.OrdinalIgnoreCase) ||
                 Path.GetFileName(path).StartsWith("MicroCom", StringComparison.OrdinalIgnoreCase) ||
                 Path.GetFileName(path) is "ParadoxHelper.Core.dll" or "ParadoxHelper.Ui.dll" or ".gitkeep" ||
                 path.EndsWith(".pdb", StringComparison.OrdinalIgnoreCase)));
        }
        finally { foreach (var sentinel in seeded) File.Delete(sentinel); }
    }

    private static string[] FilesUnder(string directory) => Directory.GetFiles(directory, "*", SearchOption.AllDirectories)
        .Select(file => Path.GetRelativePath(directory, file).Replace('\\', '/')).Order(StringComparer.Ordinal).ToArray();

    private static async Task<(int ExitCode, string Log)> RunAsync(string workingDirectory, params string[] arguments)
    {
        var start = new ProcessStartInfo("dotnet")
        {
            WorkingDirectory = workingDirectory,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        foreach (var argument in arguments) start.ArgumentList.Add(argument);
        using var process = Process.Start(start)!;
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        try { await process.WaitForExitAsync().WaitAsync(TimeSpan.FromMinutes(2)); }
        catch { if (!process.HasExited) process.Kill(entireProcessTree: true); throw; }
        return (process.ExitCode, await stdout + await stderr);
    }

    public void Dispose()
    {
        if (Directory.Exists(scratch)) Directory.Delete(scratch, recursive: true);
    }
}
