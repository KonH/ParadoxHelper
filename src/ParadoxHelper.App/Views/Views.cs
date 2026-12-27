using Avalonia.Controls;
using Avalonia.Markup.Xaml;

namespace ParadoxHelper.App.Views;

public partial class ChatView : UserControl
{
    public ChatView() => AvaloniaXamlLoader.Load(this);
}

public partial class DiagnosticsView : UserControl
{
    public DiagnosticsView() => AvaloniaXamlLoader.Load(this);
}

public partial class SettingsView : UserControl
{
    public SettingsView() => AvaloniaXamlLoader.Load(this);
}
