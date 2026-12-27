using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using ParadoxHelper.Core.Agents;

namespace ParadoxHelper.Agents.Claude;

public sealed class ClaudeSession : IAgentSession
{
    private readonly Process process;
    private readonly string temporaryDirectory;
    private readonly StringBuilder stderr = new();
    private readonly Task drainError;
    private readonly SemaphoreSlim turn = new(1, 1);
    private readonly CancellationTokenSource lifetime = new();
    private bool disposed;
    private readonly Action<string>? observeLine;

    internal ClaudeSession(ProcessStartInfo startInfo, string temporaryDirectory, Action<string>? observeLine = null)
    {
        this.temporaryDirectory = temporaryDirectory;
        this.observeLine = observeLine;
        process = Process.Start(startInfo) ?? throw new InvalidOperationException("Could not start Claude Code.");
        drainError = DrainErrorAsync();
    }

    private async Task DrainErrorAsync()
    {
        while (await process.StandardError.ReadLineAsync() is { } line)
            lock (stderr) stderr.AppendLine(line);
    }

    private async Task<InvalidOperationException> FailureAsync(string message, Exception? cause = null)
    {
        if (!process.HasExited) process.Kill(entireProcessTree: true);
        await process.WaitForExitAsync();
        await drainError;
        lock (stderr) return new InvalidOperationException($"{message}\nExit code: {process.ExitCode}\nStderr: {stderr}", cause);
    }

    private async Task WriteAsync(string message, CancellationToken cancellationToken)
    {
        try
        {
            await process.StandardInput.WriteLineAsync(JsonSerializer.Serialize(new
            {
                type = "user", message = new { role = "user", content = message }
            }).AsMemory(), cancellationToken);
            await process.StandardInput.FlushAsync(cancellationToken);
        }
        catch (IOException ex) { throw await FailureAsync("Could not send message to Claude.", ex); }
    }

    private async Task<IReadOnlyList<AgentEvent>> ReadAsync(ClaudeStreamParser parser, CancellationToken cancellationToken)
    {
        var line = await process.StandardOutput.ReadLineAsync(cancellationToken);
        if (line is null) throw await FailureAsync("Claude exited unexpectedly.");
        observeLine?.Invoke(line);
        try { return parser.Parse(line); }
        catch (Exception ex) when (ex is JsonException or InvalidDataException or KeyNotFoundException or InvalidOperationException)
        {
            throw await FailureAsync($"Invalid Claude stream: {ex.Message}", ex);
        }
    }

    public async IAsyncEnumerable<AgentEvent> SendAsync(string message, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (!await turn.WaitAsync(0, cancellationToken)) throw new InvalidOperationException("A Claude turn is already in progress.");
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, lifetime.Token);
        var completed = false;
        try
        {
            await WriteAsync(message, linked.Token);
            var parser = new ClaudeStreamParser();
            while (!completed)
            {
                foreach (var evt in await ReadAsync(parser, linked.Token))
                {
                    if (evt is AgentTurnCompletedEvent) completed = true;
                    yield return evt;
                }
            }
        }
        finally
        {
            // An interrupted turn cannot safely share its unread output with a later turn.
            if (!completed && !process.HasExited) process.Kill(entireProcessTree: true);
            turn.Release();
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (disposed) return;
        disposed = true;
        await lifetime.CancelAsync();
        await turn.WaitAsync();
        try
        {
            if (!process.HasExited) process.Kill(entireProcessTree: true);
            await process.WaitForExitAsync();
            await drainError;
            process.Dispose();
            Directory.Delete(temporaryDirectory, recursive: true);
        }
        finally { turn.Release(); }
    }
}

