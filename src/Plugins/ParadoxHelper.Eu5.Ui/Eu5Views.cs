using Avalonia.Controls;
using Avalonia.Markup.Xaml;

namespace ParadoxHelper.Eu5.Ui;

public partial class Eu5MainView : UserControl
{
    public Eu5MainView() => AvaloniaXamlLoader.Load(this);
}

public partial class Eu5OverlayView : UserControl
{
    public Eu5OverlayView() => AvaloniaXamlLoader.Load(this);
}
