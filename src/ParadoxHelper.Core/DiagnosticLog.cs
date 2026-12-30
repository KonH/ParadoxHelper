namespace ParadoxHelper.Core;

public sealed class DiagnosticLog : IDisposable
{
    public const string CurrentFileName = "paradoxhelper.log";
    public const string RotatedFilePrefix = "paradoxhelper-";
    public const int RetentionCount = 10;

    private static readonly TimeSpan StartupTimeout = TimeSpan.FromSeconds(10);
    private static DiagnosticLog? current;
    private readonly object gate = new();
    private readonly StreamWriter writer;

    private DiagnosticLog(string currentPath, StreamWriter writer)
    {
        CurrentPath = currentPath;
        this.writer = writer;
    }

    public string CurrentPath { get; }

    public static DiagnosticLog Current =>
        current ?? throw new InvalidOperationException("Diagnostic log has not been started.");

    public static DiagnosticLog Start(string? logsDirectory = null)
    {
        if (current is not null)
            throw new InvalidOperationException("Diagnostic log is already started.");
        current = Open(logsDirectory ?? AppPaths.LogsDirectory);
        return current;
    }

    public static DiagnosticLog Open(string logsDirectory)
    {
        if (string.IsNullOrWhiteSpace(logsDirectory) || !Path.IsPathFullyQualified(logsDirectory))
            throw new InvalidOperationException($"Diagnostic logs directory must be an absolute path, got '{logsDirectory}'.");

        // Apps started at the same moment must not rotate and create the same file at once.
        using var startup = new Mutex(false, @"Local\ParadoxHelper.DiagnosticLog");
        try
        {
            if (!startup.WaitOne(StartupTimeout))
                throw new InvalidOperationException("Another ParadoxHelper did not finish opening its diagnostic log.");
        }
        catch (AbandonedMutexException)
        {
            // The previous owner died; this thread owns the mutex now.
        }

        try
        {
            return OpenExclusively(logsDirectory);
        }
        finally
        {
            startup.ReleaseMutex();
        }
    }

    private static DiagnosticLog OpenExclusively(string logsDirectory)
    {
        try
        {
            Directory.CreateDirectory(logsDirectory);
        }
        catch (Exception exception)
        {
            throw new InvalidOperationException(
                $"Could not create diagnostic logs folder '{logsDirectory}': {exception.Message}", exception);
        }

        var currentPath = Path.Combine(logsDirectory, CurrentFileName);
        if (File.Exists(currentPath))
            RotateCurrent(logsDirectory, currentPath);

        StreamWriter writer;
        try
        {
            // Delete sharing lets a second running App rotate this file; this App keeps writing to the renamed one.
            var stream = new FileStream(currentPath, FileMode.CreateNew, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
            writer = new StreamWriter(stream) { AutoFlush = true };
        }
        catch (Exception exception)
        {
            throw new InvalidOperationException(
                $"Could not open diagnostic log '{currentPath}': {exception.Message}", exception);
        }

        var log = new DiagnosticLog(currentPath, writer);
        log.ApplyRetention(logsDirectory);
        return log;
    }

    public void Write(string message)
    {
        lock (gate)
        {
            writer.WriteLine($"{DateTime.UtcNow:O} {message}");
        }
    }

    public void Dispose()
    {
        lock (gate)
        {
            writer.Dispose();
        }

        if (ReferenceEquals(current, this))
            current = null;
    }

    private static void RotateCurrent(string logsDirectory, string currentPath)
    {
        var stamp = DateTime.UtcNow.ToString("yyyyMMdd-HHmmssfff");
        var rotatedPath = Path.Combine(logsDirectory, $"{RotatedFilePrefix}{stamp}.log");
        for (var suffix = 1; File.Exists(rotatedPath); suffix++)
            rotatedPath = Path.Combine(logsDirectory, $"{RotatedFilePrefix}{stamp}-{suffix}.log");

        try
        {
            File.Move(currentPath, rotatedPath);
        }
        catch (Exception exception)
        {
            throw new InvalidOperationException(
                $"Could not rotate diagnostic log '{currentPath}' to '{rotatedPath}': {exception.Message}", exception);
        }
    }

    private void ApplyRetention(string logsDirectory)
    {
        var expired = Directory.GetFiles(logsDirectory, $"{RotatedFilePrefix}*.log")
            .OrderByDescending(path => path, StringComparer.OrdinalIgnoreCase)
            .Skip(RetentionCount);
        foreach (var path in expired)
        {
            try
            {
                // Unlike File.Delete, exclusive access fails for a log that a running App still writes.
                using var expiredLog = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None, 1, FileOptions.DeleteOnClose);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                Write($"Could not delete expired diagnostic log '{path}': {exception.Message}");
            }
        }
    }
}
