using System.Net;
using System.Net.Sockets;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading.Channels;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Media;
using Avalonia.VisualTree;
using MarkView.Avalonia;
using ParadoxHelper.App.Settings;
using ParadoxHelper.App.ViewModels;
using ParadoxHelper.App.Views;
using ParadoxHelper.Core.Agents;
using ParadoxHelper.Core.Diagnostics;

namespace ParadoxHelper.App.Tests;

public sealed class AnswerFormattingTests : IDisposable
{
    private const string Sample = """
        # Treasury report

        You have **0 loans** and *no* debt, see `treasury.gold`.

        - Income
            - Taxes
            - Trade
        - Expenses

        | Source | Gold |
        |--------|-----:|
        | Tax    |   12 |

        > Build a market first.

        ```text
        income = 12
        ```

        [Wiki](https://eu5.paradoxwikis.com/Economy) ~~old~~ <b>raw</b>
        """;

    private readonly string root = Directory.CreateTempSubdirectory("paradox-answer-").FullName;

    [AvaloniaFact]
    public async Task AnswerShowsMarkdownElements()
    {
        await using var chat = await ChatHost.StartAsync(root);
        await chat.AnswerAsync(Sample);

        var answer = chat.Answers.Single();
        var inlines = Inlines(answer).ToList();
        Assert.Contains(inlines.OfType<Bold>(), span => Text(span) == "0 loans");
        Assert.Contains(inlines.OfType<Italic>(), span => Text(span) == "no");
        Assert.Contains(inlines.OfType<Run>(), run => run.Text == "treasury.gold" && run.Classes.Contains("markdown-code-inline"));
        Assert.Contains(inlines.OfType<Span>(), span => span.TextDecorations == TextDecorations.Strikethrough && Text(span) == "old");
        Assert.Single(Styled(answer, "markdown-heading"));
        Assert.Equal(2, Styled(answer, "markdown-list").Count());
        Assert.Single(Styled(answer, "markdown-table"));
        Assert.Equal(4, Styled(answer, "markdown-table-cell").Count());
        Assert.Single(Styled(answer, "markdown-blockquote"));
        Assert.Single(Styled(answer, "markdown-code-block"));
        Assert.Equal("https://eu5.paradoxwikis.com/Economy", Assert.Single(Links(answer)).NavigateUri?.OriginalString);
        var shown = ShownText(answer);
        Assert.Contains("<b>raw</b>", shown);
        Assert.DoesNotContain("**", shown);
        Assert.DoesNotContain("```", shown);
        Assert.DoesNotContain("|---", shown);
    }

    [AvaloniaFact]
    public async Task AnswerStreamedInPiecesEndsAsTheWholeText()
    {
        await using var chat = await ChatHost.StartAsync(root);
        await chat.AnswerAsync(Sample);
        var renders = 0;
        chat.Window.AddHandler(AnswerView.RenderedEvent, (_, _) => renders++);
        await chat.AnswerAsync([.. Sample.Chunk(7).Select(piece => new string(piece))]);

        var answers = chat.Answers.ToList();
        Assert.True(renders > 5, $"Only {renders} updates while streaming.");
        Assert.Equal(Snapshot(answers[0]), Snapshot(answers[1]));
        Assert.All(answers, answer => Assert.False(answer.IsStreaming));
    }

    [AvaloniaTheory]
    [InlineData("You have **0 loa", "You have 0 loa")]
    [InlineData("Run `melt", "Run melt")]
    [InlineData("```text\nincome = 1", "income = 1")]
    [InlineData("See [the wiki](https://eu5.paradox", "See the wiki")]
    [InlineData("| Source | Gold |\n|---", null)]
    [InlineData("![map](http://127.0.0.1", null)]
    [InlineData("- a\n    - **b", "b")]
    public async Task UnfinishedMarkdownIsShownWhileStreamingAndAfterTheTurn(string markdown, string? streaming)
    {
        await using var chat = await ChatHost.StartAsync(root);
        var turn = chat.Send();
        await chat.DeltaAsync(markdown);
        var answer = chat.Answers.Single();
        Assert.True(answer.IsStreaming);
        if (streaming is not null)
        {
            Assert.Contains(streaming, ShownText(answer));
            Assert.DoesNotContain("*", ShownText(answer));
            Assert.DoesNotContain("`", ShownText(answer));
        }

        await chat.EndTurnAsync(turn);
        Assert.False(answer.IsStreaming);
        Assert.Equal(markdown, answer.Markdown);
        Assert.DoesNotContain(chat.Model.Lines, line => line.Role == ChatRole.Error);
    }

