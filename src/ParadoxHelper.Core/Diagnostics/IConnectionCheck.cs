namespace ParadoxHelper.Core.Diagnostics;

public interface IConnectionCheck
{
    string Name { get; }
    Task<CheckResult> RunAsync(CancellationToken cancellationToken);
}

public sealed record CheckResult(CheckStatus Status, string Message);

public enum CheckStatus
{
    Ok,
    Warning,
    Failed,
}
