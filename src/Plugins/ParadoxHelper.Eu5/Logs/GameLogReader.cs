namespace ParadoxHelper.Eu5.Logs;

public sealed class GameLogReader
{
    private readonly IncrementalLogTailer _tailer;
    private readonly GameLogLineParser _parser;

    public GameLogReader(IncrementalLogTailer? tailer = null, GameLogLineParser? parser = null)
    {
        _tailer = tailer ?? new IncrementalLogTailer();
        _parser = parser ?? new GameLogLineParser();
    }

    public GameLogLineParser Parser => _parser;

    public IReadOnlyList<GameLogEvent> ReadNewEvents(string? gameLogPath = null)
    {
        var path = gameLogPath ?? Eu5LogsPaths.GameLogPath;
        return _parser.ParseLines(_tailer.ReadNewLines(path));
    }
}