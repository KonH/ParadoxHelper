namespace ParadoxHelper.Eu5.Logs;

public sealed record GameLogEvent(
    GameLogEventCategory Category,
    string RawText,
    GameDate? Date,
    int? KnownYear);
