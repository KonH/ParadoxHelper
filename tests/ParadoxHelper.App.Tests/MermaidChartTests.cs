using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Avalonia.Svg.Skia;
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

    public void Dispose() => Directory.Delete(root, true);

    // Each diagram is drawn in the background; these are its images once all of them are ready.
    private async Task<List<Image>> ChartsAsync(ChatHost chat)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        while (clock.Elapsed < TimeSpan.FromSeconds(20) && ChartBorders(chat).Any(border => border.Child is not Image { Source: not null }))
            await Task.Delay(20);
        chat.Window.UpdateLayout();
        return ChartBorders(chat).Select(border => Assert.IsType<Image>(border.Child)).ToList();
    }

    private static IEnumerable<Border> ChartBorders(ChatHost chat) =>
        chat.Answers.Single().GetVisualDescendants().OfType<Border>().Where(border => border.Classes.Contains("markdown-mermaid"));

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
