using System.Diagnostics;
using ParadoxHelper.Core.Agents;

namespace ParadoxHelper.Agents.Codex.Tests;

public sealed class SessionTests
{
    [Fact]
    public async Task RecordedTurnMapsToolCallsTextAndCompletion()
    {
        using var codex = new FakeCodex();
        await using var session = await codex.StartAsync();
        var events = await Collect(session, "recorded");
        Assert.Equal([new AgentToolCallEvent("eu5_get_status", "{}"), new AgentToolCallEvent("eu5_get_finances", "{}")], events.OfType<AgentToolCallEvent>());
        Assert.StartsWith("**Yes, based on", Text(events));
        Assert.IsType<AgentTurnCompletedEvent>(events[^1]);
        Assert.Single(events.OfType<AgentTurnCompletedEvent>());
    }

    [Fact]
    public async Task SeparateMessagesOfOneTurnDoNotRunTogether()
    {
        using var codex = new FakeCodex();
        await using var session = await codex.StartAsync();
        Assert.Equal("Checking.\n\nDone.", Text(await Collect(session, "two messages")));
    }

    [Fact]
    public async Task ApprovalRequestIsRefusedAndTheTurnContinues()
    {
        using var codex = new FakeCodex();
        await using var session = await codex.StartAsync();
        Assert.Equal("ParadoxHelper does not allow item/commandExecution/requestApproval.", Text(await Collect(session, "ask permission")));
    }

    [Fact]
    public async Task FailedTurnReportsTheReasonAndKeepsTheSession()
    {
        using var codex = new FakeCodex();
        await using var session = await codex.StartAsync();
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => Collect(session, "usage limit"));
        Assert.Contains("You've hit your usage limit.", exception.Message);
        Assert.NotEmpty(await Collect(session, "recorded"));
    }

    [Fact]
    public async Task CancellationInterruptsTheTurnAndKeepsTheSession()
    {
        using var codex = new FakeCodex();
        await using var session = await codex.StartAsync();
        await CancelAfterFirstEvent(session);
        Assert.NotNull(codex.Request("turn/interrupt")["turnId"]);
        Assert.NotEmpty(await Collect(session, "recorded"));
    }

    [Fact]
    public async Task EarlyBreakInterruptsTheTurnAndKeepsTheSession()
    {
        using var codex = new FakeCodex();
        await using var session = await codex.StartAsync();
        await foreach (var _ in session.SendAsync("hang", CancellationToken.None)) break;
        Assert.NotEmpty(await Collect(session, "recorded"));
    }

    [Fact]
    public async Task TurnThatIgnoresTheInterruptEndsTheSessionAndItsProcesses()
    {
        using var codex = new FakeCodex(new { ignoreInterrupt = true });
        await using var session = await codex.StartAsync();
        using var process = Process.GetProcessById(session.ProcessId);
        using var mcp = codex.McpServer;
        await CancelAfterFirstEvent(session);
        Assert.True(process.HasExited);
        Assert.True(mcp.HasExited);
        var next = await Assert.ThrowsAsync<InvalidOperationException>(() => Collect(session, "recorded"));
        Assert.Contains("did not finish within", next.Message);
    }

    [Fact]
    public async Task StopWorksWhenCodexNeverAcceptsTheTurn()
    {
        using var codex = new FakeCodex();
        await using var session = await codex.StartAsync();
        using var process = Process.GetProcessById(session.ProcessId);
        await AssertStops(session, "no answer");
        Assert.True(process.HasExited);
        Assert.Contains("did not finish within", (await Assert.ThrowsAsync<InvalidOperationException>(() => Collect(session, "recorded"))).Message);
    }

    [Fact]
    public async Task StopWorksWhenCodexNoLongerReadsItsInput()
    {
        using var codex = new FakeCodex(new { stopsReading = true });
        await using var session = await codex.StartAsync();
        await AssertStops(session, new string('x', 1_000_000));
    }

    [Theory]
    [InlineData("crash", "Exit code: 17", "diagnostic evidence")]
    [InlineData("garbage", "Invalid Codex stream", "")]
    public async Task BrokenProcessIsReportedNowAndOnTheNextMessage(string message, string expected, string evidence)
    {
        using var codex = new FakeCodex();
        await using var session = await codex.StartAsync();
        foreach (var text in new[] { message, "recorded" })
        {
            var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => Collect(session, text));
            Assert.Contains(expected, exception.Message);
            Assert.Contains(evidence, exception.Message);
        }
    }

    [Fact]
    public async Task CrashIsReportedAndEndsAChildProcessThatKeepsTheOutputOpen()
    {
        using var codex = new FakeCodex(new { lingeringServer = true });
        await using var session = await codex.StartAsync();
        using var mcp = codex.McpServer;
        Assert.Contains("Exit code: 17", (await Assert.ThrowsAsync<InvalidOperationException>(() => Collect(session, "crash"))).Message);
        Assert.True(mcp.HasExited);
    }

    [Fact]
    public async Task ConcurrentMessageIsRejectedWithoutEndingTheTurn()
    {
        using var codex = new FakeCodex();
        await using var session = await codex.StartAsync();
        await using var first = session.SendAsync("two messages", CancellationToken.None).GetAsyncEnumerator();
        Assert.True(await first.MoveNextAsync());
        Assert.Contains("already in progress", (await Assert.ThrowsAsync<InvalidOperationException>(() => Collect(session, "recorded"))).Message);
        Assert.True(await first.MoveNextAsync());
        Assert.True(await first.MoveNextAsync());
        Assert.IsType<AgentTurnCompletedEvent>(first.Current);
    }

    [Fact]
    public async Task DisposeDuringATurnStopsCodexAndItsMcpServer()
    {
        using var codex = new FakeCodex();
        var session = await codex.StartAsync();
        using var process = Process.GetProcessById(session.ProcessId);
        using var mcp = codex.McpServer;
        await using var turn = session.SendAsync("hang", CancellationToken.None).GetAsyncEnumerator();
        Assert.True(await turn.MoveNextAsync());
        var next = turn.MoveNextAsync().AsTask();
        await session.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(10));
        Assert.True(process.HasExited);
        Assert.True(mcp.HasExited);
        await Assert.ThrowsAsync<ObjectDisposedException>(() => next);
        await Assert.ThrowsAsync<ObjectDisposedException>(() => Collect(session, "recorded"));
        await session.DisposeAsync();
    }

    private static async Task AssertStops(CodexSession session, string message)
    {
        using var cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(300));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
        {
            await foreach (var _ in session.SendAsync(message, cancellation.Token)) { }
        }).WaitAsync(TimeSpan.FromSeconds(10));
    }

    private static async Task CancelAfterFirstEvent(CodexSession session)
    {
        using var cancellation = new CancellationTokenSource();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
        {
            await foreach (var _ in session.SendAsync("hang", cancellation.Token)) await cancellation.CancelAsync();
        });
    }

    private static string Text(IEnumerable<AgentEvent> events) => string.Concat(events.OfType<AgentMessageEvent>().Select(message => message.Text));

    private static async Task<List<AgentEvent>> Collect(CodexSession session, string message)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        List<AgentEvent> events = [];
        await foreach (var item in session.SendAsync(message, timeout.Token)) events.Add(item);
        return events;
    }
}
