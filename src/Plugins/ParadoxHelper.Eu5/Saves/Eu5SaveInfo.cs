namespace ParadoxHelper.Eu5.Saves;

public sealed record Eu5SaveInfo(string FilePath, DateTimeOffset LastWriteTimeUtc, bool IsAutosave)
{
    public string FileName => Path.GetFileName(FilePath);

    public Eu5SaveInfo(string FilePath, string FileName, DateTimeOffset LastWriteTimeUtc, bool IsAutosave)
        : this(FilePath, LastWriteTimeUtc, IsAutosave)
    {
        if (FileName != this.FileName)
            throw new ArgumentException("File name must match the save path.", nameof(FileName));
    }

    public void Deconstruct(out string filePath, out string fileName, out DateTimeOffset lastWriteTimeUtc, out bool isAutosave)
    {
        filePath = FilePath;
        fileName = FileName;
        lastWriteTimeUtc = LastWriteTimeUtc;
        isAutosave = IsAutosave;
    }
}
