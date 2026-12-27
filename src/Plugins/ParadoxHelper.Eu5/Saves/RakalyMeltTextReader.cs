using System.Diagnostics;

namespace ParadoxHelper.Eu5.Saves;

internal sealed class RakalyMeltTextReader : TextReader
{
    private readonly Process _process;
    private readonly StreamReader _stdout;
    private readonly Task<string> _stderrTask;
    private bool _disposed;

    public RakalyMeltTextReader(Process process)
    {
        _process = process;
        _stdout = process.StandardOutput;
        _stderrTask = process.StandardError.ReadToEndAsync();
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
            catch
            {
                // Best effort when the reader is abandoned mid-stream.
            }

            _stdout.Dispose();
            _process.Dispose();
        }

        base.Dispose(disposing);
    }

    private void EnsureSucceeded()
    {
        if (!_process.HasExited)
        {
            return;
        }

        var stderr = _stderrTask.IsCompleted ? _stderrTask.Result : string.Empty;
        if (_process.ExitCode != 0 || stderr.Contains("error", StringComparison.OrdinalIgnoreCase))
        {
            var message = string.IsNullOrWhiteSpace(stderr)
                ? $"rakaly melt failed with exit code {_process.ExitCode}."
                : stderr.Trim();
            throw new RakalyMeltException(message, stderr);
        }
    }
}