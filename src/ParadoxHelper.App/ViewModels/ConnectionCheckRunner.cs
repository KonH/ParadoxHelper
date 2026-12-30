using ParadoxHelper.Core;
using ParadoxHelper.Core.Diagnostics;

namespace ParadoxHelper.App.ViewModels;

/// <summary>Runs plugin connection checks off the calling thread with a timeout; failures become failed results.</summary>
internal static class ConnectionCheckRunner
{
    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    public static async Task<IConnectionCheck[]> ListAsync(IPlugin plugin, CancellationToken cancellationToken = default)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(Timeout);
        return await Task.Run(() => plugin.ConnectionChecks.ToArray(), timeout.Token).WaitAsync(Timeout, cancellationToken);
    }

    public static async Task<CheckResult> RunAsync(IConnectionCheck check, CancellationToken cancellationToken = default)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(Timeout);
        try
        {
            return await Task.Run(() => check.RunAsync(timeout.Token), timeout.Token).WaitAsync(Timeout, cancellationToken);
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested &&
            (exception is TimeoutException || exception is OperationCanceledException && timeout.IsCancellationRequested))
        {
            return new(CheckStatus.Failed, "Connection check timed out after 10 seconds.");
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            return new(CheckStatus.Failed, exception.Message);
        }
    }
}
