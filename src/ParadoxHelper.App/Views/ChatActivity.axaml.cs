using Avalonia;
using Avalonia.Controls;

namespace ParadoxHelper.App.Views;

public partial class ChatActivity : UserControl
{
    public static readonly StyledProperty<bool> BusyProperty = AvaloniaProperty.Register<ChatActivity, bool>(nameof(Busy));
    public static readonly StyledProperty<bool> UnreadProperty = AvaloniaProperty.Register<ChatActivity, bool>(nameof(Unread));

    public bool Busy { get => GetValue(BusyProperty); set => SetValue(BusyProperty, value); }
    public bool Unread { get => GetValue(UnreadProperty); set => SetValue(UnreadProperty, value); }

    public ChatActivity() => InitializeComponent();
}
