using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Threading.Channels;
using ParadoxHelper.Core.Agents;

namespace ParadoxHelper.Agents.Codex;

internal sealed record AppServerNotification(string Method, JsonElement Parameters);

/// <summary>JSON-RPC client for one <c>codex app-server</c> process over newline-delimited stdio.</summary>
internal sealed class AppServerClient : IAsyncDisposable
{
    private const int MaxErrorLength = 8000;
    private static readonly TimeSpan ExitTimeout = TimeSpan.FromSeconds(4);
    private static readonly TimeSpan OutputDrainTime = TimeSpan.FromSeconds(1);
    private readonly Process process;
    private readonly ConcurrentDictionary<long, TaskCompletionSource<JsonElement>> pending = new();
    private readonly Channel<AppServerNotification> notifications = Channel.CreateUnbounded<AppServerNotification>();
    private readonly SemaphoreSlim writing = new(1, 1);
    private readonly StringBuilder stderr = new();
    private readonly Lazy<Task> stop;
    private readonly Task outputEnded;
    private readonly Task drainError;
    private readonly Task reading;
    private volatile Exception? failure;
    private long lastId;

    public AppServerClient(ProcessStartInfo startInfo)
    {
        process = Process.Start(startInfo) ?? throw new InvalidOperationException("Could not start Codex.");
        stop = new(StopProcessAsync);
        outputEnded = WaitForOutputEndAsync();
        drainError = DrainErrorAsync();
        reading = ReadAsync();
    }

    public int ProcessId => process.Id;
    public bool HasFailed => failure is not null;

    /// <summary>Performs the handshake and returns the Codex configuration folder.</summary>
    public async Task<string> InitializeAsync(CancellationToken cancellationToken)
    {
        var version = typeof(AppServerClient).Assembly.GetName().Version!.ToString(3);
        var result = await CallAsync("initialize", new { clientInfo = new { name = "paradox_helper", title = "ParadoxHelper", version } }, cancellationToken);
        await WriteAsync(new { method = "initialized" }, cancellationToken);
        return result.GetProperty("codexHome").GetString()!;
    }

    public async Task<JsonElement> CallAsync(string method, object parameters, CancellationToken cancellationToken)
    {
        var id = Interlocked.Increment(ref lastId);
        var response = new TaskCompletionSource<JsonElement>(TaskCreationOptions.RunContinuationsAsynchronously);
        pending[id] = response;
        try
        {
            if (failure is { } cause) throw Rethrow(cause);
            await WriteAsync(new { id, method, @params = parameters }, cancellationToken).WaitAsync(cancellationToken);
            return await response.Task.WaitAsync(cancellationToken);
        }
        finally { pending.TryRemove(id, out _); }
    }

    /// <summary>Reads every page of a list request; <paramref name="parameters"/> gets the page cursor.</summary>
    public async Task<List<JsonElement>> ListAsync(string method, Func<string?, object> parameters, CancellationToken cancellationToken)
    {
        List<JsonElement> items = [];
        string? cursor = null;
        do
        {
            var page = await CallAsync(method, parameters(cursor), cancellationToken);
            items.AddRange(page.GetProperty("data").EnumerateArray());
            cursor = page.GetProperty("nextCursor").GetString();
        } while (cursor is not null);
        return items;
    }

    public async Task<AppServerNotification> ReadNotificationAsync(CancellationToken cancellationToken)
    {
        try { return await notifications.Reader.ReadAsync(cancellationToken); }
        catch (ChannelClosedException) when (failure is { } cause) { throw Rethrow(cause); }
    }

    /// <summary>Stops the process tree; later calls report <paramref name="cause"/>.</summary>
    public Task FailAsync(Exception cause)
    {
        Fail(cause);
        return stop.Value;
    }

    private static Exception Rethrow(Exception cause) => cause is ObjectDisposedException
        ? new ObjectDisposedException(nameof(CodexSession))
        : new InvalidOperationException(cause.Message, cause);

    private void Fail(Exception cause)
    {
        Interlocked.CompareExchange(ref failure, cause, null);
        foreach (var response in pending.Values) response.TrySetException(Rethrow(failure!));
        notifications.Writer.TryComplete();
    }

