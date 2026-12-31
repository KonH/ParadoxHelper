using Eu5WarChest;
using ParadoxHelper.Core.Plugins;
using ParadoxHelper.Eu5.Analysis;
using ParadoxHelper.Eu5.Runtime;
using ParadoxHelper.Eu5.Snapshot;

namespace ParadoxHelper.Eu5.Tests.Analysis;

public sealed class Eu5CatalogTests : IDisposable
{
    private static readonly IReadOnlySet<string> Playbooks = new HashSet<string> { "war-readiness", "economy-debt" };
    private readonly string root = Path.Combine(Path.GetTempPath(), "ParadoxHelper.Eu5CatalogTests", Guid.NewGuid().ToString("N"));

    [Fact]
    public void ExtensionsFollowTheBuiltInGoalsAndKeepTheirAdvice()
    {
        var catalog = Eu5Catalog.BuiltIn
            .With("first", [new Extension([Goal("g1", Check("c1", "own"))], [Metric("own")])], Playbooks)
            .With("second", [new Extension([Goal("g2", Check("c2", "treasury")) with { Advice = "A" }])], Playbooks);

        Assert.Equal([.. Eu5Rules.Goals.Select(goal => goal.Id), "g1", "g2"], catalog.Goals.Select(goal => goal.Id));
        Assert.Equal("A", catalog.Goals[^1].Advice);
        Assert.Equal(["own"], catalog.ExtensionMetrics.Select(metric => metric.Id));
        Assert.Empty(Eu5Catalog.BuiltIn.ExtensionMetrics);
    }

    public static TheoryData<string, IEu5GoalExtension> Invalid => new()
    {
        { "Duplicate goal id 'get-out-of-debt'", new Extension([Goal("get-out-of-debt", Check())]) },
        { "Duplicate goal id 'g'", new Extension([Goal("g", Check("a")), Goal("g", Check("b"))]) },
        { "Duplicate goal id 'taken'", new Extension([Goal("taken", Check())]) },
        { "Duplicate id 'c' of a check", new Extension([Goal("g", Check()), Goal("h", Check())]) },
        { "Duplicate id 'g' of a check", new Extension([Goal("g", Check("g"))]) },
        { "Duplicate metric id 'treasury'", new Extension([Goal("g", Check())], [Metric("treasury")]) },
        { "Duplicate metric id 'own'", new Extension([Goal("g", Check())], [Metric("own"), Metric("own")]) },
        { "Duplicate metric id 'earlier'", new Extension([Goal("g", Check())], [Metric("earlier")]) },
        { "unknown metric 'gold'", new Extension([Goal("g", Check(metric: "gold"))]) },
        { "unknown metric 'earlier'", new Extension([Goal("g", Check(metric: "earlier"))]) },
        { "unknown playbook 'naval'", new Extension([Goal("g", Check()) with { Playbook = "naval" }]) },
        { "Goals is null", new Extension(null!) },
        { "Metrics is null", new Extension([Goal("g", Check())]) { Metrics = null! } },
        { "Goals contains null", new Extension([null!]) },
        { "adds no goals", new Extension([]) },
        { "A goal has no id", new Extension([Goal(" ", Check())]) },
        { "has no title", new Extension([Goal("g", Check()) with { Title = "" }]) },
        { "has no description", new Extension([Goal("g", Check()) with { Description = null! }]) },
        { "has no playbook", new Extension([Goal("g", Check()) with { Playbook = "" }]) },
        { "has blank advice", new Extension([Goal("g", Check()) with { Advice = " " }]) },
        { "has no checks", new Extension([Goal("g")]) },
        { "checks of goal 'g' is null", new Extension([Goal("g") with { Checks = null! }]) },
        { "a check without an id", new Extension([Goal("g", Check(""))]) },
        { "Check 'c' has no title", new Extension([Goal("g", Check() with { Title = "" })]) },
        { "Check 'c' has no tip", new Extension([Goal("g", Check() with { Tip = "" })]) },
        { "Check 'c' has no metric", new Extension([Goal("g", Check(metric: ""))]) },
        { "unknown comparison", new Extension([Goal("g", Check() with { Comparison = (Eu5Comparison)42 })]) },
        { "finite number", new Extension([Goal("g", Check() with { Value = double.NaN })]) },
        { "must not have a severity", new Extension([Goal("g", Check() with { Severity = Eu5Severity.Info })]) },
        { "A metric has no id", new Extension([Goal("g", Check())], [Metric("")]) },
        { "Metric 'm' has no title", new Extension([Goal("g", Check())], [Metric("m") with { Title = "" }]) },
        { "Metric 'm' has no Read", new Extension([Goal("g", Check())], [Metric("m") with { Read = null! }]) },
    };

