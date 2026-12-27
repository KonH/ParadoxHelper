namespace ParadoxHelper.Eu5.Logs;

public sealed class DebugLogStateParser
{
    private const string RunningTransitionMarker = "[pdx_transition_task.cpp:138]: Running Transition ";
    private const string TransitionTookMarker = "[pdx_transition_task.cpp:268]: Transition ";
    private const string CommitMainMenuToGameMarker = "[pdx_transactions.cpp:209]: Commit MainMenu->Game took:";

    public Eu5GamePhase Phase { get; private set; } = Eu5GamePhase.Loading;

    public void ApplyLine(string line)
    {
        var commitIndex = line.IndexOf(CommitMainMenuToGameMarker, StringComparison.Ordinal);
        if (commitIndex >= 0)
        {
            Phase = Eu5GamePhase.InGame;
            return;
        }

        var runningIndex = line.IndexOf(RunningTransitionMarker, StringComparison.Ordinal);
        if (runningIndex >= 0)
        {
            var transition = line[(runningIndex + RunningTransitionMarker.Length)..].Trim();
            ApplyRunningTransition(transition);
            return;
        }

        var tookIndex = line.IndexOf(TransitionTookMarker, StringComparison.Ordinal);
        if (tookIndex >= 0)
        {
            var rest = line[(tookIndex + TransitionTookMarker.Length)..];
            var tookEnd = rest.IndexOf(" took:", StringComparison.Ordinal);
            if (tookEnd < 0)
                return;

            var transition = rest[..tookEnd].Trim();
            ApplyTransitionTook(transition);
        }
    }

    public void ApplyLines(IEnumerable<string> lines)
    {
        foreach (var line in lines)
            ApplyLine(line);
    }

    private void ApplyRunningTransition(string transition)
    {
        if (transition is "MainMenu->Game" or "Game->MainMenu" or "MainMenu->LoadingScreen")
        {
            Phase = Eu5GamePhase.Loading;
            return;
        }

        if (transition.Contains("->LoadingScreen", StringComparison.Ordinal)
            || transition.Contains("->SplashScreen", StringComparison.Ordinal)
            || transition is "SplashScreen->Empty" or "LoadingScreen->SplashScreen")
        {
            Phase = Eu5GamePhase.Loading;
            return;
        }

        if (transition is "LoadingScreen->MainMenu")
            Phase = Eu5GamePhase.Loading;
    }

    private void ApplyTransitionTook(string transition)
    {
        if (transition is "LoadingScreen->MainMenu" or "Game->MainMenu")
            Phase = Eu5GamePhase.MainMenu;
    }
}