using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using ParadoxHelper.App.Settings;
using ParadoxHelper.Core.Agents;

namespace ParadoxHelper.App.ViewModels;

public sealed partial class ChatSession : ObservableObject
{
    private ChatLine? unreadStart;

    internal ChatSession(int number) => Title = $"Session {number}";

    public string Title { get; }
    public ObservableCollection<ChatLine> Lines { get; } = [];
    [ObservableProperty] private bool isBusy;
    [ObservableProperty] private bool hasUnread;

    internal IAgentSession? Connection { get; set; }
    internal SessionSetup? Setup { get; set; }
    internal string? Workspace { get; set; }
    internal string? PendingPrompt { get; set; }
    internal CancellationTokenSource? TurnCancellation { get; set; }
    internal TaskCompletionSource? TurnCompleted { get; set; }

    internal void MarkUnread(ChatLine line)
    {
        if (HasUnread) return;
        if (unreadStart is not null) unreadStart.StartsUnread = false;
        unreadStart = line;
        line.StartsUnread = true;
        HasUnread = true;
    }

    internal void MarkRead() => HasUnread = false;

    internal void ClearReadMarker()
    {
        if (HasUnread || unreadStart is null) return;
        unreadStart.StartsUnread = false;
        unreadStart = null;
    }

    internal async Task CloseAsync()
    {
        if (Connection is not null)
        {
            await Connection.DisposeAsync();
            Connection = null;
        }
        if (Workspace is not null && Directory.Exists(Workspace))
        {
            Directory.Delete(Workspace, recursive: true);
            Workspace = null;
        }
        Setup = null;
    }
}

internal sealed record SessionSetup(string AgentId, AgentChoice Choice, string? Language, string Description)
{
    public bool Matches(string? agentId, AgentChoice choice, string? language) =>
        AgentId == agentId && Choice == choice && Language == language;
}
