using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Markdig;
using Markdig.Extensions.EmphasisExtras;
using MarkView.Avalonia;

namespace ParadoxHelper.App.Views;

/// <summary>
/// Shows an agent answer as formatted Markdown. The text is untrusted: HTML stays literal, nothing is loaded
/// and only <c>http</c>/<c>https</c> links open, on a click.
/// </summary>
internal sealed class AnswerView : MarkdownViewer
{
    public static readonly StyledProperty<string?> TextProperty =
        AvaloniaProperty.Register<AnswerView, string?>(nameof(Text));
    public static readonly StyledProperty<bool> IsCompleteProperty =
        AvaloniaProperty.Register<AnswerView, bool>(nameof(IsComplete));
    public static readonly RoutedEvent<RoutedEventArgs> RenderedEvent =
        RoutedEvent.Register<AnswerView, RoutedEventArgs>("Rendered", RoutingStrategies.Bubble);

    private static readonly MarkdownPipeline AnswerPipeline = new MarkdownPipelineBuilder()
        .DisableHtml()
        .UsePipeTables()
        .UseTaskLists()
        .UseAutoLinks()
        .UseEmphasisExtras(EmphasisExtraOptions.Strikethrough)
        .UseSoftlineBreakAsHardlineBreak()
        .Build();

    private MarkdownStreamingSession? stream;
    private int streamed;

    public AnswerView()
    {
        Pipeline = AnswerPipeline;
        UrlTransform = AllowWebLinks;
        WrapCodeBlockLines = true;
        // The transcript scrolls; an answer takes its full height.
        ScrollViewer.SetVerticalScrollBarVisibility(this, ScrollBarVisibility.Disabled);
    }

    public string? Text { get => GetValue(TextProperty); set => SetValue(TextProperty, value); }
    public bool IsComplete { get => GetValue(IsCompleteProperty); set => SetValue(IsCompleteProperty, value); }

    // A null result drops the URL: an image is never loaded, a link stays plain text.
    private static string? AllowWebLinks(string url, MarkdownUrlKind kind) =>
        kind == MarkdownUrlKind.Link && Uri.TryCreate(url, UriKind.Absolute, out var uri) &&
        (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps) ? url : null;

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == TextProperty || change.Property == IsCompleteProperty) ShowText();
    }

    private void ShowText()
    {
        var text = Text ?? "";
        // The viewer ends a stream by itself when something else makes it render again.
        if (stream is { IsCompleted: true }) stream = null;
        if (stream is null)
        {
            if (IsComplete)
            {
                Markdown = text;
                return;
            }
            if (text.Length == 0) return;
            Markdown = "";
            stream = BeginStreaming();
            stream.Updated += (_, _) => RaiseEvent(new RoutedEventArgs(RenderedEvent));
            streamed = 0;
        }
        stream.Append(text.AsSpan(streamed));
        streamed = text.Length;
        if (!IsComplete) return;
        stream.Complete();
        stream = null;
    }
}
