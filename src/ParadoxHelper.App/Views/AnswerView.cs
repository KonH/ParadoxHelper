using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Markdig;
using Markdig.Extensions.EmphasisExtras;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;
using MarkView.Avalonia;

namespace ParadoxHelper.App.Views;

/// <summary>
/// Shows an agent answer as formatted Markdown. The text is untrusted: HTML stays literal, images are links,
/// and only <c>http</c>/<c>https</c> links open, on a click or Enter. A <c>mermaid</c> block is drawn as a chart
/// without links or actions; one that fails to draw, or is too large, stays as its source.
/// </summary>
internal sealed class AnswerView : MarkdownViewer
{
    public static readonly StyledProperty<string?> TextProperty =
        AvaloniaProperty.Register<AnswerView, string?>(nameof(Text));
    public static readonly StyledProperty<bool> IsCompleteProperty =
        AvaloniaProperty.Register<AnswerView, bool>(nameof(IsComplete));
    public static readonly RoutedEvent<RoutedEventArgs> RenderedEvent =
        RoutedEvent.Register<AnswerView, RoutedEventArgs>("Rendered", RoutingStrategies.Bubble);

    // A longer chart takes seconds to lay out, and is unreadable at chat width.
    private const int MaxChartLines = 100;
    private const int MaxChartCharacters = 8_000;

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
        Extensions.AddMermaid();
        IsImageZoomEnabled = false;
        IsImageSaveEnabled = false;
        IsIncrementalRenderingEnabled = true;
        // The library writes the HTML flavor without the URL rules above.
        IsHtmlCopyEnabled = false;
        // The transcript scrolls; an answer takes its full height.
        ScrollViewer.SetVerticalScrollBarVisibility(this, ScrollBarVisibility.Disabled);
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
            .UseSoftlineBreakAsHardlineBreak()
            .EnableTrackTrivia();
        builder.DocumentProcessed += ReplaceImages;
        builder.DocumentProcessed += LimitCharts;
        return builder.Build();
    }

    private static void LimitCharts(MarkdownDocument document)
    {
        foreach (var chart in document.Descendants<FencedCodeBlock>()
                     .Where(block => string.Equals(block.Info, "mermaid", StringComparison.OrdinalIgnoreCase) &&
                         (block.Lines.Count > MaxChartLines || block.Span.Length > MaxChartCharacters)).ToList())
        {
            chart.Info = "text";
            var note = new ParagraphBlock
            {
                Inline = new ContainerInline(),
                Span = new SourceSpan(chart.Span.Start, chart.Span.Start),
            };
            note.Inline.AppendChild(new LiteralInline("This chart is too large to draw. Its source follows."));
            var parent = chart.Parent!;
            parent.Insert(parent.IndexOf(chart), note);
        }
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
            if (Markdown is null || Markdown.Length != streamed || !text.AsSpan().StartsWith(Markdown.AsSpan(), StringComparison.Ordinal))
                Markdown = "";
            stream = BeginStreaming();
            stream.Updated += (_, _) =>
            {
                // The closing update of a stream usually adds nothing to scroll to.
                if (Markdown!.Length == announced) return;
                announced = Markdown.Length;
                RaiseEvent(new RoutedEventArgs(RenderedEvent));
            };
            streamed = Markdown?.Length ?? 0;
            announced = streamed;
        }
        stream.Append(text.AsSpan(streamed));
        streamed = text.Length;
        if (!IsComplete && !EndsWithClosedChart(text)) return;
        stream.Complete();
        stream = null;
    }

    private static bool EndsWithClosedChart(string text)
    {
        // MarkView keeps the last block provisional until a blank line or a final update.
        if (text.Length < 4 || text[^1] != '\n') return false;
        var lineStart = text.LastIndexOf('\n', text.Length - 2) + 1;
        var line = text.AsSpan(lineStart).TrimEnd();
        if (line.Length < 3 || !(line.EndsWith("```", StringComparison.Ordinal) || line.EndsWith("~~~", StringComparison.Ordinal)))
            return false;

        return Markdig.Markdown.Parse(text, AnswerPipeline).Descendants<FencedCodeBlock>().Any(block =>
            string.Equals(block.Info, "mermaid", StringComparison.OrdinalIgnoreCase) &&
            block.ClosingFencedCharCount >= block.OpeningFencedCharCount && block.Span.End >= lineStart);
    }
}
