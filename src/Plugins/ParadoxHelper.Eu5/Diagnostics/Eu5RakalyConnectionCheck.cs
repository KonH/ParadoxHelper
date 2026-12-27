using ParadoxHelper.Core.Diagnostics;
using ParadoxHelper.Eu5.Saves;

namespace ParadoxHelper.Eu5.Diagnostics;

public sealed class Eu5RakalyConnectionCheck(RakalyRunner? runner = null) : IConnectionCheck
{
    private readonly RakalyRunner _runner = runner ?? new RakalyRunner();

    public string Name => "rakaly";

    public async Task<CheckResult> RunAsync(CancellationToken cancellationToken)
    {
        if (!File.Exists(_runner.RakalyExecutablePath))
        {
            return new CheckResult(
                CheckStatus.Failed,
                $"rakaly not found at {_runner.RakalyExecutablePath}, run tools/fetch-rakaly.ps1");
        }

        try
        {
            var version = await _runner.GetVersionAsync(cancellationToken).ConfigureAwait(false);
            return new CheckResult(CheckStatus.Ok, version);
        }
        catch (RakalyMeltException ex)
        {
            return new CheckResult(CheckStatus.Failed, ex.Message);
        }
    }
}