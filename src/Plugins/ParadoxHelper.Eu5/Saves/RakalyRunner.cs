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
        // Without --retain rakaly drops metadata.ironman, the only sign of an ironman save.
        startInfo.ArgumentList.Add("--retain");
        startInfo.ArgumentList.Add("--format");
        startInfo.ArgumentList.Add("eu5");
        startInfo.ArgumentList.Add("-u");
        startInfo.ArgumentList.Add("error");
        startInfo.ArgumentList.Add(savePath);

        var process = Process.Start(startInfo)
            ?? throw new InvalidOperationException($"Failed to start rakaly at '{_rakalyPath}'.");

        return new RakalyMeltTextReader(process, savePath);
    }

    public async Task<string> GetVersionAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        EnsureRakalyPresent();

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(10));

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

        try
        {
            var stdoutTask = process.StandardOutput.ReadToEndAsync(timeout.Token);
            var stderrTask = process.StandardError.ReadToEndAsync(timeout.Token);
            await process.WaitForExitAsync(timeout.Token).ConfigureAwait(false);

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
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new TimeoutException($"rakaly --version timed out at '{_rakalyPath}'.");
        }
        finally
        {
            try
            {
                if (!process.HasExited)
                {
                    process.Kill(entireProcessTree: true);
                    await process.WaitForExitAsync(CancellationToken.None).ConfigureAwait(false);
                }
            }
            catch (InvalidOperationException)
            {
                // Process exited between the check and Kill.
            }
        }
    }

    public void EnsureRakalyPresent()
    {
        if (File.Exists(_rakalyPath))
        {
            return;
        }

        throw new FileNotFoundException(
            $"rakaly not found at {_rakalyPath}. Restart ParadoxHelper and the agent (temp cleanup can remove it); in a source tree, run tools/fetch-rakaly.ps1.",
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
