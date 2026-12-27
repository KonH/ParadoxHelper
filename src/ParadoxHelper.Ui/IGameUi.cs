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
    Task SendToAgentAsync(string prompt);
}
