using System.Diagnostics;
using System.IO.Compression;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using Xunit.Abstractions;

namespace ParadoxHelper.Mcp.Tests;

/// <summary>The agent configs committed to the repository, run against a copy of the sources.</summary>
public sealed class RepositoryConfigTests(ITestOutputHelper output)
{
    [Fact, Trait("Category", "Integration")]
    public async Task CommittedConfigStartsTheServerFromAFreshCopy()
    {
        var root = Path.Combine(Path.GetTempPath(), "ParadoxHelper.RepoMcpTests", Guid.NewGuid().ToString("N"));
        try
        {
            var repository = CopyRepository(root);
            var data = Path.Combine(root, "data");
            var saves = Path.Combine(root, "eu5", "save games");
            Directory.CreateDirectory(data);
            Directory.CreateDirectory(saves);
            File.WriteAllText(Path.Combine(data, "settings.json"),
                JsonSerializer.Serialize(new { pluginSettings = new { eu5 = new { installPath = Path.Combine(root, "nothing") } } }));
            File.Copy(Path.Combine(AppContext.BaseDirectory, "Eu5Fixtures", "Saves", "reference.eu5"), Path.Combine(saves, "reference.eu5"));
            var userPlugin = Path.Combine(data, "plugins", "test-game");
            Directory.CreateDirectory(userPlugin);
            foreach (var file in Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "Payload", "Game")))
                File.Copy(file, Path.Combine(userPlugin, Path.GetFileName(file)));
            File.WriteAllText(Path.Combine(userPlugin, "plugin.json"), "{\"id\":\"test-game\",\"coreAssemblies\":[\"GamePlugin.dll\"],\"uiAssemblies\":[]}");
            var (command, arguments) = ReadServerConfig(repository);
            var environment = new Dictionary<string, string?>
            {
                ["PARADOX_HELPER_DATA_DIR"] = data, ["PARADOX_HELPER_EU5_DIR"] = Path.Combine(root, "eu5"),
                ["PSModulePath"] = ForeignPowerShellModules(root)
            };
            // A cold start in the test must fit what the committed configs give the agents.
            var startup = ReadStartupTimeout(repository);
            using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(10));
            Task<McpClient> Start() => McpClient.CreateAsync(new StdioClientTransport(new StdioClientTransportOptions
            {
                Command = command, Arguments = arguments, WorkingDirectory = repository,
                EnvironmentVariables = environment, StandardErrorLines = line => output.WriteLine(line)
            }), new() { InitializationTimeout = startup }, cancellationToken: timeout.Token);

            await using var client = await Start();
            var tools = await client.ListToolsAsync(cancellationToken: timeout.Token);
            Assert.Contains(tools, tool => tool.Name == "get_server_status");
            Assert.Contains(tools, tool => tool.Name == "eu5_get_country_overview");
            // The committed configs approve every tool of this server, so a plugin of the user must not get into it.
            var status = await client.CallToolAsync("get_server_status", cancellationToken: timeout.Token);
            using (var json = JsonDocument.Parse(string.Join("", status.Content.OfType<TextContentBlock>().Select(block => block.Text))))
            {
                Assert.Equal(["eu5"], json.RootElement.GetProperty("loadedPlugins").EnumerateArray().Select(plugin => plugin.GetProperty("id").GetString()));
                Assert.Equal(0, json.RootElement.GetProperty("failedPlugins").GetArrayLength());
            }
            var overview = await client.CallToolAsync("eu5_get_country_overview", cancellationToken: timeout.Token);
            var text = string.Join("", overview.Content.OfType<TextContentBlock>().Select(block => block.Text));
            Assert.False(overview.IsError == true, text);
            Assert.Contains("\"MOR\"", text);

            // A running server locks neither the next start after a change nor the normal build.
            File.AppendAllText(Path.Combine(repository, "src", "Plugins", "ParadoxHelper.Eu5", "Eu5Plugin.cs"), "\ninternal static class Changed;\n");
            await using (var second = await Start())
            {
                Assert.Equal(tools.Count, (await second.ListToolsAsync(cancellationToken: timeout.Token)).Count);
                await second.CallToolAsync("eu5_get_country_overview", cancellationToken: timeout.Token);
            }
            // The changed build does not read or overwrite what the other one, like the app's server, cached.
            Assert.Equal(2, Directory.GetFiles(Path.Combine(data, "cache", "eu5"), "*.json").Length);
            Assert.Equal(2, Directory.GetDirectories(Path.Combine(repository, "artifacts", "mcp", "run")).Length);
            var (exitCode, buildOutput, _) = await Run("dotnet",
                ["build", "src/ParadoxHelper.Mcp/ParadoxHelper.Mcp.csproj", "--disable-build-servers", "--nologo"], repository, timeout.Token);
            Assert.True(exitCode == 0, buildOutput);
        }
        finally
        {
            await Delete(root);
        }
    }

    [Fact, Trait("Category", "Integration")]
    public async Task MissingRakalyThatCannotBeFetchedIsReportedOnStderr()
    {
        var root = Path.Combine(Path.GetTempPath(), "ParadoxHelper.RepoMcpTests", Guid.NewGuid().ToString("N"));
        try
        {
            var repository = CopyRepository(root);
            Directory.Delete(Path.Combine(repository, "tools", "rakaly"), true);
            File.WriteAllText(Path.Combine(repository, "tools", "fetch-rakaly.ps1"), "throw 'no network'");
            var (command, arguments) = ReadServerConfig(repository);
            using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(1));

            var (exitCode, stdout, stderr) = await Run(command, arguments, repository, timeout.Token);

            Assert.Equal(1, exitCode);
            Assert.Empty(stdout);
            Assert.Contains("rakaly is missing and tools/fetch-rakaly.ps1 could not get it", stderr);
            Assert.Contains("no network", stderr);
        }
        finally
        {
            await Delete(root);
        }
    }

    [Fact, Trait("Category", "Integration")]
    public async Task FetchRakalyWorksForAProcessStartedFromPowerShell7()
    {
        var root = Path.Combine(Path.GetTempPath(), "ParadoxHelper.RepoMcpTests", Guid.NewGuid().ToString("N"));
        try
        {
            var release = Directory.CreateDirectory(Path.Combine(root, "release")).FullName;
            File.WriteAllText(Path.Combine(release, "rakaly.exe"), "not really rakaly");
            var zip = Path.Combine(root, "rakaly.zip");
            ZipFile.CreateFromDirectory(release, zip);
            var bytes = File.ReadAllBytes(zip);

            // The download is the only thing replaced: the script gets its archive from this machine.
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            var served = Serve(listener, bytes);
            var script = File.ReadAllText(Path.Combine(RepositoryRoot, "tools", "fetch-rakaly.ps1"));
            var url = $"http://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}/rakaly.zip";
            script = Regex.Replace(script, @"(?m)^\$DownloadUrl = .*$", $"$DownloadUrl = '{url}'");
            script = Regex.Replace(script, @"(?m)^\$ExpectedSha256 = .*$", $"$ExpectedSha256 = '{Convert.ToHexString(SHA256.HashData(bytes))}'");
            var tools = Directory.CreateDirectory(Path.Combine(root, "repository", "tools")).FullName;
            File.WriteAllText(Path.Combine(tools, "fetch-rakaly.ps1"), script);
            using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(1));

            var (exitCode, stdout, stderr) = await Run("powershell",
                ["-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-File", Path.Combine(tools, "fetch-rakaly.ps1")],
                root, timeout.Token, new() { ["PSModulePath"] = ForeignPowerShellModules(root) });
            listener.Stop();
            await served;

            Assert.True(exitCode == 0, stdout + stderr);
            Assert.Equal("not really rakaly", File.ReadAllText(Path.Combine(tools, "rakaly", "rakaly.exe")));
        }
        finally
        {
            await Delete(root);
        }
    }

    private static async Task Serve(TcpListener listener, byte[] body)
    {
        try
        {
            using var client = await listener.AcceptTcpClientAsync();
            await using var stream = client.GetStream();
            using var reader = new StreamReader(stream, leaveOpen: true);
            while (!string.IsNullOrEmpty(await reader.ReadLineAsync())) { }
            await stream.WriteAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 200 OK\r\nContent-Length: {body.Length}\r\nConnection: close\r\n\r\n"));
            await stream.WriteAsync(body);
        }
        // The script ended without asking for the file; its own output says why.
        catch (SocketException) { }
    }

    [Fact]
    public void CodexAndClaudeStartTheSameCommand()
    {
        var (command, arguments) = ReadServerConfig(RepositoryRoot);
        var codex = File.ReadAllLines(Path.Combine(RepositoryRoot, ".codex", "config.toml"));

        Assert.Contains($"command = {JsonSerializer.Serialize(command)}", codex);
        Assert.Contains($"args = [{string.Join(", ", arguments.Select(argument => JsonSerializer.Serialize(argument)))}]", codex);
    }

    private static string RepositoryRoot
    {
        get
        {
            var folder = new DirectoryInfo(AppContext.BaseDirectory);
            while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "ParadoxHelper.slnx"))) folder = folder.Parent;
            return folder?.FullName ?? throw new DirectoryNotFoundException("The repository root is not above the test folder.");
        }
    }

    private static (string Command, string[] Arguments) ReadServerConfig(string repository)
    {
        using var config = JsonDocument.Parse(File.ReadAllText(Path.Combine(repository, ".mcp.json")));
        var server = config.RootElement.GetProperty("mcpServers").GetProperty("paradox-helper");
        return (server.GetProperty("command").GetString()!,
            [.. server.GetProperty("args").EnumerateArray().Select(argument => argument.GetString()!)]);
    }

    private static TimeSpan ReadStartupTimeout(string repository)
    {
        using var settings = JsonDocument.Parse(File.ReadAllText(Path.Combine(repository, ".claude", "settings.json")));
        var claude = TimeSpan.FromMilliseconds(int.Parse(settings.RootElement.GetProperty("env").GetProperty("MCP_TIMEOUT").GetString()!));
        var codex = TimeSpan.FromSeconds(int.Parse(File.ReadAllLines(Path.Combine(repository, ".codex", "config.toml"))
            .Single(line => line.StartsWith("startup_timeout_sec = ", StringComparison.Ordinal)).Split('=')[1]));
        return claude < codex ? claude : codex;
    }

    // An agent started from PowerShell 7 hands down its module folders: Windows PowerShell then imports a
    // Microsoft.PowerShell.Utility there, which names Get-FileHash but cannot provide it.
    private static string ForeignPowerShellModules(string root)
    {
        var builtIn = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "WindowsPowerShell", "v1.0", "Modules");
        var modules = Path.Combine(root, "modules");
        var utility = Directory.CreateDirectory(Path.Combine(modules, "Microsoft.PowerShell.Utility")).FullName;
        File.WriteAllText(Path.Combine(utility, "Microsoft.PowerShell.Utility.psd1"), """
            @{
                ModuleVersion = '7.0.0.0'
                GUID = '1da87e53-152b-403e-98dc-74d7b4d63d59'
                PowerShellVersion = '3.0'
                CmdletsToExport = @('Get-FileHash', 'Invoke-WebRequest', 'New-Object', 'Sort-Object', 'Write-Host')
                FunctionsToExport = @()
                NestedModules = 'Microsoft.PowerShell.Commands.Utility.dll'
            }
            """);
        return $"{modules};{builtIn}";
    }

    /// <summary>What a clone has, without any build output, plus rakaly so that the test needs no download.</summary>
    private static string CopyRepository(string root)
    {
        Assert.True(File.Exists(Path.Combine(RepositoryRoot, "tools", "rakaly", "rakaly.exe")), "Bundled rakaly missing. Run tools/fetch-rakaly.ps1.");
        var target = Path.Combine(root, "repository");
        var files = Directory.GetFiles(RepositoryRoot)
            .Concat(new[] { ".claude", ".codex", "skills", "src", "tools" }
                .SelectMany(folder => Directory.GetFiles(Path.Combine(RepositoryRoot, folder), "*", SearchOption.AllDirectories)))
            .Select(file => Path.GetRelativePath(RepositoryRoot, file))
            .Where(file => !file.Split(Path.DirectorySeparatorChar).Any(part => part is "bin" or "obj" or ".git" or "settings.local.json"));
        foreach (var file in files)
        {
            var destination = Path.Combine(target, file);
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            File.Copy(Path.Combine(RepositoryRoot, file), destination);
        }
        return target;
    }

    private static async Task<(int ExitCode, string Output, string Error)> Run(
        string command, string[] arguments, string directory, CancellationToken cancellationToken,
        Dictionary<string, string>? environment = null)
    {
        var start = new ProcessStartInfo(command, arguments)
        {
            WorkingDirectory = directory, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true
        };
        foreach (var (name, value) in environment ?? []) start.Environment[name] = value;
        using var process = Process.Start(start)!;
        process.StandardInput.Close();
        var stdout = process.StandardOutput.ReadToEndAsync(cancellationToken);
        var stderr = process.StandardError.ReadToEndAsync(cancellationToken);
        await process.WaitForExitAsync(cancellationToken);
        return (process.ExitCode, await stdout, await stderr);
    }

    // The launcher and the server release their files shortly after the client closes the pipes.
    private static async Task Delete(string root)
    {
        for (var attempt = 0; Directory.Exists(root); attempt++)
        {
            try { Directory.Delete(root, true); }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException && attempt < 50)
            {
                await Task.Delay(200);
            }
        }
    }
}
