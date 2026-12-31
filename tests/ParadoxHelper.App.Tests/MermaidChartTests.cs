using System.Net;
using System.Net.Sockets;
using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Input.Raw;
using Avalonia.Interactivity;
using Avalonia.Styling;
using Avalonia.Svg.Skia;
using Avalonia.VisualTree;
using MarkView.Avalonia;
using ParadoxHelper.App.Views;
using SkiaSharp;

namespace ParadoxHelper.App.Tests;

public sealed class MermaidChartTests : IDisposable
{
    private const string Pie = """
        ```mermaid
        pie showData
            title Income by source
            "Taxes" : 42
            "Trade" : 18
        ```
        """;

    private const string Bars = """
        ```mermaid
        xychart-beta
            title "Treasury"
            x-axis [1444, 1450, 1456]
            y-axis "Ducats" 0 --> 300
            bar [120, 180, 240]
            line [120, 180, 240]
        ```
        """;

    private readonly string root = Directory.CreateTempSubdirectory("paradox-mermaid-").FullName;

    [AvaloniaFact]
    public async Task APieChartAndABarChartAreDrawn()
    {
        await using var chat = await ChatHost.StartAsync(root);
        await chat.AnswerAsync(Pie + "\n\n" + Bars);

        var charts = await ChartsAsync(chat);
        Assert.Equal(2, charts.Count);
        Assert.All(charts, chart => Assert.True(PaintedPixels(chart) > 100, "The chart is blank."));
        Assert.All(charts, chart => Assert.InRange(chart.Bounds.Width, 1, chat.Answers.Single().Bounds.Width));
    }

    [AvaloniaFact]
    public async Task EveryAdvisorExampleDrawsInTheChat()
    {
        var repository = new DirectoryInfo(AppContext.BaseDirectory);
        while (repository is not null && !File.Exists(Path.Combine(repository.FullName, "ParadoxHelper.slnx")))
            repository = repository.Parent;
        Assert.NotNull(repository);
        var examples = Directory.EnumerateFiles(Path.Combine(repository.FullName, "skills", "shared", "eu5-advisor"), "*.md", SearchOption.AllDirectories)
            .SelectMany(path => Regex.Matches(File.ReadAllText(path), @"(?ms)^```mermaid\r?\n.*?^```(?=\r?$)"))
            .Select(match => match.Value).ToArray();
        Assert.NotEmpty(examples);

        await using var chat = await ChatHost.StartAsync(root);
        await chat.AnswerAsync(string.Join("\n\n", examples));
        var charts = await ChartsAsync(chat);
        Assert.Equal(examples.Length, charts.Count);
        Assert.All(charts, chart => Assert.True(PaintedPixels(chart) > 100));
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task FlowchartDrawsInBothThemesWithoutOpeningLinks(bool dark)
    {
        var app = Application.Current!;
        var previousTheme = app.RequestedThemeVariant;
        try
        {
            app.RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light;
            await CheckFlowchartAsync();
        }
        finally
        {
            app.RequestedThemeVariant = previousTheme;
        }
    }

    private async Task CheckFlowchartAsync()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var url = $"http://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}/chart";
        await using var chat = await ChatHost.StartAsync(root);
        var opened = false;
        chat.Window.AddHandler(MarkdownViewer.LinkClickedEvent, (_, args) =>
        {
            opened = true;
            args.Handled = true;
        });
        await chat.AnswerAsync($"""
            ```mermaid
            flowchart LR
                A["Казна"] --> B["貿易"] --> C["{url}"]
            ```
            """);

        var chart = Assert.Single(await ChartsAsync(chat));
        Assert.True(PaintedPixels(chart) > 100);
        Assert.InRange(chart.Bounds.Width, 1, chat.Answers.Single().Bounds.Width);
        Assert.InRange(chart.Bounds.Height, 1, chart.Source!.Size.Height);
        var point = chart.TranslatePoint(new Point(chart.Bounds.Width / 2, chart.Bounds.Height / 2), chat.Window)!.Value;
        chat.Window.MouseDown(point, MouseButton.Left);
        chat.Window.MouseUp(point, MouseButton.Left);
        Assert.False(opened);
        await chat.AnswerAsync($"```mermaid\nflowchart LR\n    A --> B\n    click A \"{url}\"\n```");
        var rejected = chat.Answers.Last();
        await WaitForAsync(() => ShownText(rejected).Contains("Mermaid render error", StringComparison.Ordinal));
        Assert.Contains("Mermaid render error", ShownText(rejected));
        Assert.False(listener.Pending());
    }

