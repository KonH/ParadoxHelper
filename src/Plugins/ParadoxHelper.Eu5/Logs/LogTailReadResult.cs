namespace ParadoxHelper.Eu5.Logs;

public readonly record struct LogTailReadResult(bool Restarted, IReadOnlyList<string> Lines);
