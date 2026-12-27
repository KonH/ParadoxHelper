using ParadoxHelper.Core.Diagnostics;
using ParadoxHelper.Eu5.Saves;

namespace ParadoxHelper.Eu5.Diagnostics;

public sealed class Eu5RakalyConnectionCheck(RakalyRunner? runner = null) : IConnectionCheck
{
    private readonly RakalyRunner _runner = runner ?? new RakalyRunner();

    public string Name => "rakaly";

    public async Task<CheckResult> RunAsync(CancellationToken cancellationToken)
    {
        try
        {
            var version = await _runner.GetVersionAsync(cancellationToken).ConfigureAwait(false);
            return new CheckResult(CheckStatus.Ok, version);
        }
        catch (RakalyMeltException ex)
        {
            return new CheckResult(CheckStatus.Failed, ex.Message);
        }
        catch (FileNotFoundException ex)
        {
            return new CheckResult(CheckStatus.Failed, ex.Message);
        }
        catch (TimeoutException ex)
        {
            return new CheckResult(CheckStatus.Failed, ex.Message);
        }
    }
}
