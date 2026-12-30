using ParadoxHelper.Eu5.Analysis;

namespace ParadoxHelper.Eu5.Tests.Analysis;

public sealed class Eu5RulesTests
{
    private static string RepoRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "ParadoxHelper.slnx"))) return dir.FullName;
        throw new DirectoryNotFoundException("Repository root with ParadoxHelper.slnx not found above the test output.");
    }

    [Fact]
    public void EmbeddedRuleFilesLoad()
    {
        Assert.Equal(["get-out-of-debt", "prepare-for-war", "stabilize-estates", "expand", "secure-diplomacy"], Eu5Rules.Goals.Select(g => g.Id));
        Assert.All(Eu5Rules.Goals, goal => Assert.All(goal.Checks, check => Assert.Null(check.Severity)));
        Assert.NotEmpty(Eu5Rules.Health);
        Assert.All(Eu5Rules.Health, rule => Assert.NotNull(rule.Severity));
        foreach (var file in Eu5Rules.EmbeddedFiles)
            Assert.NotEmpty(Eu5Rules.ReadEmbedded(file));
    }

    [Fact]
    public void GoalPlaybooksExistInAdvisorSkill()
    {
        var references = Path.Combine(RepoRoot(), "skills", "shared", "eu5-advisor", "references");
        foreach (var goal in Eu5Rules.Goals)
            Assert.True(File.Exists(Path.Combine(references, goal.Playbook + ".md")), $"Playbook '{goal.Playbook}' of goal '{goal.Id}' is missing.");
    }

    [Fact]
    public void TipsStateOnlyWhatThePlaybooksSay()
    {
        foreach (var rule in Eu5Rules.Goals.SelectMany(goal => goal.Checks).Concat(Eu5Rules.Health))
        {
            if (rule.Tip.Contains("reinforcement", StringComparison.Ordinal)) Assert.StartsWith("At war,", rule.Tip);
            Assert.DoesNotContain("raises maintenance", rule.Tip);
            Assert.DoesNotContain("pay for itself", rule.Tip);
            if (rule.Tip.Contains("rival", StringComparison.Ordinal)) Assert.DoesNotContain("penalt", rule.Tip);
        }
    }

    [Fact]
    public void EveryRuleAndThresholdIsDocumented()
    {
        var doc = File.ReadAllText(Path.Combine(RepoRoot(), "docs", "eu5-goals.md"));
        foreach (var rule in Eu5Rules.Goals.SelectMany(g => g.Checks).Concat(Eu5Rules.Health))
            Assert.Contains($"`{rule.Id}`", doc);
        foreach (var metric in Eu5Metrics.All)
            Assert.Contains($"`{metric.Id}`", doc);
    }

    [Theory]
    [InlineData("lt", 5, 4, Eu5RuleOutcome.Passed)]
    [InlineData("lt", 5, 5, Eu5RuleOutcome.Failed)]
    [InlineData("le", 5, 5, Eu5RuleOutcome.Passed)]
    [InlineData("le", 5, 6, Eu5RuleOutcome.Failed)]
    [InlineData("gt", 0, 0.1, Eu5RuleOutcome.Passed)]
    [InlineData("gt", 0, 0, Eu5RuleOutcome.Failed)]
    [InlineData("ge", 0, 0, Eu5RuleOutcome.Passed)]
    [InlineData("ge", 0, -0.1, Eu5RuleOutcome.Failed)]
    [InlineData("eq", 0, 0, Eu5RuleOutcome.Passed)]
    [InlineData("eq", 0, 1, Eu5RuleOutcome.Failed)]
    public void EvaluatesComparison(string comparison, double value, double actual, Eu5RuleOutcome expected)
    {
        var rule = Assert.Single(Eu5Rules.ParseHealth(Health(comparison: comparison, value: value.ToString(System.Globalization.CultureInfo.InvariantCulture))));
        var result = rule.Evaluate(new Dictionary<string, double?> { ["treasury"] = actual });
        Assert.Equal(expected, result.Outcome);
        Assert.Equal(actual, result.Actual);
    }

    [Fact]
    public void NullMetricIsUnknownAndMissingMetricIsAnError()
    {
        var rule = Assert.Single(Eu5Rules.ParseHealth(Health()));
        var result = rule.Evaluate(new Dictionary<string, double?> { ["treasury"] = null });
        Assert.Equal(Eu5RuleOutcome.Unknown, result.Outcome);
        Assert.Null(result.Actual);
        Assert.Throws<ArgumentException>(() => rule.Evaluate(new Dictionary<string, double?>()));
    }

    [Fact]
    public void EmbeddedRulesEvaluateAgainstFixture()
    {
        var metrics = Eu5Metrics.Compute(Eu5MetricsTests.Fixture("mini_save.eu5"));
        var health = Eu5Rules.Health.ToDictionary(r => r.Id, r => r.Evaluate(metrics).Outcome);
        Assert.Equal(Eu5RuleOutcome.Failed, health["negative-balance"]);
        Assert.Equal(Eu5RuleOutcome.Failed, health["outstanding-loans"]);
        Assert.Equal(Eu5RuleOutcome.Failed, health["at-war"]);
        Assert.Equal(Eu5RuleOutcome.Passed, health["negative-treasury"]);
        Assert.Equal(Eu5RuleOutcome.Passed, health["unhappy-estate"]);
        var sparse = Eu5Metrics.Compute(Eu5MetricsTests.Fixture("monarchy_player.eu5"));
        Assert.Equal(Eu5RuleOutcome.Unknown, Eu5Rules.Health.Single(r => r.Id == "outstanding-loans").Evaluate(sparse).Outcome);
        Assert.Equal(Eu5RuleOutcome.Unknown, Eu5Rules.Goals.SelectMany(g => g.Checks).Single(r => r.Id == "debt-loans").Evaluate(sparse).Outcome);
    }

    [Fact]
    public void Goals_and_health_do_not_judge_army_size()
    {
        string[] army = ["manpower", "maxManpower", "sailors", "regularTroops", "leviesAvailable", "leviesMaximum", "expectedArmySize", "population"];
        var rules = Eu5Rules.Goals.SelectMany(goal => goal.Checks).Concat(Eu5Rules.Health).ToList();

        Assert.DoesNotContain(rules, rule => army.Contains(rule.Metric) || rule.Id.Contains("manpower"));
        Assert.Contains(rules, rule => rule.Id == "war-levies");
        Assert.Contains(rules, rule => rule.Id == "estate-no-levies");
    }

    public static TheoryData<string, string> BrokenFiles => new()
    {
        { Health(metric: "gold"), "unknown metric 'gold'" },
        { Health(comparison: "ne"), "unknown comparison 'ne'" },
        { Health(comparison: "GE"), "unknown comparison 'GE'" },
        { Health(severity: "fatal"), "unknown severity 'fatal'" },
        { Health(value: "\"0\""), "'value' must be a number" },
        { Health(extra: ",\"tips\":\"x\""), "unknown field 'tips'" },
        { Health().Replace(",\"tip\":\"t\"", ""), "missing field 'tip'" },
        { Health().Replace(",\"severity\":\"warning\"", ""), "missing field 'severity'" },
        { Health().Replace("]}", "," + Health()[10..^2] + "]}"), "Duplicate id in rule 'a'" },
        { "{\"rules\":{}}", "'rules' must be an array" },
        { "[]", "root must be an object" },
    };

    [Theory, MemberData(nameof(BrokenFiles))]
    public void BrokenHealthFilesFailLoudly(string json, string message) =>
        Assert.Contains(message, Assert.Throws<InvalidDataException>(() => Eu5Rules.ParseHealth(json)).Message);

    [Fact]
    public void BrokenGoalFilesFailLoudly()
    {
        const string check = "{\"id\":\"c\",\"title\":\"t\",\"metric\":\"treasury\",\"comparison\":\"ge\",\"value\":0,\"tip\":\"t\"}";
        string Goal(string id, string checks) => $"{{\"id\":\"{id}\",\"title\":\"T\",\"description\":\"D\",\"playbook\":\"economy-debt\",\"checks\":[{checks}]}}";
        Assert.Single(Eu5Rules.ParseGoals($"{{\"goals\":[{Goal("g", check)}]}}"));
        Assert.Contains("goal 'g' has no checks", Assert.Throws<InvalidDataException>(() => Eu5Rules.ParseGoals($"{{\"goals\":[{Goal("g", "")}]}}")).Message);
        Assert.Contains("Duplicate id in goal 'g'", Assert.Throws<InvalidDataException>(() =>
            Eu5Rules.ParseGoals($"{{\"goals\":[{Goal("g", check)},{Goal("g", check.Replace("\"c\"", "\"d\""))}]}}")).Message);
        Assert.Contains("Duplicate id in rule 'c'", Assert.Throws<InvalidDataException>(() =>
            Eu5Rules.ParseGoals($"{{\"goals\":[{Goal("g", check)},{Goal("h", check)}]}}")).Message);
        Assert.Contains("unknown field 'severity'", Assert.Throws<InvalidDataException>(() =>
            Eu5Rules.ParseGoals($"{{\"goals\":[{Goal("g", check.Replace("}", ",\"severity\":\"info\"}"))}]}}")).Message);
        Assert.Contains("missing field 'playbook'", Assert.Throws<InvalidDataException>(() =>
            Eu5Rules.ParseGoals($"{{\"goals\":[{Goal("g", check).Replace(",\"playbook\":\"economy-debt\"", "")}]}}")).Message);
    }

    private static string Health(string metric = "treasury", string comparison = "ge", string value = "0", string severity = "warning", string extra = "") =>
        $"{{\"rules\":[{{\"id\":\"a\",\"title\":\"A\",\"metric\":\"{metric}\",\"comparison\":\"{comparison}\",\"value\":{value},\"severity\":\"{severity}\",\"tip\":\"t\"{extra}}}]}}";
}
