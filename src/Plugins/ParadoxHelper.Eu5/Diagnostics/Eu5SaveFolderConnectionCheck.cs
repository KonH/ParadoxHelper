using ParadoxHelper.Core.Diagnostics;
using ParadoxHelper.Eu5.Saves;

namespace ParadoxHelper.Eu5.Diagnostics;

public sealed class Eu5SaveFolderConnectionCheck(string? saveGamesDirectory = null) : IConnectionCheck
{
    private readonly string _directory = saveGamesDirectory ?? Eu5Paths.SaveGamesDirectory;
    public string Name => "EU5 save folder";

    public Task<CheckResult> RunAsync(CancellationToken cancellationToken)
    {
        var directory = _directory;
        if (!Directory.Exists(directory))
        {
            return Task.FromResult(new CheckResult(
                CheckStatus.Failed,
                $"Save folder not found: {directory}"));
        }

        return Task.FromResult(new CheckResult(CheckStatus.Ok, directory));
    }
}
