using System.Text;

namespace ParadoxHelper.Eu5.Logs;

public sealed class IncrementalLogTailer
{
    private readonly string _path;
    private long _fileOffset;
    private byte[] _partialBytes = [];
    private LogFileIdentity? _fileIdentity;

    public IncrementalLogTailer(string path) => _path = path;

    public long Offset => _fileOffset;

    public LogTailReadResult ReadNewLines()
    {
        if (!File.Exists(_path))
        {
            Reset();
            return new LogTailReadResult(false, []);
        }

        using var stream = new FileStream(
            _path,
            FileMode.Open,
            FileAccess.Read,
            FileShare.ReadWrite | FileShare.Delete);

        var identity = LogFileIdentity.FromPath(_path, stream);
        var restarted = false;
        if (_fileIdentity is { } previousIdentity && previousIdentity != identity)
        {
            restarted = true;
            _fileOffset = 0;
            _partialBytes = [];
        }
        else if (_fileOffset > stream.Length)
        {
            restarted = true;
            _fileOffset = 0;
            _partialBytes = [];
        }

        _fileIdentity = identity;

        if (_fileOffset >= stream.Length)
            return new LogTailReadResult(restarted, []);

        stream.Seek(_fileOffset, SeekOrigin.Begin);
        var unread = (int)(stream.Length - _fileOffset);
        var chunk = new byte[unread];
        var read = stream.Read(chunk, 0, unread);
        if (read <= 0)
            return new LogTailReadResult(restarted, []);

        _fileOffset += read;
        var buffer = Combine(_partialBytes, chunk.AsSpan(0, read));

        var lastNewline = Array.LastIndexOf(buffer, (byte)'\n');
        if (lastNewline < 0)
        {
            _partialBytes = buffer;
            return new LogTailReadResult(restarted, []);
        }

        var complete = buffer.AsSpan(0, lastNewline + 1);
        _partialBytes = buffer.AsSpan(lastNewline + 1).ToArray();

        var text = Encoding.UTF8.GetString(complete);
        var lines = SplitLines(text);
        return new LogTailReadResult(restarted, lines);
    }

    public void Reset()
    {
        _fileOffset = 0;
        _partialBytes = [];
        _fileIdentity = null;
    }

    private static byte[] Combine(byte[] prefix, ReadOnlySpan<byte> suffix)
    {
        if (prefix.Length == 0)
            return suffix.ToArray();

        var combined = new byte[prefix.Length + suffix.Length];
        prefix.CopyTo(combined, 0);
        suffix.CopyTo(combined.AsSpan(prefix.Length));
        return combined;
    }

    private static List<string> SplitLines(string text)
    {
        var lines = new List<string>();
        var start = 0;
        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] != '\n')
                continue;

            var line = text[start..i];
            if (line.EndsWith('\r'))
                line = line[..^1];
            lines.Add(line.TrimEnd('\0'));
            start = i + 1;
        }

        return lines;
    }
}