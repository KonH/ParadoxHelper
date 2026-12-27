namespace ParadoxHelper.Eu5.Logs;

public sealed class Eu5GameStateReader
{
    private readonly IEu5ProcessDetector _processDetector;
    private readonly IncrementalLogTailer _tailer;
    private DebugLogStateParser _parser = new();
    private Eu5GamePhase _phase = Eu5GamePhase.NoGame;

    public Eu5GameStateReader(IEu5ProcessDetector processDetector, string? debugLogPath = null, IncrementalLogTailer? tailer = null)
    {
        _processDetector = processDetector;
        _tailer = tailer ?? new IncrementalLogTailer(debugLogPath ?? Eu5LogsPaths.DebugLogPath);
    }

    public Eu5GamePhase Phase => _phase;

    public void Refresh()
    {
        if (!_processDetector.IsRunning)
        {
            _phase = Eu5GamePhase.NoGame;
            _parser = new DebugLogStateParser();
            _tailer.Reset();
            return;
        }

        var read = _tailer.ReadNewLines();
        if (read.Restarted)
            _parser = new DebugLogStateParser();

        _parser.ApplyLines(read.Lines);
        _phase = _parser.Phase;
    }
}
