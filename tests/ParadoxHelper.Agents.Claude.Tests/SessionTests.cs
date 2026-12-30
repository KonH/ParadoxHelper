using System.Diagnostics;
using System.Text;
using ParadoxHelper.Core.Agents;

namespace ParadoxHelper.Agents.Claude.Tests;

public sealed class SessionTests : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("paradox-claude-process-tests-").FullName;

    private ClaudeSession Start(string script)
    {
        var scriptPath = Path.Combine(root, Guid.NewGuid() + ".ps1");
        File.WriteAllText(scriptPath, "[Console]::InputEncoding = New-Object System.Text.UTF8Encoding($false)\n[Console]::OutputEncoding = New-Object System.Text.UTF8Encoding($false)\n" + script, new UTF8Encoding(true));
        var temporary = Directory.CreateDirectory(Path.Combine(root, Guid.NewGuid().ToString())).FullName;
        var executable = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "WindowsPowerShell", "v1.0", "powershell.exe");
        return new ClaudeSession(AgentProcess.CreateStartInfo(executable, ["-NoProfile", "-NonInteractive", "-File", scriptPath], root), temporary);
    }

    [Theory]
    [InlineData("'not json'", "Invalid Claude stream")]
    [InlineData("'{\"type\":\"result\",\"subtype\":\"error_during_execution\",\"is_error\":true}'", "error result")]
    [InlineData("exit 17", "exited unexpectedly")]
    public async Task FailuresIncludeStderr(string output, string expected)
    {
        await using var session = Start("[Console]::In.ReadLine() | Out-Null\n[Console]::Error.WriteLine('diagnostic evidence')\n" + output);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(async () =>
        {
            await foreach (var _ in session.SendAsync("hello", timeout.Token)) { }
        });
        Assert.Contains(expected, exception.Message);
        Assert.Contains("diagnostic evidence", exception.Message);
        if (output == "exit 17") Assert.Contains("Exit code: 17", exception.Message);
        var next = await Assert.ThrowsAsync<InvalidOperationException>(async () => await Collect(session, "next"));
        Assert.Contains("Claude session ended", next.Message);
        Assert.Contains(expected, next.Message);
        Assert.Same(exception, next.InnerException);
    }

    [Fact]
    public async Task TurnsShareOneProcessAndDisposeStopsIt()
    {
        var session = Start("""
            $first = [Console]::In.ReadLine() | ConvertFrom-Json
            '{"type":"assistant","message":{"content":[{"type":"text","text":"first"}]}}'
            '{"type":"result","subtype":"success","is_error":false}'
            $second = [Console]::In.ReadLine() | ConvertFrom-Json
            @{type='assistant';message=@{content=@(@{type='text';text=($first.message.content + '/' + $second.message.content)})}} | ConvertTo-Json -Depth 5 -Compress
            '{"type":"result","subtype":"success","is_error":false}'
            [Console]::In.ReadLine() | Out-Null
            """);
        using var child = Process.GetProcessById(session.ProcessId);
        try
        {
            var first = await Collect(session, "one");
            var second = await Collect(session, "two");
            Assert.Equal(new AgentMessageEvent("first"), first[0]);
            Assert.Equal(new AgentMessageEvent("one/two"), second[0]);
            Assert.IsType<AgentTurnCompletedEvent>(first[^1]);
            Assert.IsType<AgentTurnCompletedEvent>(second[^1]);
        }
        finally { await session.DisposeAsync(); }
        Assert.True(child.HasExited);
        Assert.Empty(Directory.GetDirectories(root));
        await Assert.ThrowsAsync<ObjectDisposedException>(async () => await Collect(session, "third"));
    }

    [Fact]
    public async Task DisposeKillsGrandchildStartedLikeAnMcpServer()
    {
        var (session, pidFile, lockFile) = StartWithLockedGrandchild();
        using var parent = Process.GetProcessById(session.ProcessId);
        try
        {
            await Collect(session, "hello");
            using var grandchild = Process.GetProcessById(int.Parse(File.ReadAllText(pidFile).Trim()));
            await session.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(10));
            Assert.True(parent.HasExited);
            Assert.True(grandchild.HasExited);
            File.Delete(lockFile);
        }
        finally { if (!parent.HasExited) await session.DisposeAsync(); }
    }

    [Fact]
    public async Task CancelKillsGrandchildStartedLikeAnMcpServer()
    {
        var (session, pidFile, lockFile) = StartWithLockedGrandchild(hangAfterStart: true);
        using var grandchild = Process.GetProcessById(int.Parse(File.ReadAllText(pidFile).Trim()));
        await using var _ = session;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(2));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
        {
            await foreach (var unused in session.SendAsync("hello", timeout.Token)) { }
        });
        Assert.True(grandchild.HasExited);
        File.Delete(lockFile);
    }

    [Fact]
    public async Task CancellationStopsUnresponsiveProcess()
    {
        await using var session = Start("[Console]::In.ReadLine() | Out-Null\nStart-Sleep -Seconds 120");
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(2));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
        {
            await foreach (var _ in session.SendAsync("hello", timeout.Token)) { }
        });
        var next = await Assert.ThrowsAsync<InvalidOperationException>(async () => await Collect(session, "next"));
        Assert.IsAssignableFrom<OperationCanceledException>(next.InnerException);
    }

    [Fact]
    public async Task ContinuingEnumerationAfterDisposeThrows()
    {
        await using var session = Start("""
            [Console]::In.ReadLine() | Out-Null
            '{"type":"assistant","message":{"content":[{"type":"text","text":"ready"}]}}'
            Start-Sleep -Seconds 120
            """);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        await using var enumerator = session.SendAsync("hello", timeout.Token).GetAsyncEnumerator();
        Assert.True(await enumerator.MoveNextAsync());
        await session.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(3));
        await Assert.ThrowsAsync<ObjectDisposedException>(async () => await enumerator.MoveNextAsync());
    }

    [Fact]
    public async Task DisposeFromLoopBodyDoesNotWaitForEnumerator()
    {
        await using var session = Start("""
            [Console]::In.ReadLine() | Out-Null
            '{"type":"assistant","message":{"content":[{"type":"text","text":"ready"}]}}'
            Start-Sleep -Seconds 120
            """);
        using var child = Process.GetProcessById(session.ProcessId);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        await foreach (var _ in session.SendAsync("hello", timeout.Token))
        {
            await session.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(3));
            break;
        }
        Assert.True(child.HasExited);
        Assert.Empty(Directory.GetDirectories(root));
    }

    [Fact]
    public async Task EarlyBreakStopsProcessAndRetainsCause()
    {
        await using var session = Start("""
            [Console]::In.ReadLine() | Out-Null
            '{"type":"assistant","message":{"content":[{"type":"text","text":"ready"}]}}'
            Start-Sleep -Seconds 120
            """);
        using var child = Process.GetProcessById(session.ProcessId);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        await foreach (var _ in session.SendAsync("hello", timeout.Token)) break;
        Assert.True(child.HasExited);
        var next = await Assert.ThrowsAsync<InvalidOperationException>(async () => await Collect(session, "next"));
        Assert.Contains("ended before completion", next.Message);
    }

    [Fact]
    public async Task ConcurrentSendIsRejectedWithoutFaultingCurrentTurn()
    {
        await using var session = Start("""
            [Console]::In.ReadLine() | Out-Null
            '{"type":"assistant","message":{"content":[{"type":"text","text":"ready"}]}}'
            '{"type":"result","subtype":"success","is_error":false}'
            [Console]::In.ReadLine() | Out-Null
            """);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        await using var first = session.SendAsync("first", timeout.Token).GetAsyncEnumerator();
        Assert.True(await first.MoveNextAsync());
        var second = await Assert.ThrowsAsync<InvalidOperationException>(async () => await Collect(session, "second"));
        Assert.Contains("already in progress", second.Message);
        Assert.True(await first.MoveNextAsync());
        Assert.IsType<AgentTurnCompletedEvent>(first.Current);
        Assert.False(await first.MoveNextAsync());
    }

    [Fact]
    public async Task PipesRoundTripNonAsciiWithExplicitUtf8()
    {
        var script = Path.Combine(root, "unicode.ps1");
        File.WriteAllText(script, """
            [Console]::InputEncoding = New-Object System.Text.UTF8Encoding($false)
            [Console]::OutputEncoding = New-Object System.Text.UTF8Encoding($false)
            $value = [Console]::In.ReadLine()
            [Console]::Out.WriteLine($value)
            [Console]::Error.WriteLine($value)
            """);
        var executable = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "WindowsPowerShell", "v1.0", "powershell.exe");
        var info = AgentProcess.CreateStartInfo(executable, ["-NoProfile", "-NonInteractive", "-File", script]);
        foreach (var encoding in new[] { info.StandardInputEncoding, info.StandardOutputEncoding, info.StandardErrorEncoding })
        {
            Assert.Equal(Encoding.UTF8.CodePage, encoding!.CodePage);
            Assert.Empty(encoding.GetPreamble());
        }
        using var child = Process.Start(info)!;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        const string text = "Živela Srbija — 日本語 — Привет";
        await child.StandardInput.WriteLineAsync(text);
        child.StandardInput.Close();
        var stdout = child.StandardOutput.ReadToEndAsync(timeout.Token);
        var stderr = child.StandardError.ReadToEndAsync(timeout.Token);
        await child.WaitForExitAsync(timeout.Token);
        Assert.Equal(0, child.ExitCode);
        Assert.Equal(text, (await stdout).Trim());
        Assert.Equal(text, (await stderr).Trim());
    }

    private (ClaudeSession Session, string PidFile, string LockFile) StartWithLockedGrandchild(bool hangAfterStart = false)
    {
        var lockFile = Path.Combine(root, Guid.NewGuid() + ".lock");
        var pidFile = Path.Combine(root, Guid.NewGuid() + ".pid");
        var childScript = Path.Combine(root, Guid.NewGuid() + "-mcp-child.ps1");
        File.WriteAllText(childScript, $"""
            $fs = [System.IO.File]::Open('{lockFile.Replace("'", "''")}', 'OpenOrCreate', 'ReadWrite', 'None')
            [System.IO.File]::WriteAllText('{pidFile.Replace("'", "''")}', "$PID")
            Start-Sleep -Seconds 120
            $fs.Dispose()
            """, new UTF8Encoding(true));
        var powershell = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "WindowsPowerShell", "v1.0", "powershell.exe");
        var launch = Path.Combine(root, Guid.NewGuid() + "-launch.cmd");
        File.WriteAllText(launch, $"""
            @echo off
            "{powershell}" -NoProfile -NonInteractive -File "{childScript}"
            """);
        var cmd = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "cmd.exe");
        var rest = hangAfterStart
            ? "Start-Sleep -Seconds 120"
            : """
            '{"type":"assistant","message":{"content":[{"type":"text","text":"ready"}]}}'
            '{"type":"result","subtype":"success","is_error":false}'
            [Console]::In.ReadLine() | Out-Null
            """;
        var session = Start($"""
            $psi = New-Object System.Diagnostics.ProcessStartInfo
            $psi.FileName = '{cmd.Replace("'", "''")}'
            $psi.Arguments = '/c "{launch.Replace("'", "''")}"'
            $psi.UseShellExecute = $false
            $psi.CreateNoWindow = $true
            [void][System.Diagnostics.Process]::Start($psi)
            [Console]::In.ReadLine() | Out-Null
            {rest}
            """);
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (true)
        {
            try
            {
                if (File.Exists(pidFile) && int.TryParse(File.ReadAllText(pidFile).Trim(), out _))
                    return (session, pidFile, lockFile);
            }
            catch (IOException) { }
            if (DateTime.UtcNow > deadline) throw new TimeoutException("MCP child pid file was not created.");
            Thread.Sleep(50);
        }
    }

    private static async Task<List<AgentEvent>> Collect(IAgentSession session, string message)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        List<AgentEvent> events = [];
        await foreach (var evt in session.SendAsync(message, timeout.Token)) events.Add(evt);
        return events;
    }

    public void Dispose() => Directory.Delete(root, true);
}

