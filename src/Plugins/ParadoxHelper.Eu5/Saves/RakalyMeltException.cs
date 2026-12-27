namespace ParadoxHelper.Eu5.Saves;

public sealed class RakalyMeltException : Exception
{
    public RakalyMeltException(string message, string stderr)
        : base(message)
    {
        Stderr = stderr;
    }

    public string Stderr { get; }
}