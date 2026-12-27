using Avalonia.Controls;
using ParadoxHelper.Core;
using ParadoxHelper.Ui;

namespace ParadoxHelper.Eu5.Ui;

public sealed class Eu5GameUi : IGameUi
{
    private readonly object gate = new();
    private readonly Dictionary<Eu5Plugin, Eu5Session> sessions = [];

    public string GameId => "eu5";

    public Eu5Session GetSession(Eu5Plugin plugin, IGameUiContext context, Eu5SessionOptions? options = null)
    {
        lock (gate)
        {
            if (sessions.TryGetValue(plugin, out var existing)) return existing;
            var session = new Eu5Session(plugin, context, options);
            sessions[plugin] = session;
            return session;
        }
    }

    public Control CreateMainView(IGamePlugin game, IGameUiContext context)
    {
        var session = GetSession((Eu5Plugin)game, context);
        session.EnsureStarted();
        return new Eu5MainView { DataContext = session };
    }

    public Control? CreateOverlayView(IGamePlugin game, IGameUiContext context)
    {
        var session = GetSession((Eu5Plugin)game, context);
        session.EnsureStarted();
        return new Eu5OverlayView { DataContext = session };
    }
}
