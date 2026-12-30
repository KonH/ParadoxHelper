using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using ParadoxHelper.App.Overlay;
using ParadoxHelper.App.ViewModels;

namespace ParadoxHelper.App.Views;

public partial class ChatView : UserControl
{
    private ChatViewModel? model;
    private readonly HashSet<ChatLine> watchedLines = [];
    private bool attached;
    private bool scrollQueued;

    public ChatView()
    {
        AvaloniaXamlLoader.Load(this);
        AttachedToVisualTree += (_, _) => { attached = true; WatchModel(); };
        DetachedFromVisualTree += (_, _) => { attached = false; WatchModel(); };
        DataContextChanged += (_, _) => WatchModel();
        // Answers are rendered after their text changes, so the end moves once more.
        AddHandler(AnswerView.RenderedEvent, (_, _) => QueueScroll());
    }

    private void WatchModel()
    {
        if (model is not null) model.Lines.CollectionChanged -= OnLinesChanged;
        foreach (var line in watchedLines) line.PropertyChanged -= OnLineChanged;
        watchedLines.Clear();
        model = attached ? DataContext as ChatViewModel : null;
        if (model is null) return;
        model.Lines.CollectionChanged += OnLinesChanged;
        WatchLines();
    }

    private void OnLinesChanged(object? sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs args) => WatchLines();
    private void OnLineChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs args)
    {
        // The end of an answer must not move a reader who scrolled up.
        if (args.PropertyName == nameof(ChatLine.Text)) QueueScroll();
    }

    private void WatchLines()
    {
        foreach (var line in watchedLines) line.PropertyChanged -= OnLineChanged;
        watchedLines.Clear();
        if (model is not null)
            foreach (var line in model.Lines)
            {
                line.PropertyChanged += OnLineChanged;
                watchedLines.Add(line);
            }
        QueueScroll();
    }

    private void QueueScroll()
    {
        if (scrollQueued) return;
        scrollQueued = true;
        Dispatcher.UIThread.Post(() =>
        {
            scrollQueued = false;
            if (!attached) return;
            UpdateLayout();
            this.FindControl<ScrollViewer>("Transcript")!.ScrollToEnd();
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

        row.ApplyCapture(captured);
        if (DataContext is SettingsViewModel model)
            ValidateHotkeyDuplicates(model, row);
    }

    private static void ValidateHotkeyDuplicates(SettingsViewModel model, HotkeySettingRow changed)
    {
        if (changed.Error is not null) return;
        var parsed = HotkeyParser.TryParse(changed.Combination);
        if (!parsed.Success) return;
        var canonical = HotkeyParser.Format(parsed.Modifiers, parsed.VirtualKey);
        foreach (var row in model.Hotkeys)
        {
            if (ReferenceEquals(row, changed) || row.Error is not null) continue;
            var other = HotkeyParser.TryParse(row.Combination);
            if (other.Success && HotkeyParser.Format(other.Modifiers, other.VirtualKey) == canonical)
            {
                changed.Error = $"Hotkey {canonical} is already used by {row.Label}.";
                return;
            }
        }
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