    private async Task WriteAsync(object message, CancellationToken cancellationToken)
    {
        var line = JsonSerializer.Serialize(message);
        await writing.WaitAsync(cancellationToken);
        try
        {
            // A partly written line would corrupt the stream, so the write itself is not cancellable.
            await process.StandardInput.WriteLineAsync(line);
            await process.StandardInput.FlushAsync(CancellationToken.None);
        }
        catch (Exception exception) when (exception is IOException or ObjectDisposedException)
        {
            _ = stop.Value; // Codex can close its input and keep running
            await reading; // it knows why the process ended
            throw Rethrow(failure ?? exception);
        }
        finally { writing.Release(); }
    }

    /// <summary>A child process can inherit the pipes and keep them open after Codex has ended.</summary>
    private async Task WaitForOutputEndAsync()
    {
        await process.WaitForExitAsync();
        await Task.Delay(OutputDrainTime);
    }

    private async Task<string?> ReadLineAsync(StreamReader reader)
    {
        var line = reader.ReadLineAsync();
        return await Task.WhenAny(line, outputEnded) == line ? await line : null;
    }

    private async Task ReadAsync()
    {
        string message;
        Exception? cause = null;
        try
        {
            while (await ReadLineAsync(process.StandardOutput) is { } line) Dispatch(line);
            message = "Codex exited unexpectedly.";
        }
        catch (Exception exception) when (exception is JsonException or KeyNotFoundException or InvalidOperationException or IOException)
        {
            message = $"Invalid Codex stream: {exception.Message}";
            cause = exception;
        }
        if (failure is null)
        {
            try
            {
                await stop.Value;
                message += $"\nExit code: {process.ExitCode}";
            }
            catch (TimeoutException exception) { message += $"\n{exception.Message}"; }
            lock (stderr) message += $"\nStderr: {stderr}";
        }
        Fail(new InvalidOperationException(message, cause));
    }

    private void Dispatch(string line)
    {
        using var document = JsonDocument.Parse(line);
        var root = document.RootElement;
        var hasId = root.TryGetProperty("id", out var id);
        if (root.TryGetProperty("method", out var method))
        {
            if (hasId) _ = RefuseAsync(id.Clone(), method.GetString()!);
            else notifications.Writer.TryWrite(new(method.GetString()!, root.GetProperty("params").Clone()));
        }
        else if (hasId && pending.TryGetValue(id.GetInt64(), out var response))
        {
            if (root.TryGetProperty("error", out var error))
                response.TrySetException(new InvalidOperationException($"Codex rejected a request: {error.GetProperty("message").GetString()}"));
            else response.TrySetResult(root.GetProperty("result").Clone());
        }
    }

    /// <summary>Approvals and questions are never answered: the session may only use what was allowed at the start.</summary>
    private async Task RefuseAsync(JsonElement id, string method)
    {
        try { await WriteAsync(new { id, error = new { code = -32601, message = $"ParadoxHelper does not allow {method}." } }, CancellationToken.None); }
        catch (Exception exception) when (exception is InvalidOperationException) { } // the process ended; the reader reports it
    }

    private async Task DrainErrorAsync()
    {
        while (await ReadLineAsync(process.StandardError) is { } line)
            lock (stderr)
            {
                stderr.AppendLine(line);
                if (stderr.Length > MaxErrorLength) stderr.Remove(0, stderr.Length - MaxErrorLength);
            }
    }

    private async Task StopProcessAsync()
    {
        var tree = ProcessTree.Kill(process);
        try
        {
            await process.WaitForExitAsync().WaitAsync(ExitTimeout);
            await ProcessTree.WaitForExitAsync(tree, ExitTimeout);
        }
        catch (TimeoutException exception)
        {
            throw new TimeoutException($"Codex process tree did not exit within {ExitTimeout}: {ProcessTree.DescribeAlive(tree)}", exception);
        }
        await drainError;
    }

    public async ValueTask DisposeAsync()
    {
        await FailAsync(new ObjectDisposedException(nameof(CodexSession)));
        await reading;
        process.Dispose();
    }
}
