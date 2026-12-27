using ParadoxHelper.Core.Diagnostics;
using ParadoxHelper.Eu5.Saves;

namespace ParadoxHelper.Eu5.Diagnostics;

public sealed class Eu5LatestSaveAgeConnectionCheck(Eu5SaveLocator? locator = null) : IConnectionCheck
{
    private readonly Eu5SaveLocator _locator = locator ?? new Eu5SaveLocator();

    public string Name => "EU5 latest save";

    public Task<CheckResult> RunAsync(CancellationToken cancellationToken)
    {
        Eu5SaveInfo? latest;
        try
        {
            latest = _locator.GetLatest();
        }
        catch (DirectoryNotFoundException ex)
        {
            return Task.FromResult(new CheckResult(CheckStatus.Failed, ex.Message));
        }
        if (latest is null)
        {
            return Task.FromResult(new CheckResult(
                CheckStatus.Warning,
                $"No .eu5 saves found. Save the game in EU5; looked in {_locator.SaveGamesDirectory}"));
        }

        var age = DateTimeOffset.UtcNow - latest.LastWriteTimeUtc;
        var label = latest.IsAutosave ? "autosave" : "manual save";
        var message = $"Latest {label} '{latest.FileName}' is {FormatAge(age)} old ({latest.LastWriteTimeUtc:u}).";
        var status = age > TimeSpan.FromDays(7) ? CheckStatus.Warning : CheckStatus.Ok;
        return Task.FromResult(new CheckResult(status, message));
    }

    private static string FormatAge(TimeSpan age) =>
        age.TotalDays >= 1
            ? $"{age.TotalDays:F1} days"
            : age.TotalHours >= 1
                ? $"{age.TotalHours:F1} hours"
                : $"{age.TotalMinutes:F0} minutes";
}
