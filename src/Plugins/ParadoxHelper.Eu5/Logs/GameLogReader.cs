namespace ParadoxHelper.Eu5.Logs;

public sealed class GameLogReader
{
    private readonly IncrementalLogTailer _tailer;
    private GameLogLineParser _parser = new();

    public GameLogReader(string? gameLogPath = null, IncrementalLogTailer? tailer = null)
    {
        var path = gameLogPath ?? Eu5LogsPaths.GameLogPath;
        _tailer = tailer ?? new IncrementalLogTailer(path);
    }

    public IReadOnlyList<GameLogEvent> ReadNewEvents()
    {
        var read = _tailer.ReadNewLines();
        if (read.Restarted)
            _parser = new GameLogLineParser();

        return _parser.ParsePhysicalLines(read.Lines);
    }
}