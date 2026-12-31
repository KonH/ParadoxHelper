using Avalonia.Controls;
using ParadoxHelper.Core;

namespace ParadoxHelper.Ui;

/// <summary>UI half of a game plugin; receives the core plugin instance created by the host.</summary>
public interface IGameUi
{
    string GameId { get; }
    Control CreateMainView(IGamePlugin game, IGameUiContext context);
    Control? CreateOverlayView(IGamePlugin game, IGameUiContext context);
}

public interface IGameUiContext
{
    /// <summary>May be called from any thread. Marshals to the UI thread, opens chat and starts a turn without changing the user's draft.</summary>
    /// <exception cref="InvalidOperationException">The current session is busy, or an agent must be set up first.</exception>
    Task SendToAgentAsync(string prompt) => SendToAgentAsync(prompt, newSession: false);

    /// <summary>Opens chat and starts a turn, optionally creating a new conversation first.</summary>
    Task SendToAgentAsync(string prompt, bool newSession);
}
