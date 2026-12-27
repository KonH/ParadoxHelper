namespace ParadoxHelper.Eu5.Logs;

public sealed class Eu5GameStateReader
{
    private readonly IEu5ProcessDetector _processDetector;
    private readonly IncrementalLogTailer _tailer;
    private readonly DebugLogStateParser _parser = new();

    public Eu5GameStateReader(IEu5ProcessDetector processDetector, IncrementalLogTailer? tailer = null)
    {
        _processDetector = processDetector;
        _tailer = tailer ?? new IncrementalLogTailer();
    }

    public Eu5GamePhase Phase
    {
        get
        {
            if (!_processDetector.IsRunning)
                return Eu5GamePhase.NoGame;

            return _parser.Phase;
        }
    }

    public void Refresh(string? debugLogPath = null)
    {
        if (!_processDetector.IsRunning)
            return;

        var path = debugLogPath ?? Eu5LogsPaths.DebugLogPath;
        _parser.ApplyLines(_tailer.ReadNewLines(path));
    }
}