    [Theory, MemberData(nameof(Invalid))]
    public void InvalidExtensionIsRejected(string message, IEu5GoalExtension extension)
    {
        var catalog = Eu5Catalog.BuiltIn.With("earlier", [new Extension([Goal("taken", Check("t"))], [Metric("earlier")])], Playbooks);

        var error = Assert.Throws<InvalidDataException>(() => catalog.With("broken", [extension], Playbooks));

        Assert.Contains(message, error.Message);
    }

    [Fact]
    public void FailingExtensionMetricIsReportedAndTheOthersAreRead()
    {
        var snapshot = Eu5MetricsTests.Fixture("mini_save.eu5");
        var catalog = Eu5Catalog.BuiltIn.With("bad", [new Extension([Goal("g", Check())],
        [
            new("throws", "Throws", _ => throw new MissingMethodException("Old member.")),
            new("nan", "Not a number", _ => double.NaN),
            new("infinite", "Infinite", _ => double.PositiveInfinity),
            new("reason", "Reason", _ => null) { WhyUnavailable = _ => throw new InvalidOperationException("No reason.") },
            new("fine", "Fine", _ => 2),
            new("absent", "Absent value", _ => null),
            new("explained", "Explained", _ => null) { WhyUnavailable = _ => "nothing to explain" },
        ])], Playbooks);

        var readings = catalog.Read(snapshot);

        Assert.All(["throws", "nan", "infinite", "reason"], id =>
        {
            Assert.Null(readings.Values[id]);
            Assert.Equal("extension 'bad' failed", readings.Unavailable[id]);
            Assert.Contains(readings.Errors, error => error.StartsWith($"Extension 'bad', metric '{id}': ", StringComparison.Ordinal));
        });
        Assert.Equal(4, readings.Errors.Count);
        Assert.Contains("Old member.", readings.Errors[0]);
        Assert.Equal(2, readings.Values["fine"]);
        Assert.Null(readings.Unavailable["fine"]);
        Assert.Equal("absent value is missing from the save", readings.Unavailable["absent"]);
        Assert.Equal("nothing to explain", readings.Unavailable["explained"]);
        Assert.Equal(197468.6, readings.Values["treasury"]);
        Assert.Equal(Eu5Metrics.Compute(snapshot), readings.Values.Where(pair => Eu5Metrics.IsKnown(pair.Key)).ToDictionary());
    }

    [Fact]
    public void PluginTakesAnExtensionAsAWhole()
    {
        var plugin = Plugin(PlaybookFolder("war-readiness"));

        plugin.AddExtension(WarChest("eu5-war-chest"));
        var added = plugin.Catalog;
        var error = Assert.Throws<InvalidDataException>(() => plugin.AddExtension(WarChest("copy")));

        Assert.Contains("Duplicate metric id 'monthsOfReserves'", error.Message);
        Assert.Same(added, plugin.Catalog);
        Assert.Equal("war-chest", plugin.Catalog.Goals[^1].Id);
        Assert.False(string.IsNullOrWhiteSpace(plugin.Catalog.Goals[^1].Advice));
    }

