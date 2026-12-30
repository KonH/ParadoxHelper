using System.Diagnostics;
using System.Text.Json;
using ParadoxHelper.Core.Agents;
using ParadoxHelper.Core.Diagnostics;

namespace ParadoxHelper.Agents.Codex;

internal sealed class CodexVersionCheck(Func<IReadOnlyList<string>, ProcessStartInfo> command) : IConnectionCheck
{
    public string Name => "Codex CLI";

    public async Task<CheckResult> RunAsync(CancellationToken cancellationToken)
    {
        try { return new(CheckStatus.Ok, (await AgentProcess.RunAsync("Codex", command(["--version"]), cancellationToken)).Trim()); }
        catch (Exception exception) when (exception is not OperationCanceledException) { return new(CheckStatus.Failed, exception.Message); }
    }
}

/// <summary>Asks app-server instead of <c>codex login status</c>: a custom model provider needs no Codex login.</summary>
internal sealed class CodexLoginCheck(Func<IReadOnlyList<string>, ProcessStartInfo> command) : IConnectionCheck
{
    public string Name => "Codex authentication";

    public async Task<CheckResult> RunAsync(CancellationToken cancellationToken)
    {
        try
        {
            await using var client = new AppServerClient(command(CodexCommands.AppServerArguments));
            await client.InitializeAsync(cancellationToken);
            var result = await client.CallAsync("account/read", new { }, cancellationToken);
            if (result.GetProperty("account").ValueKind != JsonValueKind.Null) return new(CheckStatus.Ok, "Codex is signed in.");
            return result.GetProperty("requiresOpenaiAuth").GetBoolean()
                ? new(CheckStatus.Failed, "Codex is not signed in. Run codex login.")
                : new(CheckStatus.Ok, "The configured model provider needs no Codex login.");
        }
        catch (Exception exception) when (exception is not OperationCanceledException) { return new(CheckStatus.Failed, exception.Message); }
    }
}
