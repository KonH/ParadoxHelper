using System.Diagnostics;

namespace ParadoxHelper.Eu5.Saves;

public sealed class Eu5SaveWatcher : IDisposable
{
    private readonly FileSystemWatcher _watcher;
    private readonly object _gate = new();
    private readonly Dictionary<string, PendingSave> _pending = new(StringComparer.OrdinalIgnoreCase);
    private readonly CancellationTokenSource _stop = new();
    private DateTimeOffset _newest;
    private bool _disposed;

    public Eu5SaveWatcher(string? saveGamesDirectory = null)
    {
        var directory = saveGamesDirectory ?? Eu5Paths.SaveGamesDirectory;
        _newest = new Eu5SaveLocator(directory).GetLatest()?.LastWriteTimeUtc ?? DateTimeOffset.MinValue;
        _watcher = new FileSystemWatcher(directory, "*.eu5")
        {
            NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.Size,
            IncludeSubdirectories = false,
        };
        _watcher.Changed += OnWatcherEvent;
        _watcher.Created += OnWatcherEvent;
        _watcher.Renamed += OnWatcherEvent;
        _watcher.Error += (_, e) => ReportError(e.GetException());
        _watcher.EnableRaisingEvents = true;
    }

    public event EventHandler<Eu5SaveInfo>? SaveReady;
    public event EventHandler<ErrorEventArgs>? Error;
    internal event Action? StabilityCheckStarted;
    internal event Action? StabilityCheckEnded;

    /// <summary>Stops checks and deliveries. Handlers already running may finish after this method returns.</summary>
    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;
            _stop.Cancel();
            _pending.Clear();
        }

        _watcher.Dispose();
        _stop.Dispose();
    }

    private void OnWatcherEvent(object sender, FileSystemEventArgs e)
    {
        if (!Path.GetExtension(e.FullPath).Equals(".eu5", StringComparison.OrdinalIgnoreCase)) return;
        lock (_gate)
        {
            if (_disposed) return;
            if (_pending.TryGetValue(e.FullPath, out var pending))
            {
                pending.Revision++;
                return;
            }

            pending = new PendingSave();
            _pending.Add(e.FullPath, pending);
            var token = _stop.Token;
            _ = Task.Run(() => CheckAsync(e.FullPath, pending, token));
        }
    }

    private async Task CheckAsync(string path, PendingSave pending, CancellationToken token)
    {
        try
        {
            while (true)
            {
                int revision;
                lock (_gate) revision = pending.Revision;
                await Task.Delay(300, token).ConfigureAwait(false);
                StabilityCheckStarted?.Invoke();
                var stableSince = Stopwatch.StartNew();
                (long Size, DateTime Timestamp)? previous = null;
                while (true)
                {
                    token.ThrowIfCancellationRequested();
                    lock (_gate)
                    {
                        if (revision != pending.Revision) break;
                    }

                    Eu5SaveInfo? ready = null;
                    try
                    {
                        // Do not share writers: a paused writer still means the save is incomplete.
                        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
                        var state = (stream.Length, File.GetLastWriteTimeUtc(path));
                        if (previous != state)
                        {
                            previous = state;
                            stableSince.Restart();
                        }
                        else if (stableSince.Elapsed >= TimeSpan.FromMilliseconds(400))
                        {
                            ready = Eu5SaveLocator.ToSaveInfo(path);
                        }
                    }
                    catch (FileNotFoundException) { return; }
                    catch (DirectoryNotFoundException) { return; }
                    catch (IOException ex) when ((ex.HResult & 0xffff) is 32 or 33)
                    {
                        previous = null;
                        stableSince.Restart();
                    }

                    if (ready is not null)
                    {
                        EventHandler<Eu5SaveInfo>? handlers = null;
                        lock (_gate)
                        {
                            if (_disposed) return;
                            if (revision != pending.Revision) break;
                            _pending.Remove(path);
                            if (ready.LastWriteTimeUtc > _newest)
                            {
                                _newest = ready.LastWriteTimeUtc;
                                handlers = SaveReady;
                            }
                        }
                        Raise(handlers, ready);
                        return;
                    }

                    await Task.Delay(100, token).ConfigureAwait(false);
                }
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception ex)
        {
            ReportError(ex);
        }
        finally
        {
            lock (_gate)
            {
                if (_pending.TryGetValue(path, out var current) && ReferenceEquals(current, pending))
                    _pending.Remove(path);
            }
            StabilityCheckEnded?.Invoke();
        }
    }

    private void ReportError(Exception exception)
    {
        EventHandler<ErrorEventArgs>? handlers;
        lock (_gate)
        {
            if (_disposed) return;
            handlers = Error;
        }
        Raise(handlers, new ErrorEventArgs(exception));
    }

    private void Raise<T>(EventHandler<T>? handlers, T args)
    {
        if (handlers is null) return;
        foreach (EventHandler<T> handler in handlers.GetInvocationList())
        {
            if (Volatile.Read(ref _disposed)) return;
            handler(this, args);
        }
    }

    private sealed class PendingSave
    {
        public int Revision { get; set; }
    }
}
