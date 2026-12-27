using Avalonia.Controls;
using ParadoxHelper.Core;
using ParadoxHelper.Ui;

namespace UiPlugin;

public sealed class TestGameUi : IGameUi
{
    public string GameId => "test-game";
    public Control CreateMainView(IGamePlugin game, IGameUiContext context) => new Control();
    public Control? CreateOverlayView(IGamePlugin game, IGameUiContext context) => null;
}
