namespace ParadoxHelper.Eu5.Saves;

public sealed record Eu5SaveInfo(string FilePath, DateTimeOffset LastWriteTimeUtc, bool IsAutosave)
{
    public string FileName => Path.GetFileName(FilePath);
}
