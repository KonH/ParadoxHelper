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
    private readonly Task processExit;
    private readonly SemaphoreSlim turn = new(1, 1);
    private readonly CancellationTokenSource lifetime = new();
    private readonly object processGate = new();
    private readonly Action<string>? observeLine;
    private Exception? failure;
    private volatile bool disposed;
    private bool processDisposed;
    private int? exitCode;
    private Task? disposeTask;

    internal ClaudeSession(ProcessStartInfo startInfo, string temporaryDirectory, Action<string>? observeLine = null)
    {
        this.temporaryDirectory = temporaryDirectory;
        this.observeLine = observeLine;
        process = Process.Start(startInfo) ?? throw new InvalidOperationException("Could not start Claude Code.");
        processExit = process.WaitForExitAsync();
        drainError = DrainErrorAsync();
    }

    internal int ProcessId => process.Id;
    private static readonly TimeSpan ExitTimeout = TimeSpan.FromSeconds(10);

    private async Task DrainErrorAsync()
    {
        while (await process.StandardError.ReadLineAsync() is { } line)
            lock (stderr) stderr.AppendLine(line);
    }

    private void RememberFailure(Exception cause) => Interlocked.CompareExchange(ref failure, cause, null);

    private async Task StopAsync()
    {
        int[] tree = [];
        lock (processGate)
        {
            if (!processDisposed)
            {
                try { tree = ProcessTree.SelfAndDescendants(process.Id); } // snapshot before kill; Windows reparents children after the parent exits
                catch (InvalidOperationException) { tree = [process.Id]; }
                foreach (var id in tree)
                {
                    try
                    {
                        using var descendant = Process.GetProcessById(id);
                        if (!descendant.HasExited) descendant.Kill(entireProcessTree: true);
                    }
                    catch (ArgumentException) { }
                    catch (InvalidOperationException) { }
                    catch (System.ComponentModel.Win32Exception) { }
                }
            }
        }
        try
        {
            await processExit.WaitAsync(ExitTimeout);
            if (tree.Length > 0) await ProcessTree.WaitForExitAsync(tree, ExitTimeout);
        }
        catch (TimeoutException ex)
        {
            throw new TimeoutException(
                $"Claude process tree did not exit within {ExitTimeout}: {ProcessTree.DescribeAlive(tree)}", ex);
        }
        lock (processGate) { if (!processDisposed) exitCode = process.ExitCode; }
        await drainError;
    }

    private async Task<InvalidOperationException> FailureAsync(string message, Exception? cause = null)
    {
        await StopAsync();
        InvalidOperationException exception;
        lock (stderr) exception = new InvalidOperationException($"{message}\nExit code: {exitCode}\nStderr: {stderr}", cause);
        RememberFailure(exception);
        return exception;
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
        catch (OperationCanceledException ex) { RememberFailure(ex); throw; }
    }

    private async Task<IReadOnlyList<AgentEvent>> ReadAsync(ClaudeStreamParser parser, CancellationToken cancellationToken)
    {
        try
        {
            var line = await process.StandardOutput.ReadLineAsync(cancellationToken);
            if (line is null) throw new EndOfStreamException("Claude exited unexpectedly.");
            observeLine?.Invoke(line);
            return parser.Parse(line);
        }
        catch (OperationCanceledException ex) { RememberFailure(ex); throw; }
        catch (Exception ex) when (ex is JsonException or InvalidDataException or KeyNotFoundException or InvalidOperationException or IOException)
        {
            throw await FailureAsync($"Invalid Claude stream: {ex.Message}", ex);
        }
    }

    public async IAsyncEnumerable<AgentEvent> SendAsync(string message, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (failure is { } previous) throw new InvalidOperationException($"Claude session ended: {previous.Message}", previous);
        if (!await turn.WaitAsync(0, cancellationToken)) throw new InvalidOperationException("A Claude turn is already in progress.");
        CancellationTokenSource? linked = null;
        var completed = false;
        try
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, lifetime.Token);
            await WriteAsync(message, linked.Token);
            var parser = new ClaudeStreamParser();
            while (!completed)
            {
                ObjectDisposedException.ThrowIf(disposed, this);
                foreach (var evt in await ReadAsync(parser, linked.Token))
                {
                    if (evt is AgentTurnCompletedEvent) completed = true;
                    yield return evt;
                }
            }
        }
        finally
        {
            // Unread turn output cannot safely be shared with another turn.
            if (!completed)
            {
                if (!disposed) RememberFailure(new InvalidOperationException(linked?.IsCancellationRequested == true
                    ? "Claude turn was canceled." : "Claude turn ended before completion."));
                await StopAsync();
            }
            linked?.Dispose();
            turn.Release();
        }
    }

    public ValueTask DisposeAsync()
    {
        lock (processGate)
        {
            disposed = true;
            disposeTask ??= DisposeCoreAsync();
            return new ValueTask(disposeTask);
        }
    }

    private async Task DisposeCoreAsync()
    {
        await lifetime.CancelAsync();
        await StopAsync();
        lock (processGate)
        {
            process.Dispose();
            processDisposed = true;
        }
        Directory.Delete(temporaryDirectory, recursive: true);
        lifetime.Dispose();
    }
}