    [Fact]
    public void PlaybooksComeFromTheAdvisorFolder()
    {
        var other = Plugin(PlaybookFolder("economy-debt"));
        var error = Assert.Throws<InvalidDataException>(() => other.AddExtension(WarChest("eu5-war-chest")));
        Assert.Contains("unknown playbook 'war-readiness'", error.Message);

        var missing = Plugin(Path.Combine(root, "nothing"));
        Assert.Throws<DirectoryNotFoundException>(() => missing.AddExtension(WarChest("eu5-war-chest")));
        Assert.Equal(Eu5Rules.Goals, missing.Catalog.Goals);
    }

    [Fact]
    public void ExtensionWithoutImplementationIsRejected()
    {
        var plugin = Plugin(PlaybookFolder("war-readiness"));
        var empty = new LoadedPlugin(root, new PluginManifest("empty", ["x.dll"], [], "eu5"), [typeof(Eu5Plugin).Assembly]);

        var error = Assert.Throws<InvalidDataException>(() => plugin.AddExtension(empty));

        Assert.Contains("No public class implements IEu5GoalExtension", error.Message);
    }

    [Fact]
    public void SampleMetricCountsMonthsOfReserves()
    {
        var metric = Assert.Single(new WarChestGoals().Metrics);
        var snapshot = Eu5MetricsTests.Fixture("mini_save.eu5");
        Assert.Equal(197468.6 / 939.4, metric.Read(snapshot)!.Value, 6);

        Eu5Snapshot With(double? expenses) => snapshot with
        {
            Player = snapshot.Player with { Finances = snapshot.Player.Finances with { Expenses = expenses } }
        };
        Assert.Null(metric.Read(With(0)));
        Assert.Equal("the country has no monthly expenses", metric.WhyUnavailable!(With(0)));
        Assert.Null(metric.Read(With(null)));
        Assert.Equal("treasury or monthly expenses are missing from the save", metric.WhyUnavailable!(With(null)));
    }

    [Fact]
    public void GoalFilesAcceptOptionalAdvice()
    {
        const string goals = """
            {"goals":[{"id":"g","title":"T","description":"D","playbook":"economy-debt","advice":"Be careful.",
              "checks":[{"id":"c","title":"t","metric":"treasury","comparison":"ge","value":0,"tip":"t"}]}]}
            """;
        Assert.Equal("Be careful.", Assert.Single(Eu5Rules.ParseGoals(goals)).Advice);
        Assert.Contains("'advice' must be a non-empty string", Assert.Throws<InvalidDataException>(() =>
            Eu5Rules.ParseGoals(goals.Replace("Be careful.", " "))).Message);
        Assert.All(Eu5Rules.Goals, goal => Assert.Null(goal.Advice));
    }

    public void Dispose()
    {
        if (Directory.Exists(root)) Directory.Delete(root, true);
    }

    private static Eu5Plugin Plugin(string playbooks) =>
        new(new Eu5SnapshotService(melt: _ => throw new NotSupportedException()), playbooksDirectory: playbooks);

    private string PlaybookFolder(string playbook)
    {
        var folder = Path.Combine(root, playbook);
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, playbook + ".md"), "# Playbook");
        return folder;
    }

    private LoadedPlugin WarChest(string id) =>
        new(root, new PluginManifest(id, ["Eu5WarChest.dll"], [], "eu5"), [typeof(WarChestGoals).Assembly]);

    private static Eu5Goal Goal(string id, params Eu5Rule[] checks) => new(id, "Title", "Description", "war-readiness", checks);

    private static Eu5Rule Check(string id = "c", string metric = "treasury") => new(id, "Check", metric, Eu5Comparison.Ge, 0, "Tip");

    private static Eu5MetricDefinition Metric(string id) => new(id, "Own metric", _ => 1);

    // Private, so that loading this test assembly as a plugin finds no implementation in it.
    private sealed class Extension(IReadOnlyList<Eu5Goal> goals, IReadOnlyList<Eu5MetricDefinition>? metrics = null) : IEu5GoalExtension
    {
        public IReadOnlyList<Eu5MetricDefinition> Metrics { get; init; } = metrics ?? [];
        public IReadOnlyList<Eu5Goal> Goals => goals;
    }
}
