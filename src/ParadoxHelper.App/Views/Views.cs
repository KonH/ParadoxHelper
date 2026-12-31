using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ParadoxHelper.App.Overlay;
using ParadoxHelper.App.ViewModels;

namespace ParadoxHelper.App.Views;

public partial class ChatView : UserControl
{
    private ChatViewModel? model;
    private System.Collections.ObjectModel.ObservableCollection<ChatLine>? lines;
    private readonly HashSet<ChatLine> watchedLines = [];
    private readonly ScrollViewer transcript;
    private readonly TextBlock dots;
    private readonly DispatcherTimer dotTimer = new() { Interval = TimeSpan.FromMilliseconds(400) };
    private bool attached;
    private bool scrollQueued;
    private bool showUnread;

    public ChatView()
    {
        AvaloniaXamlLoader.Load(this);
        transcript = this.FindControl<ScrollViewer>("Transcript")!;
        dots = this.FindControl<TextBlock>("WaitingDots")!;
        dotTimer.Tick += (_, _) => dots.Text = dots.Text switch { "." => "..", ".." => "...", _ => "." };
        dots.PropertyChanged += (_, args) =>
        {
            if (args.Property == IsVisibleProperty) UpdateDots();
        };
        AttachedToVisualTree += (_, _) => { attached = true; WatchModel(); UpdateDots(); };
        DetachedFromVisualTree += (_, _) => { attached = false; WatchModel(); UpdateDots(); };
        DataContextChanged += (_, _) => WatchModel();
        AddHandler(AnswerView.RenderedEvent, (_, _) => QueueScroll());
    }

    private void UpdateDots()
    {
        if (attached && dots.IsVisible)
        {
            if (!dotTimer.IsEnabled) dots.Text = ".";
            dotTimer.Start();
        }
        else dotTimer.Stop();
    }

    private void WatchModel()
    {
        if (model is not null) model.PropertyChanged -= OnModelChanged;
        model = attached ? DataContext as ChatViewModel : null;
        if (model is not null) model.PropertyChanged += OnModelChanged;
        WatchTranscript();
    }

    private void OnModelChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs args)
    {
        if (args.PropertyName == nameof(ChatViewModel.Lines)) WatchTranscript();
    }

    private void WatchTranscript()
    {
        if (lines is not null) lines.CollectionChanged -= OnLinesChanged;
        lines = model?.Lines;
        if (lines is not null) lines.CollectionChanged += OnLinesChanged;
        WatchLines();
        showUnread = lines?.Any(line => line.StartsUnread) == true;
        QueueScroll(force: true);
    }

    private void OnLinesChanged(object? sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs args)
    {
        WatchLines();
        var sent = args.NewItems?.OfType<ChatLine>().Any(line => line.IsUser) == true;
        if (sent) showUnread = false;
        QueueScroll(force: sent);
    }

    private void OnLineChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs args)
    {
        if (args.PropertyName == nameof(ChatLine.Text)) QueueScroll();
    }

    private void WatchLines()
    {
        foreach (var line in watchedLines) line.PropertyChanged -= OnLineChanged;
        watchedLines.Clear();
        if (lines is not null)
            foreach (var line in lines)
            {
                line.PropertyChanged += OnLineChanged;
                watchedLines.Add(line);
            }
    }

    private void QueueScroll(bool force = false)
    {
        if (!attached || scrollQueued || (!force && transcript.Offset.Y + 12 < transcript.ScrollBarMaximum.Y)) return;
        scrollQueued = true;
        Dispatcher.UIThread.Post(() =>
        {
            scrollQueued = false;
            if (!attached) return;
            UpdateLayout();
            var divider = showUnread
                ? this.GetVisualDescendants().OfType<Grid>().FirstOrDefault(grid => grid.Name == "UnreadDivider" && grid.IsVisible)
                : null;
            showUnread = false;
            if (divider?.TranslatePoint(default, transcript) is { } point)
                transcript.Offset = new(0, transcript.Offset.Y + point.Y);
            else transcript.ScrollToEnd();
        }, DispatcherPriority.Background);
    }
}

public partial class DiagnosticsView : UserControl
{
    public DiagnosticsView() => AvaloniaXamlLoader.Load(this);
}

public partial class SettingsView : UserControl
{
    public SettingsView()
    {
        AvaloniaXamlLoader.Load(this);
        AddHandler(KeyDownEvent, OnHotkeyKeyDown, handledEventsToo: true);
    }

    private void OnHotkeyKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Source is not TextBox box || box.DataContext is not HotkeySettingRow row) return;
        if (e.Key is Key.LeftCtrl or Key.RightCtrl or Key.LeftShift or Key.RightShift
            or Key.LeftAlt or Key.RightAlt or Key.LWin or Key.RWin)
            return;

        e.Handled = true;
        if (!TryFormatCapture(e.KeyModifiers, e.Key, out var captured, out var error))
        {
            row.Error = error;
            return;
        }

        row.ApplyCapture(captured!);
    }

    internal static bool TryFormatCapture(KeyModifiers modifiers, Key key, out string? captured, out string? error)
    {
        captured = null;
        uint mods = 0;
        if (modifiers.HasFlag(KeyModifiers.Control)) mods |= 0x0002;
        if (modifiers.HasFlag(KeyModifiers.Shift)) mods |= 0x0004;
        if (modifiers.HasFlag(KeyModifiers.Alt)) mods |= 0x0001;
        if (modifiers.HasFlag(KeyModifiers.Meta)) mods |= 0x0008;
        if ((mods & (0x0002 | 0x0001 | 0x0008)) == 0)
        {
            error = "Hotkey must include Ctrl, Alt, or Win.";
            return false;
        }

        if (!TryVirtualKey(key, out var virtualKey))
        {
            error = $"Unknown key: {key}";
            return false;
        }

        captured = HotkeyParser.Format(mods, virtualKey);
        error = null;
        return true;
    }

    private static bool TryVirtualKey(Key key, out uint virtualKey)
    {
        virtualKey = key switch
        {
            >= Key.A and <= Key.Z => (uint)('A' + (key - Key.A)),
            >= Key.D0 and <= Key.D9 => (uint)('0' + (key - Key.D0)),
            >= Key.F1 and <= Key.F12 => (uint)(0x70 + (key - Key.F1)),
            Key.Space => 0x20,
            Key.Tab => 0x09,
            Key.Escape => 0x1B,
            _ => 0
        };
        return virtualKey != 0;
    }
}
