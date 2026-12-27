using System.Text.RegularExpressions;

namespace ParadoxHelper.Eu5.Logs;

public sealed partial class DebugLogStateParser
{
    [GeneratedRegex(@"\]: Running Transition \w+->\w+$")]
    private static partial Regex RunningTransitionRegex();

    [GeneratedRegex(@"\]: Transition \w+->MainMenu took:")]
    private static partial Regex TransitionToMainMenuTookRegex();

    [GeneratedRegex(@"\]: Commit \w+->Game took:")]
    private static partial Regex CommitToGameRegex();

    public Eu5GamePhase Phase { get; private set; } = Eu5GamePhase.Loading;

    public void Reset() => Phase = Eu5GamePhase.Loading;

    public void ApplyLine(string line)
    {
        var normalized = line.TrimEnd('\0');
        if (CommitToGameRegex().IsMatch(normalized))
        {
            Phase = Eu5GamePhase.InGame;
            return;
        }

        if (TransitionToMainMenuTookRegex().IsMatch(normalized))
        {
            Phase = Eu5GamePhase.MainMenu;
            return;
        }

        if (RunningTransitionRegex().IsMatch(normalized))
            Phase = Eu5GamePhase.Loading;
    }

    public void ApplyLines(IEnumerable<string> lines)
    {
        foreach (var line in lines)
            ApplyLine(line);
    }
}
