using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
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
    private void OnLineChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs args) => QueueScroll();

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
    public SettingsView() => AvaloniaXamlLoader.Load(this);
}
