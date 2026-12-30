using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Markdig;
using Markdig.Extensions.EmphasisExtras;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;
using MarkView.Avalonia;

namespace ParadoxHelper.App.Views;

/// <summary>
/// Shows an agent answer as formatted Markdown. The text is untrusted: HTML stays literal, images are links,
/// and only <c>http</c>/<c>https</c> links open, on a click or Enter.
/// </summary>
internal sealed class AnswerView : MarkdownViewer
{
    public static readonly StyledProperty<string?> TextProperty =
        AvaloniaProperty.Register<AnswerView, string?>(nameof(Text));
    public static readonly StyledProperty<bool> IsCompleteProperty =
        AvaloniaProperty.Register<AnswerView, bool>(nameof(IsComplete));
    public static readonly RoutedEvent<RoutedEventArgs> RenderedEvent =
        RoutedEvent.Register<AnswerView, RoutedEventArgs>("Rendered", RoutingStrategies.Bubble);

    private static readonly MarkdownPipeline AnswerPipeline = CreatePipeline();

    private MarkdownStreamingSession? stream;
    private int streamed;
    private int announced;

    public AnswerView()
    {
        Pipeline = AnswerPipeline;
        UrlTransform = AllowWebLinks;
        WrapCodeBlockLines = true;
        Extensions.Add(new ScrollableTables());
        // The library writes the HTML flavor without the URL rules above.
        IsHtmlCopyEnabled = false;
        ScrollableTables.KeepPointerInBars(this);
        // The transcript scrolls; an answer takes its full height.
        ScrollViewer.SetVerticalScrollBarVisibility(this, ScrollBarVisibility.Disabled);
    }

    // A link focus stop lies over its text, outside the table that clips it, so the table does not follow focus itself.
    protected override void OnGotFocus(FocusChangedEventArgs e)
    {
        base.OnGotFocus(e);
        if (e.Source is not Control focused || focused == this) return;
        // The stop is placed by layout, which a new answer may still await.
        UpdateLayout();
        foreach (var table in this.GetVisualDescendants().OfType<ScrollableTables.TableScroller>())
            if (focused.TranslatePoint(default, table) is { } at && at.Y >= 0 && at.Y < table.Bounds.Height)
                table.Reveal(at.X, at.X + focused.Bounds.Width);
    }

    public string? Text { get => GetValue(TextProperty); set => SetValue(TextProperty, value); }
    public bool IsComplete { get => GetValue(IsCompleteProperty); set => SetValue(IsCompleteProperty, value); }

    // A null result drops the URL: an image is never loaded, a link stays plain text.
    private static string? AllowWebLinks(string url, MarkdownUrlKind kind) =>
        kind == MarkdownUrlKind.Link && Uri.TryCreate(url, UriKind.Absolute, out var uri) &&
        (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps) ? url : null;

    private static MarkdownPipeline CreatePipeline()
    {
        var builder = new MarkdownPipelineBuilder()
            .DisableHtml()
            .UsePipeTables()
            .UseTaskLists()
            .UseAutoLinks()
            .UseEmphasisExtras(EmphasisExtraOptions.Strikethrough)
            .UseSoftlineBreakAsHardlineBreak();
        builder.DocumentProcessed += ReplaceImages;
        return builder.Build();
    }

    // No image reaches the renderer: nothing to load, and no size hint for it to choke on.
    private static void ReplaceImages(MarkdownDocument document)
    {
        foreach (var image in document.Descendants<LinkInline>().Where(link => link.IsImage).ToList())
        {
            if (image.FirstChild is null) image.AppendChild(new LiteralInline(image.Url ?? ""));
            var parent = image.Parent;
            while (parent is not null and not LinkInline) parent = parent.Parent;
            if (parent is null)
            {
                image.IsImage = false;
                continue;
            }
            // A link cannot hold a link: only the text stays.
            while (image.FirstChild is { } child)
            {
                child.Remove();
                image.InsertBefore(child);
            }
            image.Remove();
        }
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == TextProperty || change.Property == IsCompleteProperty) ShowText();
    }

    private void ShowText()
    {
        var text = Text ?? "";
        // A view being dropped loses its line, and with it the text.
        if (stream is not null && text.Length < streamed)
        {
            stream.Complete();
            stream = null;
        }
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
            stream.Updated += (_, _) =>
            {
                // The closing update of a stream usually adds nothing to scroll to.
                if (Markdown!.Length == announced) return;
                announced = Markdown.Length;
                RaiseEvent(new RoutedEventArgs(RenderedEvent));
            };
            streamed = 0;
            announced = 0;
        }
        stream.Append(text.AsSpan(streamed));
        streamed = text.Length;
        if (!IsComplete) return;
        stream.Complete();
        stream = null;
    }
}
