using System.Runtime.CompilerServices;
using ParadoxHelper.Core.Agents;

namespace ParadoxHelper.Agents.Codex;

internal sealed class CodexSession(AppServerClient client, string threadId) : IAgentSession
{
    private static readonly TimeSpan InterruptTimeout = TimeSpan.FromSeconds(3);
    private readonly SemaphoreSlim turn = new(1, 1);
    private readonly Lazy<Task> dispose = new(() => client.DisposeAsync().AsTask());

    internal int ProcessId => client.ProcessId;

    public async IAsyncEnumerable<AgentEvent> SendAsync(string message, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        if (!await turn.WaitAsync(0, cancellationToken)) throw new InvalidOperationException("A Codex turn is already in progress.");
        string? turnId = null;
        var completed = false;
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            turnId = await StartTurnAsync(message, cancellationToken);
            string? textItem = null;
            while (!completed)
            {
                var (method, parameters) = await client.ReadNotificationAsync(cancellationToken);
                switch (method)
                {
                    case "item/agentMessage/delta" when parameters.GetProperty("turnId").GetString() == turnId:
                        var item = parameters.GetProperty("itemId").GetString();
                        var separator = textItem is null || textItem == item ? "" : "\n\n";
                        textItem = item;
                        yield return new AgentMessageEvent(separator + parameters.GetProperty("delta").GetString());
                        break;
                    case "item/started" when parameters.GetProperty("turnId").GetString() == turnId
                        && parameters.GetProperty("item").GetProperty("type").GetString() == "mcpToolCall":
                        var call = parameters.GetProperty("item");
                        textItem = null;
                        yield return new AgentToolCallEvent(call.GetProperty("tool").GetString()!, call.GetProperty("arguments").GetRawText());
                        break;
                    case "turn/completed" when parameters.GetProperty("turn").GetProperty("id").GetString() == turnId:
                        completed = true;
                        var result = parameters.GetProperty("turn");
                        if (result.GetProperty("status").GetString() is var status and not "completed")
                            throw new InvalidOperationException(result.GetProperty("error") is { ValueKind: System.Text.Json.JsonValueKind.Object } error
                                ? $"Codex could not finish the answer: {error.GetProperty("message").GetString()}"
                                : $"Codex ended the turn with status {status}.");
                        yield return new AgentTurnCompletedEvent();
                        break;
                }
            }
        }
        finally
        {
            if (turnId is not null && !completed && !client.HasFailed) await InterruptAsync(turnId);
            turn.Release();
        }
    }

    /// <summary>A turn with an unknown id cannot be interrupted, so a cancelled start still waits a little for the id.</summary>
    private async Task<string> StartTurnAsync(string message, CancellationToken cancellationToken)
    {
        using var timeout = new CancellationTokenSource();
        await using var registration = cancellationToken.Register(() => timeout.CancelAfter(InterruptTimeout));
        try
        {
            var started = await client.CallAsync("turn/start", new { threadId, input = new[] { new { type = "text", text = message } } }, timeout.Token);
            return started.GetProperty("turn").GetProperty("id").GetString()!;
        }
        catch (OperationCanceledException)
        {
            await client.FailAsync(TurnDidNotStop());
            throw new OperationCanceledException(cancellationToken);
        }
    }

    private static InvalidOperationException TurnDidNotStop() =>
        new($"The Codex session ended: the stopped turn did not finish within {InterruptTimeout.TotalSeconds:0} seconds.");

    /// <summary>Stops the turn and keeps the session. A turn that does not stop ends the session.</summary>
    private async Task InterruptAsync(string turnId)
    {
        using var timeout = new CancellationTokenSource(InterruptTimeout);
        try
        {
            try { await client.CallAsync("turn/interrupt", new { threadId, turnId }, timeout.Token); }
            catch (InvalidOperationException) when (!client.HasFailed) { } // the turn ended first; its completion is already queued
            while (true)
            {
                var (method, parameters) = await client.ReadNotificationAsync(timeout.Token);
                if (method == "turn/completed" && parameters.GetProperty("turn").GetProperty("id").GetString() == turnId) return;
            }
        }
        catch (OperationCanceledException)
        {
            await client.FailAsync(TurnDidNotStop());
        }
        catch (Exception exception) when (client.HasFailed && exception is InvalidOperationException) { } // the next message reports why
    }

    public ValueTask DisposeAsync() => new(dispose.Value);
}
