using System.Diagnostics;
using System.Text;

namespace ParadoxHelper.Eu5.Saves;

public sealed class RakalyRunner
{
    private readonly string _rakalyPath;

    public RakalyRunner(string? rakalyExecutablePath = null)
    {
        _rakalyPath = rakalyExecutablePath ?? ResolveDefaultRakalyPath();
    }

    public string RakalyExecutablePath => _rakalyPath;

    public TextReader Melt(string savePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(savePath);
        EnsureRakalyPresent();

        var startInfo = new ProcessStartInfo
        {
            FileName = _rakalyPath,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        startInfo.ArgumentList.Add("melt");
        startInfo.ArgumentList.Add("--to-stdout");
        startInfo.ArgumentList.Add(savePath);

        var process = Process.Start(startInfo)
            ?? throw new InvalidOperationException($"Failed to start rakaly at '{_rakalyPath}'.");

        return new RakalyMeltTextReader(process);
    }

    public async Task<string> GetVersionAsync(CancellationToken cancellationToken = default)
    {
        EnsureRakalyPresent();

        var startInfo = new ProcessStartInfo
        {
            FileName = _rakalyPath,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        startInfo.ArgumentList.Add("--version");

        using var process = Process.Start(startInfo)
            ?? throw new InvalidOperationException($"Failed to start rakaly at '{_rakalyPath}'.");

        var stdoutTask = process.StandardOutput.ReadToEndAsync(cancellationToken);
        var stderrTask = process.StandardError.ReadToEndAsync(cancellationToken);
        await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);

        var stdout = (await stdoutTask.ConfigureAwait(false)).Trim();
        var stderr = (await stderrTask.ConfigureAwait(false)).Trim();
        if (process.ExitCode != 0)
        {
            throw new RakalyMeltException(
                string.IsNullOrWhiteSpace(stderr) ? $"rakaly --version failed with exit code {process.ExitCode}." : stderr,
                stderr);
        }

        return stdout;
    }

    public void EnsureRakalyPresent()
    {
        if (File.Exists(_rakalyPath))
        {
            return;
        }

        throw new FileNotFoundException(
            $"rakaly not found at {_rakalyPath}, run tools/fetch-rakaly.ps1",
            _rakalyPath);
    }

    public static string ResolveDefaultRakalyPath()
    {
        var location = typeof(RakalyRunner).Assembly.Location;
        if (string.IsNullOrEmpty(location))
        {
            throw new InvalidOperationException("Cannot resolve rakaly path: EU5 assembly location is unavailable.");
        }

        var assemblyDir = Path.GetDirectoryName(location);
        if (string.IsNullOrEmpty(assemblyDir))
        {
            throw new InvalidOperationException("Cannot resolve rakaly path: EU5 assembly directory is unavailable.");
        }

        return Path.Combine(assemblyDir, "rakaly", "rakaly.exe");
    }
}