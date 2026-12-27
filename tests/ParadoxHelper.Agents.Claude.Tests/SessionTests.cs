using System.Diagnostics;
using ParadoxHelper.Core.Agents;

namespace ParadoxHelper.Agents.Claude.Tests;

public sealed class SessionTests : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("paradox-claude-process-tests-").FullName;

    private ClaudeSession Start(string script)
    {
        var scriptPath = Path.Combine(root, Guid.NewGuid() + ".ps1");
        File.WriteAllText(scriptPath, script);
        var temporary = Directory.CreateDirectory(Path.Combine(root, Guid.NewGuid().ToString())).FullName;
        var executable = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "WindowsPowerShell", "v1.0", "powershell.exe");
        return new ClaudeSession(ClaudeCommands.Create(executable, ["-NoProfile", "-NonInteractive", "-File", scriptPath], root), temporary);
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
        Assert.Empty(Directory.GetDirectories(root));
        await Assert.ThrowsAsync<ObjectDisposedException>(async () => await Collect(session, "third"));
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

