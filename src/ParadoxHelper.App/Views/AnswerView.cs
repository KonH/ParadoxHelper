using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Markdig;
using Markdig.Extensions.EmphasisExtras;
using Markdig.Helpers;
using Markdig.Parsers;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;
using Mermaider.Models;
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

    private MarkdownStreamingSession? stream;
    private int streamed;
    private int announced;
    private bool endsWithClosedChart;

    static AnswerView() => Border.LoadedEvent.AddClassHandler<Border>(WatchChart);

    public AnswerView()
    {
        Pipeline = CreatePipeline();
        UrlTransform = AllowWebLinks;
        WrapCodeBlockLines = true;
        Extensions.Add(new ScrollableTables());
        Extensions.AddMermaid();
        IsImageZoomEnabled = false;
        IsImageSaveEnabled = false;
        IsIncrementalRenderingEnabled = true;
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

    private MarkdownPipeline CreatePipeline()
    {
        var builder = new MarkdownPipelineBuilder()
            .DisableHtml()
            .UsePipeTables()
            .UseTaskLists()
            .UseAutoLinks()
            .UseEmphasisExtras(EmphasisExtraOptions.Strikethrough)
            .UseSoftlineBreakAsHardlineBreak();
        builder.BlockParsers.Replace<FencedCodeBlockParser>(new ChartFenceParser());
        builder.DocumentProcessed += ReplaceImages;
        builder.DocumentProcessed += PrepareCharts;
        return builder.Build();
    }

    private void PrepareCharts(MarkdownDocument document)
    {
        endsWithClosedChart = false;
        Block tail = document;
        while (tail is ContainerBlock { Count: > 0 } container) tail = container[container.Count - 1];
        foreach (var chart in document.Descendants<FencedCodeBlock>()
                     .Where(IsChart).ToList())
        {
            var lines = chart.Lines;
            var oversized = lines.Count > MaxChartLines || Enumerable.Range(0, lines.Count)
                .Sum(index => (long)lines.Lines[index].Slice.Length + 1) > MaxChartCharacters;
            if (!oversized && chart.GetData(ChartFenceParser.ClosingLine) is NewLine closing)
            {
                endsWithClosedChart |= ReferenceEquals(tail, chart) && closing != NewLine.None;
                continue;
            }

            chart.Info = "text";
            if (!oversized && !IsComplete) continue;
            var note = new ParagraphBlock
            {
                Inline = new ContainerInline(),
                Span = new SourceSpan(chart.Span.Start, chart.Span.Start),
            };
            note.Inline.AppendChild(new LiteralInline(oversized ? "This chart is too large to draw. Its source follows."
                : "This chart is missing its closing fence. Its source follows."));
            var parent = chart.Parent!;
            parent.Insert(parent.IndexOf(chart), note);
        }
    }

    private static bool IsChart(FencedCodeBlock block) => string.Equals(block.Info, "mermaid", StringComparison.OrdinalIgnoreCase);

    private sealed class ChartFenceParser : FencedCodeBlockParser
    {
        public static readonly object ClosingLine = new();

        public override BlockState TryContinue(BlockProcessor processor, Block block)
        {
            var state = base.TryContinue(processor, block);
            if (state == BlockState.BreakDiscard && block is FencedCodeBlock fence && IsChart(fence))
                block.SetData(ClosingLine, processor.Line.NewLine);
            return state;
        }
    }

    private static void WatchChart(Border border, RoutedEventArgs args)
    {
        if (!border.Classes.Contains("markdown-mermaid") || border.Child is not Image { Source: null } image ||
            border.FindAncestorOfType<AnswerView>() is null) return;

        // MarkView leaves the image empty when Mermaider cancels its own render.
        var wait = (ResourceLimits.Default.RenderDeadline ?? TimeSpan.FromSeconds(5)) + TimeSpan.FromSeconds(1);
        DispatcherTimer.RunOnce(() =>
        {
            if (!border.IsLoaded || border.Child != image || image.Source is not null) return;
            var fallback = new StackPanel { Spacing = 4 };
            fallback.Children.Add(new TextBlock { Text = "Mermaid rendering timed out. Its source follows." });
            fallback.Children.Add(new TextBlock { Text = Avalonia.Automation.AutomationProperties.GetName(image) });
            border.Child = fallback;
            border.Classes.Remove("markdown-mermaid");
            border.Classes.Add("markdown-mermaid-fallback");
            border.Theme = null;
        }, wait);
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
            endsWithClosedChart = false;
            stream = BeginStreaming();
            stream.Updated += OnStreamUpdated;
            streamed = Markdown?.Length ?? 0;
            announced = streamed;
        }
        stream.Append(text.AsSpan(streamed));
        streamed = text.Length;
        if (!IsComplete) return;
        stream.Complete();
        stream = null;
    }

    private void OnStreamUpdated(object? sender, EventArgs args)
    {
        // MarkView keeps the last block provisional until a blank line or a final update.
        var settleChart = endsWithClosedChart;
        endsWithClosedChart = false;
        if (Markdown!.Length != announced)
        {
            announced = Markdown.Length;
            RaiseEvent(new RoutedEventArgs(RenderedEvent));
        }
        if (!settleChart || stream is not { IsCompleted: false } current || !ReferenceEquals(current, sender)) return;
        stream = null;
        current.Complete();
    }
}
