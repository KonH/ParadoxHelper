namespace ParadoxHelper.Eu5.Saves;

public sealed record Eu5SaveInfo(string FilePath, string FileName, DateTimeOffset LastWriteTimeUtc, bool IsAutosave);