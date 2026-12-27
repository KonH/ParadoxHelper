namespace ParadoxHelper.Eu5.Logs;

public sealed class IncrementalLogTailer
{
    private sealed record TailState(long Offset, long LastLength);

    private readonly Dictionary<string, TailState> _state = new(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyList<string> ReadNewLines(string path)
    {
        if (!File.Exists(path))
            return [];

        using var stream = new FileStream(
            path,
            FileMode.Open,
            FileAccess.Read,
            FileShare.ReadWrite | FileShare.Delete);

        _state.TryGetValue(path, out var previous);
        var offset = previous?.Offset ?? 0;

        if (stream.Length < offset
            || (previous is not null && stream.Length < previous.LastLength))
            offset = 0;

        stream.Seek(offset, SeekOrigin.Begin);

        using var reader = new StreamReader(stream, detectEncodingFromByteOrderMarks: true);
        var lines = new List<string>();
        while (reader.ReadLine() is { } line)
            lines.Add(line);

        _state[path] = new TailState(stream.Length, stream.Length);
        return lines;
    }

    public long GetOffset(string path) =>
        _state.TryGetValue(path, out var state) ? state.Offset : 0;

    public void Reset(string path) => _state.Remove(path);
}