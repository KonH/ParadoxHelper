namespace ParadoxHelper.Eu5.Saves;

public sealed class Eu5SaveWatcher : IDisposable
{
    private readonly string _directory;
    private readonly FileSystemWatcher _watcher;
    private readonly object _gate = new();
    private readonly Dictionary<string, Timer> _debounceTimers = new(StringComparer.OrdinalIgnoreCase);
    private bool _disposed;

    public Eu5SaveWatcher(string? saveGamesDirectory = null)
    {
        _directory = saveGamesDirectory ?? Eu5Paths.SaveGamesDirectory;
        _watcher = new FileSystemWatcher(_directory, "*.eu5")
        {
            NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.Size,
            IncludeSubdirectories = false,
            EnableRaisingEvents = Directory.Exists(_directory),
        };
        _watcher.Changed += OnWatcherEvent;
        _watcher.Created += OnWatcherEvent;
        _watcher.Renamed += OnWatcherEvent;
    }

    public event EventHandler<Eu5SaveInfo>? SaveReady;

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _watcher.EnableRaisingEvents = false;
        _watcher.Dispose();
        lock (_gate)
        {
            foreach (var timer in _debounceTimers.Values)
            {
                timer.Dispose();
            }

            _debounceTimers.Clear();
        }
    }

    private void OnWatcherEvent(object sender, FileSystemEventArgs e)
    {
        if (_disposed || string.IsNullOrEmpty(e.FullPath))
        {
            return;
        }

        ScheduleStabilityCheck(e.FullPath);
    }

    private void ScheduleStabilityCheck(string fullPath)
    {
        lock (_gate)
        {
            if (_debounceTimers.TryGetValue(fullPath, out var existing))
            {
                existing.Change(DebouncedDelayMs, Timeout.Infinite);
                return;
            }

            _debounceTimers[fullPath] = new Timer(
                _ => _ = WaitForStableSaveAsync(fullPath),
                null,
                DebouncedDelayMs,
                Timeout.Infinite);
        }
    }

    private async Task WaitForStableSaveAsync(string fullPath)
    {
        try
        {
            if (!await WaitUntilStableAsync(fullPath).ConfigureAwait(false))
            {
                return;
            }

            if (_disposed || !File.Exists(fullPath))
            {
                return;
            }

            var info = Eu5SaveLocator.ToSaveInfo(fullPath);
            SaveReady?.Invoke(this, info);
        }
        finally
        {
            lock (_gate)
            {
                if (_debounceTimers.Remove(fullPath, out var timer))
                {
                    timer.Dispose();
                }
            }
        }
    }

    private static async Task<bool> WaitUntilStableAsync(string fullPath, CancellationToken cancellationToken = default)
    {
        long lastSize = -1;
        var stableSince = (DateTimeOffset?)null;

        while (!cancellationToken.IsCancellationRequested)
        {
            if (!File.Exists(fullPath))
            {
                return false;
            }

            long size;
            try
            {
                size = new FileInfo(fullPath).Length;
            }
            catch (IOException)
            {
                stableSince = null;
                await Task.Delay(StabilityPollMs, cancellationToken).ConfigureAwait(false);
                continue;
            }

            if (!IsReadable(fullPath))
            {
                stableSince = null;
                await Task.Delay(StabilityPollMs, cancellationToken).ConfigureAwait(false);
                continue;
            }

            if (size != lastSize)
            {
                lastSize = size;
                stableSince = DateTimeOffset.UtcNow;
                await Task.Delay(StabilityPollMs, cancellationToken).ConfigureAwait(false);
                continue;
            }

            if (stableSince is not null
                && DateTimeOffset.UtcNow - stableSince >= TimeSpan.FromMilliseconds(StableDurationMs))
            {
                return true;
            }

            await Task.Delay(StabilityPollMs, cancellationToken).ConfigureAwait(false);
        }

        return false;
    }

    private static bool IsReadable(string path)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            return stream.CanRead;
        }
        catch (IOException)
        {
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
    }

    private const int DebouncedDelayMs = 300;
    private const int StabilityPollMs = 100;
    private const int StableDurationMs = 400;
}