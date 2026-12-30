using Avalonia.Controls;
using ParadoxHelper.App.Hosting;
using ParadoxHelper.App.Settings;
using ParadoxHelper.Ui;

namespace ParadoxHelper.App.Overlay;

public sealed class OverlayAppService : IDisposable
{
    private readonly OverlayController _controller;
    private string? _lastApplyError;

    public OverlayAppService()
        : this(new OverlayController())
    {
    }

    internal OverlayAppService(OverlayController controller) => _controller = controller;

    public string? LastError => _controller.Error ?? _lastApplyError;

    public bool IsRunning => _controller.IsRunning;

    public void Apply(PluginHost host, IGameUiContext uiContext, AppSettings settings)
    {
        if (!settings.OverlayEnabled)
        {
            _lastApplyError = null;
            _controller.Stop();
            return;
        }

        Control? content = null;
        string? gameId = null;
        foreach (var game in host.Games)
        {
            if (game.Ui is null)
            {
                continue;
            }

            try
            {
                var view = game.Ui.CreateOverlayView(game.Plugin, uiContext);
                if (view is not null)
                {
                    content = view;
                    gameId = game.Plugin.Id;
                    break;
                }
            }
            catch (Exception exception)
            {
                _lastApplyError = exception.Message;
                _controller.Stop();
                return;
            }
        }

        if (content is null || gameId is null)
        {
            _lastApplyError = "No game plugin exposes an overlay view.";
            _controller.Stop();
            return;
        }

        var visibilityHotkey = settings.OverlayHotkeys.GetValueOrDefault("ToggleVisibility") ?? OverlayController.DefaultVisibilityHotkey;
        var interactiveHotkey = settings.OverlayHotkeys.GetValueOrDefault("ToggleInteraction") ?? OverlayController.DefaultInteractiveHotkey;
        _controller.ConfigureHotkeys(visibilityHotkey, interactiveHotkey);

        var processName = OverlayProcessNames.MapGameId(gameId);
        var startError = _controller.Start(processName, content, _controller.UserWantsVisible);
        _lastApplyError = startError;
    }

    public void Dispose() => _controller.Dispose();
}

internal static class OverlayProcessNames
{
    public static string MapGameId(string gameId) =>
        gameId switch
        {
            "eu5" => "eu5",
            _ => gameId,
        };
}