    [AvaloniaTheory]
    [InlineData("\n")]
    [InlineData("\r\n")]
    [InlineData("\r")]
    public async Task FenceDrawsOnlyAfterClosingAndSourceCanBeCopied(string newline)
    {
        await using var chat = await ChatHost.StartAsync(root);
        var turn = chat.Send();
        await chat.DeltaAsync("Income rose.\n\n");
        var answer = chat.Answers.Single();
        foreach (var piece in Pie[..^3].ReplaceLineEndings(newline).Chunk(5)) await chat.DeltaAsync(new string(piece));

        Assert.Empty(ChartBorders(chat));
        Assert.Contains("Trade", ShownText(answer));
        TextBlock Verdict()
        {
            var blocks = answer.GetVisualDescendants().OfType<TextBlock>().ToList();
            var verdict = blocks.SingleOrDefault(block => (block.Text ?? block.Inlines?.Text)?.Contains("Income rose.", StringComparison.Ordinal) == true);
            Assert.True(verdict is not null, $"Markdown: {answer.Markdown}\nVisible: {ShownText(answer)}");
            return verdict;
        }
        var verdict = Verdict();
        var verdictPosition = verdict.TranslatePoint(default, chat.Window);
        Assert.NotNull(verdictPosition);
        await chat.DeltaAsync("```" + newline);
        Assert.Single(await ChartsAsync(chat));
        Assert.Equal(verdictPosition, Verdict().TranslatePoint(default, chat.Window));
        await chat.DeltaAsync("\nSave again next month.");
        await chat.EndTurnAsync(turn);

        answer.Focus();
        chat.Window.KeyPressQwerty(PhysicalKey.A, RawInputModifiers.Control);
        chat.Window.KeyPressQwerty(PhysicalKey.C, RawInputModifiers.Control);
        var copied = await chat.Window.Clipboard!.TryGetTextAsync();
        Assert.Contains("pie showData", copied);
        Assert.Contains("\"Trade\" : 18", copied);
        Assert.Contains("Save again next month.", copied);
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task UnclosedChartRemainsCodeWhenTheTurnEnds(bool oversized)
    {
        await using var chat = await ChatHost.StartAsync(root);
        var source = Pie[..^3];
        if (oversized) source += $"    \"{new string('x', 8_001)}\" : 10\n";
        await chat.AnswerAsync(source);
        var answer = chat.Answers.Single();
        Assert.Empty(ChartBorders(chat));
        Assert.Contains(oversized ? "too large to draw" : "missing its closing fence", ShownText(answer));
        Assert.Contains("Trade", ShownText(answer));
    }

    [AvaloniaFact]
    public async Task OrdinaryFenceKeepsCommonMarkIndentation()
    {
        await using var chat = await ChatHost.StartAsync(root);
        await chat.AnswerAsync("  ```text\n  unindented\n    indented\n  ```");
        var shown = ShownText(chat.Answers.Single());
        Assert.Equal("unindented\n  indented", shown);
    }

    [AvaloniaFact]
    public async Task AClosingFenceAfterOvernestedMarkdownDoesNotInterruptTheTurn()
    {
        await using var chat = await ChatHost.StartAsync(root);
        await chat.AnswerAsync(new string('>', 200) + "Too deep\n\n", Pie[..^3], "```\n", "\nAfter the chart.");
        Assert.Contains("Too deep", ShownText(chat.Answers.Single()));
        Assert.Contains("After the chart.", ShownText(chat.Answers.Single()));
    }

    [AvaloniaFact]
    public async Task InvalidChartNoteAndSourceWrapInANarrowChat()
    {
        await using var chat = await ChatHost.StartAsync(root);
        chat.Window.Width = 420;
        var source = new string('x', 450) + " end of source";
        await chat.AnswerAsync($"```mermaid\n{source}\n```");
        var answer = chat.Answers.Single();
        await WaitForAsync(() => ShownText(answer).Contains("Mermaid render error", StringComparison.Ordinal));
        chat.Window.UpdateLayout();
        var fallback = Assert.Single(answer.GetVisualDescendants().OfType<Border>(),
            border => border.Classes.Contains("markdown-mermaid-fallback"));
        var blocks = fallback.GetVisualDescendants().OfType<TextBlock>().ToArray();
        Assert.Equal(2, blocks.Length);
        Assert.Contains("end of source", blocks[1].Text);
        Assert.All(blocks, block => Assert.InRange(block.Bounds.Width, 1, fallback.Bounds.Width));
        Assert.True(blocks[1].Bounds.Height > blocks[1].FontSize * 2);
    }

    [AvaloniaFact]
    public async Task AChartThatNeverGetsAnImageShowsItsSource()
    {
        await using var chat = await ChatHost.StartAsync(root);
        await chat.AnswerAsync(Pie);
        var image = Assert.Single(await ChartsAsync(chat));
        var border = Assert.IsType<Border>(image.Parent);
        image.Source = null;
        border.RaiseEvent(new RoutedEventArgs(Control.LoadedEvent));
        await WaitForAsync(() => border.Classes.Contains("markdown-mermaid-fallback"), TimeSpan.FromSeconds(8));
        var shown = ShownText(chat.Answers.Single());
        Assert.Contains("Mermaid rendering timed out", shown);
        Assert.Contains("Trade", shown);
    }

    [AvaloniaTheory]
    [InlineData("unknownChart", "unknownChart", "Mermaid render error")]
    [InlineData("flowchart LR\n    A[", "A[", "Mermaid render error")]
    [InlineData("lines", "Node 101", "This chart is too large")]
    [InlineData("characters", "Last label", "This chart is too large")]
    public async Task RejectedChartShowsItsSourceAndANote(string source, string marker, string note)
    {
        source = source switch
        {
            "lines" => "flowchart LR\n" + string.Join('\n', Enumerable.Range(1, 101).Select(i => $"    A{i}[Node {i}]")),
            "characters" => $"flowchart LR\n    A[{new string('x', 8_001)} Last label]",
            _ => source,
        };
        await using var chat = await ChatHost.StartAsync(root);
        await chat.AnswerAsync($"```mermaid\n{source}\n```\n\nAfter the chart.");
        var answer = chat.Answers.Single();
        await WaitForAsync(() => ShownText(answer).Contains(marker, StringComparison.Ordinal));
        var shown = ShownText(answer);
        Assert.Contains(marker, shown);
        Assert.Contains("After the chart.", shown);
        Assert.Contains(note, shown);
        Assert.Empty(answer.GetVisualDescendants().OfType<Image>());
    }

    public void Dispose() => Directory.Delete(root, true);

    private static async Task WaitForAsync(Func<bool> condition, TimeSpan? duration = null)
    {
        using var timeout = new CancellationTokenSource(duration ?? TimeSpan.FromSeconds(30));
        while (!condition() && !timeout.IsCancellationRequested)
            await Task.Delay(20);
    }

    private static async Task<List<Image>> ChartsAsync(ChatHost chat)
    {
        await WaitForAsync(() => ChartBorders(chat).Any() && ChartBorders(chat).All(border => border.Child is Image { Source: not null }));
        chat.Window.UpdateLayout();
        Assert.True(ChartBorders(chat).Any(), $"No chart was drawn. Visible: {ShownText(chat.Answers.Single())}");
        return ChartBorders(chat).Select(border => Assert.IsType<Image>(border.Child)).ToList();
    }

    private static IEnumerable<Border> ChartBorders(ChatHost chat) =>
        chat.Answers.Single().GetVisualDescendants().OfType<Border>().Where(border => border.Classes.Contains("markdown-mermaid"));

    private static string ShownText(MarkdownViewer answer) => string.Join('\n',
        answer.GetVisualDescendants().OfType<TextBlock>().Select(block => block.Text ?? block.Inlines?.Text));

    private static int PaintedPixels(Image chart)
    {
        var picture = Assert.IsType<SvgImage>(chart.Source).Source!.Picture!;
        var bounds = picture.CullRect;
        using var surface = SKSurface.Create(new SKImageInfo((int)Math.Ceiling(bounds.Width), (int)Math.Ceiling(bounds.Height)));
        var background = new SKColor(18, 18, 27);
        surface.Canvas.Clear(background);
        surface.Canvas.DrawPicture(picture, -bounds.Left, -bounds.Top);
        using var pixels = surface.Snapshot();
        using var bitmap = SKBitmap.FromImage(pixels);
        return Enumerable.Range(0, bitmap.Height).Sum(y => Enumerable.Range(0, bitmap.Width).Count(x => bitmap.GetPixel(x, y) != background));
    }
}
