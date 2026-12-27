using System.Diagnostics;

namespace ParadoxHelper.Eu5.Saves;

internal sealed class RakalyMeltTextReader : TextReader
{
    private const int ExitWaitMs = 60_000;

    private readonly Process _process;
    private readonly StreamReader _stdout;
    private readonly Task<string> _stderrTask;
    private readonly string _savePath;
    private bool _disposed;
    private bool _completionChecked;
    private RakalyMeltException? _failure;

    public RakalyMeltTextReader(Process process, string savePath)
    {
        _savePath = savePath;
        _process = process;
        _stdout = process.StandardOutput;
        _stderrTask = process.StandardError.ReadToEndAsync();
    }

    public override int Peek()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        var value = _stdout.Peek();
        if (value < 0) EnsureSucceeded();
        return value;
    }

    public override int Read(char[] buffer, int index, int count)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        var read = _stdout.Read(buffer, index, count);
        if (read == 0)
        {
            EnsureSucceeded();
        }

        return read;
    }

    public override int Read()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        var value = _stdout.Read();
        if (value < 0)
        {
            EnsureSucceeded();
        }

        return value;
    }

    public override string? ReadLine()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        var line = _stdout.ReadLine();
        if (line is null)
        {
            EnsureSucceeded();
        }

        return line;
    }

    protected override void Dispose(bool disposing)
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        if (disposing)
        {
            try
            {
                if (!_process.HasExited)
                {
                    _process.Kill(entireProcessTree: true);
                }
            }
            catch (InvalidOperationException)
            {
                // Process already exited before Kill.
            }

            _stdout.Dispose();
            _process.Dispose();
        }

        base.Dispose(disposing);
    }

    private void EnsureSucceeded()
    {
        if (_failure is not null)
        {
            throw _failure;
        }

        if (_completionChecked)
        {
            return;
        }

        if (!_process.HasExited && !_process.WaitForExit(ExitWaitMs))
        {
            _failure = new RakalyMeltException(
                "rakaly melt timed out waiting for process exit.",
                string.Empty);
            throw _failure;
        }

        var stderr = _stderrTask.GetAwaiter().GetResult();
        _completionChecked = true;

        if (_process.ExitCode != 0)
        {
            var message = $"rakaly melt failed (exit {_process.ExitCode}) for '{_savePath}': {stderr.Trim()}";
            _failure = new RakalyMeltException(message, stderr);
            throw _failure;
        }
    }
}
