using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;

namespace ParadoxHelper.Eu5.Ui;

public partial class Eu5MainView : UserControl
{
    public Eu5MainView() => AvaloniaXamlLoader.Load(this);

    private async void OnCopyErrorClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not Eu5Session session)
        {
            return;
        }

        var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
        session.CopyErrorStatus = await Eu5ErrorClipboard.CopyAsync(clipboard, session.VisibleErrorText);
    }
}

public partial class Eu5OverlayView : UserControl
{
    public Eu5OverlayView() => AvaloniaXamlLoader.Load(this);
}