    [AvaloniaFact]
    public async Task AStreamEndedByTheViewerContinues()
    {
        await using var chat = await ChatHost.StartAsync(root);
        var turn = chat.Send();
        await chat.DeltaAsync("**one** ");
        var answer = chat.Answers.Single();
        answer.TextScale = 1.5;
        await chat.DeltaAsync("two");
        await chat.EndTurnAsync(turn);

        Assert.Equal("**one** two", answer.Markdown);
        Assert.Contains("one two", ShownText(answer));
    }

    [AvaloniaFact]
    public async Task AnAnswerLoadsNothingRemote()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        try
        {
            var url = $"http://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}";
            await using var chat = await ChatHost.StartAsync(root);
            await chat.AnswerAsync($"""
                ![inline]({url}/a.png) ![reference][r] [![linked]({url}/b.png)](https://example.com)

                <img src="{url}/c.png">

                | cell |
                |------|
                | ![table]({url}/d.png) |

                [r]: {url}/e.png
                """);
            await Task.Delay(500);

            Assert.False(listener.Pending(), "The chat requested a remote image.");
            var answer = chat.Answers.Single();
            Assert.Empty(answer.GetVisualDescendants().OfType<Image>());
            // An image is a link to it; inside a link it is only its text.
            Assert.Equal([$"{url}/a.png", $"{url}/e.png", "https://example.com/", $"{url}/d.png"],
                Links(answer).Select(link => link.NavigateUri!.AbsoluteUri));
            Assert.Contains("linked", ShownText(answer));
        }
        finally { listener.Stop(); }
    }

    [AvaloniaTheory]
    [InlineData("https://example.com/a", true)]
    [InlineData("http://example.com/a", true)]
    [InlineData("file:///C:/Windows/notepad.exe", false)]
    [InlineData("javascript:alert(1)", false)]
    [InlineData("ms-settings:privacy", false)]
    [InlineData("mailto:a@example.com", false)]
    [InlineData("//server/share/a.exe", false)]
    [InlineData("saves/a.eu5", false)]
    public async Task OnlyWebLinksOpenAndOnlyOnAClick(string url, bool opens)
    {
        await using var chat = await ChatHost.StartAsync(root);
        var opened = new List<string>();
        // Handled here, so the test never starts a browser.
        chat.Window.AddHandler(MarkdownViewer.LinkClickedEvent, (_, args) =>
        {
            opened.Add(args.Url);
            args.Handled = true;
        });
        await chat.AnswerAsync($"[A long link to click]({url})");
        Assert.Empty(opened);

        var answer = chat.Answers.Single();
        var block = answer.GetVisualDescendants().OfType<TextBlock>().Single();
        var point = block.TranslatePoint(new Point(10, block.Bounds.Height / 2), chat.Window)!.Value;
        chat.Window.MouseDown(point, MouseButton.Left);
        chat.Window.MouseUp(point, MouseButton.Left);

        Assert.Equal(opens ? [url] : [], opened);
        Assert.Contains("A long link to click", ShownText(answer));
    }

    [AvaloniaFact]
    public async Task AnswerTextCanBeSelectedAndCopied()
    {
        await using var chat = await ChatHost.StartAsync(root);
        await chat.AnswerAsync("You have **0 loans**.\n\n| Source |\n|---|\n| Tax |\n\nBuild a market.");
        var answer = chat.Answers.Single();

        answer.Focus();
        chat.Window.KeyPressQwerty(PhysicalKey.A, RawInputModifiers.Control);
        chat.Window.KeyPressQwerty(PhysicalKey.C, RawInputModifiers.Control);
        await Task.Delay(50);

        var copied = await chat.Window.Clipboard!.TryGetTextAsync();
        Assert.Contains("You have 0 loans.", copied);
        Assert.Contains("Tax", copied);
        Assert.Contains("Build a market.", copied);
    }

    [AvaloniaFact]
    public async Task CopyingAnAnswerPutsNoHtmlOnTheClipboard()
    {
        await using var chat = await ChatHost.StartAsync(root);
        await chat.AnswerAsync("![map](https://example.com/map.png) [run](javascript:alert(1))");
        var answer = chat.Answers.Single();

        answer.Focus();
        chat.Window.KeyPressQwerty(PhysicalKey.A, RawInputModifiers.Control);
        chat.Window.KeyPressQwerty(PhysicalKey.C, RawInputModifiers.Control);
        await Task.Delay(50);

        using var copied = await chat.Window.Clipboard!.TryGetDataAsync();
        Assert.Equal([DataFormat.Text], copied!.Formats);
    }

    [AvaloniaTheory]
    [InlineData("![a](https://example.com/a.png =99999999999x1)")]
    [InlineData("![a](https://example.com/a.png \"=1x99999999999\")")]
    [InlineData("deep quote")]
    [InlineData("deep list")]
    public async Task HostileMarkdownDoesNotBreakTheTurn(string markdown)
    {
        markdown = markdown switch
        {
            "deep quote" => string.Concat(Enumerable.Repeat("> ", 2000)) + "text",
            "deep list" => string.Concat(Enumerable.Repeat("- ", 2000)) + "text",
            _ => markdown
        };
        await using var chat = await ChatHost.StartAsync(root);
        await chat.AnswerAsync(markdown);

        Assert.DoesNotContain(chat.Model.Lines, line => line.Role == ChatRole.Error);
        Assert.NotEmpty(ShownText(chat.Answers.Single()));
    }

    [AvaloniaFact]
    public async Task LeavingTheChatWhileAnsweringKeepsTheAnswerWhole()
    {
        await using var chat = await ChatHost.StartAsync(root);
        // The shell shows the chat through a data template and drops the view on a page switch.
        var page = new ContentControl
        {
            ContentTemplate = new FuncDataTemplate<object>((content, _) =>
                content is ChatViewModel ? new ChatView() : new TextBlock()),
            Content = chat.Model
        };
        chat.Window.Content = page;
        chat.Window.UpdateLayout();
        var turn = chat.Send();
        await chat.DeltaAsync("**one** ");

        page.Content = "Diagnostics";
        chat.Window.UpdateLayout();
        await chat.DeltaAsync("two ");
        page.Content = chat.Model;
        chat.Window.UpdateLayout();
        await chat.DeltaAsync("three");
        await chat.EndTurnAsync(turn);

        Assert.DoesNotContain(chat.Model.Lines, line => line.Role == ChatRole.Error);
        Assert.Equal("**one** two three", chat.Answers.Single().Markdown);
    }

    [AvaloniaFact]
    public async Task TheEndOfATurnDoesNotScrollTheTranscript()
    {
        await using var chat = await ChatHost.StartAsync(root);
        chat.Window.Height = 500;
        var turn = chat.Send();
        await chat.DeltaAsync(string.Concat(Enumerable.Repeat("line\n\n", 40)));
        var transcript = chat.Window.GetVisualDescendants().OfType<ScrollViewer>().Single(viewer => viewer.Name == "Transcript");
        // The scroll that follows the last piece is queued; let it run first.
        await Task.Delay(100);
        Assert.True(transcript.Offset.Y > 0, "The transcript did not follow the answer.");
        transcript.Offset = default;

        await chat.EndTurnAsync(turn);
        await Task.Delay(100);

        Assert.Equal(0, transcript.Offset.Y);
    }

    [AvaloniaFact]
    public async Task ALongCodeLineWrapsWhileStreaming()
    {
        await using var chat = await ChatHost.StartAsync(root);
        chat.Window.Width = 500;
        var turn = chat.Send();
        await chat.DeltaAsync("```text\n" + string.Concat(Enumerable.Repeat("income + ", 40)));
        var answer = chat.Answers.Single();

        Assert.All(answer.GetVisualDescendants().OfType<TextBlock>(),
            block => Assert.True(block.Bounds.Width <= answer.Bounds.Width, $"{block.Bounds.Width}"));
        await chat.EndTurnAsync(turn);
    }

    [AvaloniaFact]
    public async Task AWideTableScrollsInsteadOfSquashingItsColumns()
    {
        await using var chat = await ChatHost.StartAsync(root);
        chat.Window.Width = 800;
        string Row(string cell) => "|" + string.Concat(Enumerable.Repeat(cell + "|", 24)) + "\n";
        await chat.AnswerAsync(Row("head") + Row("---") + Row("abcdefghij klmnopqrst") + "\n" + "| a | b |\n|---|---|\n| 1 | 2 |");

        var tables = Styled(chat.Answers.Single(), "markdown-table").ToList();
        Assert.All(Styled(chat.Answers.Single(), "markdown-table-cell"), cell => Assert.True(cell.Bounds.Width >= 80, $"{cell.Bounds.Width}"));
        ScrollBar Bar(Control table) => table.GetVisualParent()!.GetVisualChildren().OfType<ScrollBar>().Single();
        var width = chat.Answers.Single().Bounds.Width;
        Assert.False(Bar(tables[1]).IsVisible);
        Assert.Equal(width, tables[1].Bounds.Width, 1.0);
        var bar = Bar(tables[0]);
        Assert.True(bar.IsVisible);
        Assert.Equal(tables[0].Bounds.Width - width, bar.Maximum, 1.0);

        var scroller = (Control)tables[0].GetVisualParent()!;
        var point = scroller.TranslatePoint(new Point(10, 10), chat.Window)!.Value;
        chat.Window.MouseWheel(point, new Vector(0, -1000), RawInputModifiers.Shift);
        chat.Window.UpdateLayout();
        Assert.Equal(width, tables[0].Bounds.Right, 1.0);
    }

    [AvaloniaFact]
    public async Task TheTableScrollBarCanBeDragged()
    {
        await using var chat = await ChatHost.StartAsync(root);
        chat.Window.Width = 800;
        await chat.AnswerAsync(WideTable("cell"));
        var bar = TableBar(chat.Answers.Single());
        var thumb = bar.GetVisualDescendants().OfType<Thumb>().Single();
        var start = thumb.TranslatePoint(new Point(thumb.Bounds.Width / 2, thumb.Bounds.Height / 2), chat.Window)!.Value;

        chat.Window.MouseDown(start, MouseButton.Left);
        foreach (var step in new[] { 20, 60, 100 })
            chat.Window.MouseMove(start + new Vector(step, 0), RawInputModifiers.LeftMouseButton);
        chat.Window.MouseUp(start + new Vector(100, 0), MouseButton.Left);

        Assert.True(bar.Value > 100, $"{bar.Value}");
    }

    [AvaloniaFact]
    public async Task AStreamingTableKeepsItsScrollPosition()
    {
        await using var chat = await ChatHost.StartAsync(root);
        chat.Window.Width = 800;
        var turn = chat.Send();
        await chat.DeltaAsync("Report\n\n" + WideTable("cell"));
        TableBar(chat.Answers.Single()).Value = 500;
        chat.Window.UpdateLayout();

        await chat.DeltaAsync("\n" + WideRow("more"));
        Assert.Equal(500, TableBar(chat.Answers.Single()).Value);
        await chat.EndTurnAsync(turn);
        Assert.Equal(500, TableBar(chat.Answers.Single()).Value);
    }

    [AvaloniaFact]
    public async Task ALinkFocusedByTabIsScrolledIntoView()
    {
        await using var chat = await ChatHost.StartAsync(root);
        chat.Window.Width = 800;
        await chat.AnswerAsync(WideTable("cell") + "\n" + WideRow("cell").TrimEnd('|')[..^4].Insert(1, "[near](https://example.com) ")
            + "[far](https://example.com)|");
        var answer = chat.Answers.Single();
        var table = (Control)TableBar(answer).GetVisualParent()!;
        var cells = Styled(answer, "markdown-table-cell").ToList();
        void TabTo(Control cell, RawInputModifiers modifiers)
        {
            chat.Window.KeyPressQwerty(PhysicalKey.Tab, modifiers);
            chat.Window.UpdateLayout();
            var text = cell.GetVisualDescendants().OfType<TextBlock>().Single();
            var left = text.TranslatePoint(default, table)!.Value.X;
            var link = text.TextLayout.HitTestTextRange(0, 3).First();
            Assert.InRange(left + link.X, 0, table.Bounds.Width - link.Width + 1);
        }

        answer.Focus();
        TabTo(cells[^24], RawInputModifiers.None);
        TabTo(cells[^1], RawInputModifiers.None);
        TabTo(cells[^24], RawInputModifiers.Shift);
    }

    [AvaloniaFact]
    public async Task OtherLinesStayPlainText()
    {
        await using var chat = await ChatHost.StartAsync(root);
        var turn = chat.Model.PostAsync("**my** question");
        await chat.ToolAsync("**tool**", "{}");
        chat.Fail("**broken**");
        await turn.WaitAsync(TimeSpan.FromSeconds(5));
        chat.Window.UpdateLayout();

        Assert.Empty(chat.Answers);
        var texts = chat.Window.GetVisualDescendants().OfType<TextBlock>().Where(block => block.IsEffectivelyVisible)
            .Select(block => block.Text).ToList();
        Assert.Contains("**my** question", texts);
        Assert.Contains("**tool**  {}", texts);
        Assert.Contains("**broken**", texts);
    }

    public void Dispose() => Directory.Delete(root, true);

    private static string WideRow(string cell) => "|" + string.Concat(Enumerable.Repeat(cell + "|", 24));

    private static string WideTable(string cell) => WideRow("head") + "\n" + WideRow("---") + "\n" + WideRow(cell);

    private static ScrollBar TableBar(MarkdownViewer answer) =>
        ((Control)Styled(answer, "markdown-table").Single().GetVisualParent()!).GetVisualChildren().OfType<ScrollBar>().Single();

    private static IEnumerable<Control> Styled(MarkdownViewer answer, string style) =>
        answer.GetVisualDescendants().OfType<Control>().Where(control => control.Classes.Contains(style));

    private static IEnumerable<Inline> Inlines(MarkdownViewer answer) =>
        answer.GetVisualDescendants().OfType<TextBlock>().SelectMany(block => Flatten(block.Inlines));

    private static IEnumerable<Inline> Flatten(InlineCollection? inlines) =>
        (inlines ?? []).SelectMany(inline => inline is Span span ? Flatten(span.Inlines).Prepend(inline) : [inline]);

    private static IEnumerable<MarkView.Avalonia.Rendering.Inlines.MarkdownHyperlink> Links(MarkdownViewer answer) =>
        Inlines(answer).OfType<MarkView.Avalonia.Rendering.Inlines.MarkdownHyperlink>();

    private static string Text(Span span) => string.Concat(Flatten(span.Inlines).OfType<Run>().Select(run => run.Text));

    private static string ShownText(MarkdownViewer answer) => string.Join("\n",
        answer.GetVisualDescendants().OfType<TextBlock>().Select(block => block.Inlines is { Count: > 0 } inlines
            ? string.Concat(Flatten(inlines).OfType<Run>().Select(run => run.Text))
            : block.Text));

    private static string Snapshot(MarkdownViewer answer)
    {
        var result = new StringBuilder();
        foreach (var control in answer.GetVisualDescendants().OfType<Control>())
        {
            result.Append(control.GetType().Name).Append(' ').AppendJoin(' ', control.Classes.Where(name => name[0] != ':'));
            if (control is TextBlock block)
            {
                result.Append(" '").Append(block.Text).Append('\'');
                foreach (var inline in Flatten(block.Inlines))
                    result.Append(' ').Append(inline.GetType().Name).Append(':').Append((inline as Run)?.Text);
            }
            result.AppendLine();
        }
        return result.ToString();
    }

    private sealed class ChatHost : IAsyncDisposable
    {
        private readonly FakeAgent agent = new();
        private readonly AgentDirectory directory;

        private ChatHost(string root)
        {
            var store = new SettingsStore(root);
            store.Save(new AppSettings { SelectedAgentPluginId = agent.Id });
            directory = new AgentDirectory([agent]);
            Model = new(directory, new SettingsViewModel(store, agents: directory), root, "mcp.exe", "skills");
            Window = new() { Width = 800, Height = 2000, Content = new ChatView { DataContext = Model } };
        }

        public ChatViewModel Model { get; }
        public Window Window { get; }
        public IEnumerable<AnswerView> Answers => Window.GetVisualDescendants().OfType<AnswerView>();

        public static async Task<ChatHost> StartAsync(string root)
        {
            var host = new ChatHost(root);
            await host.directory.RefreshCommand.ExecuteAsync(null);
            host.Window.Show();
            return host;
        }

        public Task Send() => Model.PostAsync("hello");

        public async Task AnswerAsync(params string[] pieces)
        {
            var turn = Send();
            foreach (var piece in pieces) await DeltaAsync(piece);
            await EndTurnAsync(turn);
        }

        public async Task DeltaAsync(string text)
        {
            await EmitAsync(new AgentMessageEvent(text));
            // Rendering is timed; a cold first update takes longer than the pause above.
            var clock = System.Diagnostics.Stopwatch.StartNew();
            while (Answers.LastOrDefault() is { } answer && answer.Markdown != answer.Text && clock.Elapsed < TimeSpan.FromSeconds(5))
                await Task.Delay(10);
            Window.UpdateLayout();
        }

        public Task ToolAsync(string name, string input) => EmitAsync(new AgentToolCallEvent(name, input));

        public void Fail(string message) => agent.Events.Writer.TryWrite(new InvalidOperationException(message));

        public async Task EndTurnAsync(Task turn)
        {
            agent.Events.Writer.TryWrite(new AgentTurnCompletedEvent());
            await turn.WaitAsync(TimeSpan.FromSeconds(5));
            Window.UpdateLayout();
        }

        private async Task EmitAsync(AgentEvent item)
        {
            agent.Events.Writer.TryWrite(item);
            // Longer than the viewer's update interval.
            await Task.Delay(50);
            Window.UpdateLayout();
        }

        public async ValueTask DisposeAsync()
        {
            Window.Close();
            await Model.DisposeAsync();
            await directory.DisposeAsync();
        }
    }

    private sealed class FakeAgent : IAgentPlugin, IAgentSession, IConnectionCheck
    {
        public Channel<object> Events { get; } = Channel.CreateUnbounded<object>();
        public string Id => "fake";
        public string DisplayName => "Fake";
        public string Name => "Check";
        public IReadOnlyList<IConnectionCheck> ConnectionChecks => [this];

        public Task<CheckResult> RunAsync(CancellationToken cancellationToken) =>
            Task.FromResult(new CheckResult(CheckStatus.Ok, ""));

        public Task<IAgentSession> StartSessionAsync(AgentSessionOptions options, CancellationToken cancellationToken) =>
            Task.FromResult<IAgentSession>(this);

        public async IAsyncEnumerable<AgentEvent> SendAsync(string message, [EnumeratorCancellation] CancellationToken cancellationToken)
        {
            await foreach (var item in Events.Reader.ReadAllAsync(cancellationToken))
            {
                if (item is Exception failure) throw failure;
                var next = (AgentEvent)item;
                yield return next;
                if (next is AgentTurnCompletedEvent) yield break;
            }
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
