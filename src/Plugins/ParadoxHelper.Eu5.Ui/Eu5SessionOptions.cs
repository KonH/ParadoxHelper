using ParadoxHelper.Eu5.Analysis;

namespace ParadoxHelper.Eu5.Ui;

public sealed class Eu5SessionOptions
{
    public Eu5UiStateStore? Store { get; init; }
    public string? SaveGamesDirectory { get; init; }
    public TimeSpan DataRefreshInterval { get; init; } = TimeSpan.FromMinutes(1);
    public TimeSpan GameRunningPollInterval { get; init; } = TimeSpan.FromSeconds(15);
}
