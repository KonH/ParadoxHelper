using ParadoxHelper.Eu5.Analysis;

namespace ParadoxHelper.Eu5.Ui;

public sealed record MetricRow(string Title, string Value);
public sealed record RuleRow(string Id, string Title, string Outcome, string Tip, string? Severity)
{
    public bool IsPassed => Outcome == nameof(Eu5RuleOutcome.Passed);
}

public sealed record ListChangeRow(string Label, string Added, string Removed);
public sealed record EventRow(string Category, string Text);
public sealed record WarRow(string Text);
public sealed record PromptItem(string Title, string Playbook);
