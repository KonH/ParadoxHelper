using System.ComponentModel;
using System.Diagnostics;
using System.Security;
using System.Text.Json;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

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
    [InlineData(true)]
    [InlineData(false)]
    public async Task PluginMayNotNeedANewerSharedLibraryThanTheAppShips(bool pluginIsNewer)
    {
        Directory.CreateDirectory(Path.Combine(scratch, "host"));
        Directory.CreateDirectory(Path.Combine(scratch, "plugin"));
        var older = typeof(object).Assembly.Location;
        var newer = typeof(JsonSerializer).Assembly.Location;
        Assert.True(FileVersionInfo.GetVersionInfo(newer).FileMajorPart > FileVersionInfo.GetVersionInfo(older).FileMajorPart);
        File.Copy(pluginIsNewer ? older : newer, Path.Combine(scratch, "host", "Shared.dll"));
        File.Copy(pluginIsNewer ? newer : older, Path.Combine(scratch, "plugin", "Shared.dll"));
        var task = SecurityElement.Escape(Path.Combine(Repository, "src", "ParadoxHelper.App", "ShellPayloadTask.targets"));
        var project = Path.Combine(scratch, "plugin.proj");
        File.WriteAllText(project, $"""
            <Project DefaultTargets="Build">
              <Import Project="{task}" />
              <ItemGroup>
                <Host Include="host/Shared.dll"><RelativePath>Shared.dll</RelativePath></Host>
                <Payload Include="plugin/Shared.dll"><RelativePath>plugins/eu5/Shared.dll</RelativePath></Payload>
              </ItemGroup>
              <Target Name="Build">
                <CopyShellPayload Files="@(Payload)" HostFiles="@(Host)" DestinationDirectory="output" ManifestDirectory="manifests" />
              </Target>
            </Project>
            """);
        var result = await RunAsync(scratch, "dotnet", "msbuild", project, "-nologo", "-v:quiet");
        Assert.Equal(pluginIsNewer, result.ExitCode != 0);
        Assert.Equal(pluginIsNewer, result.Log.Contains("newer than the App copy", StringComparison.Ordinal));
        Assert.False(File.Exists(Path.Combine(scratch, "output", "plugins", "eu5", "Shared.dll")));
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
        var result = await RunAsync(scratch, "dotnet", "msbuild", project, "-nologo", "-v:quiet");
        Assert.True(result.ExitCode == 0, result.Log);
        Assert.False(Directory.Exists(Path.Combine(output, "win-x64")));
        Assert.True(File.Exists(Path.Combine(output, "skills", "shared", "eu5-advisor", "GUIDE.md")));
        Assert.Equal("runtime", File.ReadAllText(Path.Combine(output, "runtimes", "win-x64", "native", "keep.dll")));
    }

    [Fact, Trait("Category", "Integration")]
    public async Task ReleaseExeRunsAloneWithoutInstalledDotnet()
    {
        Directory.CreateDirectory(scratch);
        var app = Path.Combine(scratch, "Paradox Helper");
        Directory.CreateDirectory(app);
        var executable = Path.Combine(app, "ParadoxHelper.exe");
        var sentinelName = "stale-payload-" + Guid.NewGuid().ToString("N") + ".dll";
        File.Copy(await ReleasedExecutable(sentinelName), executable);

        var environment = EnvironmentWithoutInstalledTools();
        var data = environment["PARADOX_HELPER_DATA_DIR"]!;
        var extraction = Path.Combine(scratch, "extraction");
        environment["DOTNET_BUNDLE_EXTRACT_BASE_DIR"] = extraction;
        var userPlugin = InstallUserPlugin(data);
        // Left by an older version: the first start has to replace it.
        var sdk = Directory.CreateDirectory(Path.Combine(data, "sdk")).FullName;
        File.WriteAllText(Path.Combine(sdk, "ParadoxHelper.Core.dll"), "old");

        // The first start extracts the exe and writes the assemblies that extensions are built against.
        await RunAppUntilWindow(executable, environment, _ => File.Exists(Path.Combine(sdk, "ParadoxHelper.Eu5.dll")) && File.Exists(Path.Combine(sdk, "ParadoxHelper.Ui.dll")));
        Assert.Equal(["ParadoxHelper.Core.dll", "ParadoxHelper.Eu5.dll", "ParadoxHelper.Ui.dll"], FilesUnder(sdk));
        var extension = await BuildSampleExtension(sdk, data);
        var logs = Path.Combine(data, "logs");
        var logsBeforeServer = FilesUnder(logs);
        await AssertMcpServerReadsReferenceSave(executable, environment);
        Assert.Equal(logsBeforeServer, FilesUnder(logs));

        var extracted = Assert.Single(Directory.GetDirectories(Path.Combine(extraction, "ParadoxHelper")));
        var expected = new[] { "plugins/eu5/ParadoxHelper.Eu5.Ui.dll", "plugins/claude/ParadoxHelper.Agents.Claude.dll", "plugins/codex/ParadoxHelper.Agents.Codex.dll" }
            .Select(path => Path.GetFullPath(path, extracted)).Append(extension).Append(userPlugin).ToArray();
        var installed = Path.GetFullPath(Path.Combine(System.Runtime.InteropServices.RuntimeEnvironment.GetRuntimeDirectory(), "..", "..", ".."))
            + Path.DirectorySeparatorChar;
        await RunAppUntilWindow(executable, environment, modules =>
        {
            Assert.DoesNotContain(modules, path => path.StartsWith(installed, StringComparison.OrdinalIgnoreCase));
            return expected.All(modules.Contains);
        });
        var log = ReadLog(Path.Combine(logs, "paradoxhelper.log"));
        Assert.Contains("Extension 'eu5-war-chest' attached to 'eu5'.", log);
        Assert.DoesNotContain("Plugin problem", log);

        var files = FilesUnder(extracted);
        foreach (var relative in new[] { "plugins/eu5/plugin.json", "plugins/eu5/rakaly/rakaly.exe", "plugins/claude/plugin.json", "plugins/codex/plugin.json", "skills/shared/eu5-advisor/GUIDE.md", "skills/agents/claude/eu5-advisor/SKILL.md", "skills/agents/codex/eu5-advisor/SKILL.md" })
            Assert.Contains(relative, files);
        Assert.DoesNotContain(files, path => path.EndsWith(".pdb", StringComparison.OrdinalIgnoreCase)
            || path.Contains(sentinelName, StringComparison.Ordinal)
            || path.StartsWith("ParadoxHelper.Mcp.", StringComparison.Ordinal) && !path.EndsWith(".dll", StringComparison.Ordinal));
        Assert.DoesNotContain(files.Where(path => path.StartsWith("plugins/", StringComparison.Ordinal)).Select(path => Path.GetFileName(path)),
            name => name.StartsWith("Avalonia", StringComparison.OrdinalIgnoreCase) || name.StartsWith("MicroCom", StringComparison.OrdinalIgnoreCase)
                || name.StartsWith("CommunityToolkit.Mvvm", StringComparison.OrdinalIgnoreCase)
                || name is "ParadoxHelper.Core.dll" or "ParadoxHelper.Ui.dll" or ".gitkeep");

        // What temp cleanup removes comes back with the next start of the registered command.
        Directory.Delete(Path.Combine(extracted, "plugins"), recursive: true);
        await AssertMcpServerReadsReferenceSave(executable, environment);
        Directory.Delete(extraction, recursive: true);
        await AssertMcpServerReadsReferenceSave(executable, environment);
        Assert.Equal(["ParadoxHelper.exe"], FilesUnder(app));
    }

    /// <summary>The exe the release workflow uploads, or one published here from a tree with stale build output.</summary>
    private async Task<string> ReleasedExecutable(string sentinelName)
    {
        var released = Environment.GetEnvironmentVariable("PARADOX_HELPER_RELEASE_EXE");
        if (!string.IsNullOrEmpty(released)) return released;

        var seeded = new List<string>();
        try
        {
            foreach (var project in new[] { "ParadoxHelper.Mcp", "Plugins/ParadoxHelper.Eu5.Ui", "Plugins/ParadoxHelper.Agents.Claude", "Plugins/ParadoxHelper.Agents.Codex" })
            {
                var bin = Directory.CreateDirectory(Path.Combine(Repository, "src", project, "bin", "Release", "net10.0")).FullName;
                var sentinel = Path.Combine(bin, sentinelName);
                File.WriteAllText(sentinel, "Old renamed dependency must never ship");
                seeded.Add(sentinel);
            }
            var artifacts = Path.Combine(scratch, "artifacts");
            var publish = await RunAsync(Repository, "powershell", "-NoProfile", "-ExecutionPolicy", "Bypass",
                "-File", Path.Combine(Repository, "tools", "publish.ps1"), "-ArtifactsDir", artifacts);
            Assert.True(publish.ExitCode == 0, publish.Log);
            var output = Path.Combine(artifacts, "win-x64");
            Assert.Equal(["ParadoxHelper.exe"], FilesUnder(output));
            return Path.Combine(output, "ParadoxHelper.exe");
        }
        finally { foreach (var sentinel in seeded) File.Delete(sentinel); }
    }

    /// <summary>A plugin of the user with a game, its UI and an agent.</summary>
    private static string InstallUserPlugin(string data)
    {
        var plugin = Directory.CreateDirectory(Path.Combine(data, "plugins", "user-plugin")).FullName;
        foreach (var file in Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Shell")))
            File.Copy(file, Path.Combine(plugin, Path.GetFileName(file)));
        File.WriteAllText(Path.Combine(plugin, "plugin.json"),
            JsonSerializer.Serialize(new { id = "user-plugin", coreAssemblies = new[] { "AppPlugin.dll" }, uiAssemblies = Array.Empty<string>() }));
        return Path.Combine(plugin, "AppPlugin.dll");
    }

    // Windows may still release the writer handle of the killed App, so the reader must share writing.
    private static string ReadLog(string path)
    {
        using var reader = new StreamReader(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));
        return reader.ReadToEnd();
    }

    /// <summary>Builds a copy of the sample outside the repository against what the released app wrote, as a user does.</summary>
    private async Task<string> BuildSampleExtension(string sdk, string data)
    {
        var source = Path.Combine(Repository, "samples", "Eu5WarChest");
        var copy = Path.Combine(scratch, "sample");
        Directory.CreateDirectory(copy);
        foreach (var file in Directory.GetFiles(source))
            File.Copy(file, Path.Combine(copy, Path.GetFileName(file)));
        var plugin = Path.Combine(data, "plugins", "eu5-war-chest");
        var build = await RunAsync(copy, "dotnet", "build", Path.Combine(copy, "Eu5WarChest.csproj"), "-c", "Release",
            $"-p:ParadoxHelperSdk={sdk}", "-o", plugin, "--nologo", "-v", "quiet");
        Assert.True(build.ExitCode == 0, build.Log);
        Assert.DoesNotContain("warning ", build.Log);
        Assert.DoesNotContain(FilesUnder(plugin), path => path.StartsWith("ParadoxHelper.", StringComparison.Ordinal));
        return Path.Combine(plugin, "Eu5WarChest.dll");
    }

    private Dictionary<string, string?> EnvironmentWithoutInstalledTools()
    {
        var emptyDotnet = Path.Combine(scratch, "empty-dotnet");
        var game = Path.Combine(scratch, "eu5");
        foreach (var directory in new[] { emptyDotnet, Path.Combine(game, "save games"), Path.Combine(game, "logs") })
            Directory.CreateDirectory(directory);
        var save = Path.Combine(Repository, "tests", "ParadoxHelper.Eu5.Tests", "Saves", "Fixtures", "reference.eu5");
        Assert.True(new FileInfo(save).Length > 1024, "Reference save is a Git LFS pointer. Run 'git lfs pull'.");
        File.Copy(save, Path.Combine(game, "save games", "reference.eu5"));
        // Diagnostics looks for the agents on PATH first; empty files there keep it away from installed ones.
        var noAgents = Path.Combine(scratch, "no-agents");
        Directory.CreateDirectory(noAgents);
        File.WriteAllBytes(Path.Combine(noAgents, "claude.exe"), []);
        File.WriteAllBytes(Path.Combine(noAgents, "codex.exe"), []);
        // The App and the MCP server must not find the EU5 install of this machine.
        var data = Directory.CreateDirectory(Path.Combine(scratch, "data")).FullName;
        File.WriteAllText(Path.Combine(data, "settings.json"),
            JsonSerializer.Serialize(new { pluginSettings = new { eu5 = new { installPath = Path.Combine(scratch, "nothing") } } }));
        var system = Environment.GetFolderPath(Environment.SpecialFolder.System);
        return new()
        {
            ["DOTNET_ROOT"] = emptyDotnet,
            ["DOTNET_ROOT_X64"] = emptyDotnet,
            ["PATH"] = $"{noAgents};{system};{Path.GetDirectoryName(system)}",
            ["PARADOX_HELPER_DATA_DIR"] = data,
            ["PARADOX_HELPER_EU5_DIR"] = game
        };
    }

    private static async Task AssertMcpServerReadsReferenceSave(string executable, Dictionary<string, string?> environment)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(1));
        var errors = new System.Collections.Concurrent.ConcurrentQueue<string>();
        try
        {
            await using var client = await McpClient.CreateAsync(new StdioClientTransport(new StdioClientTransportOptions
            {
                Command = executable,
                Arguments = ["mcp"],
                EnvironmentVariables = environment,
                StandardErrorLines = errors.Enqueue
            }), cancellationToken: timeout.Token);
            Assert.Contains(await client.ListToolsAsync(cancellationToken: timeout.Token), tool => tool.Name == "eu5_get_country_overview");
            var result = await client.CallToolAsync("eu5_get_country_overview", cancellationToken: timeout.Token);
            var text = string.Concat(result.Content.OfType<TextContentBlock>().Select(block => block.Text));
            Assert.False(result.IsError == true, text);
            using var overview = JsonDocument.Parse(text);
            Assert.Equal("MOR", overview.RootElement.GetProperty("data").GetProperty("player").GetProperty("tag").GetString());
            var server = await client.CallToolAsync("get_server_status", cancellationToken: timeout.Token);
            using var status = JsonDocument.Parse(string.Concat(server.Content.OfType<TextContentBlock>().Select(block => block.Text)));
            Assert.Equal(0, status.RootElement.GetProperty("failedPlugins").GetArrayLength());
            Assert.Contains(status.RootElement.GetProperty("loadedPlugins").EnumerateArray(),
                plugin => plugin.GetProperty("id").GetString() == "eu5-war-chest");
            Assert.Contains(status.RootElement.GetProperty("loadedPlugins").EnumerateArray(),
                plugin => plugin.GetProperty("id").GetString() == "user-plugin");
        }
        catch (Exception exception) when (exception is not Xunit.Sdk.XunitException)
        {
            Assert.Fail($"{exception.Message}{Environment.NewLine}{string.Join(Environment.NewLine, errors)}");
        }
    }

    private static async Task RunAppUntilWindow(string executable, Dictionary<string, string?> environment, Func<HashSet<string>, bool> ready)
    {
        var start = new ProcessStartInfo(executable) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(executable) };
        foreach (var (name, value) in environment) start.Environment[name] = value;
        using var process = Process.Start(start)!;
        try
        {
            var deadline = DateTime.UtcNow.AddSeconds(90);
            while (true)
            {
                Assert.False(process.HasExited, "ParadoxHelper.exe exited during startup.");
                process.Refresh();
                if (process.MainWindowHandle != 0)
                {
                    try
                    {
                        var modules = process.Modules.Cast<ProcessModule>().Select(module => module.FileName).ToHashSet(StringComparer.OrdinalIgnoreCase);
                        if (ready(modules)) return;
                    }
                    // Windows fails the enumeration while the process is still loading modules.
                    catch (Win32Exception) when (DateTime.UtcNow < deadline) { }
                }
                Assert.True(DateTime.UtcNow < deadline, "No window, or the app did not finish starting.");
                await Task.Delay(200);
            }
        }
        finally
        {
            if (!process.HasExited) process.Kill(entireProcessTree: true);
            await process.WaitForExitAsync();
        }
    }

    private static string[] FilesUnder(string directory) => Directory.GetFiles(directory, "*", SearchOption.AllDirectories)
        .Select(file => Path.GetRelativePath(directory, file).Replace('\\', '/')).Order(StringComparer.Ordinal).ToArray();

    private static async Task<(int ExitCode, string Log)> RunAsync(string workingDirectory, string command, params string[] arguments)
    {
        var start = new ProcessStartInfo(command)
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
        try { await process.WaitForExitAsync().WaitAsync(TimeSpan.FromMinutes(5)); }
        catch { if (!process.HasExited) process.Kill(entireProcessTree: true); throw; }
        return (process.ExitCode, await stdout + await stderr);
    }

    public void Dispose()
    {
        if (!Directory.Exists(scratch)) return;
        // Windows can hold a killed process's files for a moment after reporting its exit.
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (true)
        {
            try
            {
                Directory.Delete(scratch, recursive: true);
                return;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException && DateTime.UtcNow < deadline)
            {
                Thread.Sleep(50);
            }
        }
    }
}
