using ParadoxHelper.Eu5.Analysis;
using ParadoxHelper.Eu5.Snapshot;

namespace Eu5WarChest;

/// <summary>Sample EU5 goal extension: one metric of its own and one goal. See docs/eu5-extensions.md.</summary>
public sealed class WarChestGoals : IEu5GoalExtension
{
    public IReadOnlyList<Eu5MetricDefinition> Metrics { get; } =
    [
        new("monthsOfReserves", "Months of reserves", MonthsOfReserves)
        {
            WhyUnavailable = snapshot => snapshot.Player.Finances.Expenses == 0
                ? "the country has no monthly expenses"
                : "treasury or monthly expenses are missing from the save"
        }
    ];

    public IReadOnlyList<Eu5Goal> Goals { get; } =
    [
        new("war-chest", "Build a war chest", "Keep six months of expenses in gold before a war.", "war-readiness",
        [
            new("war-chest-reserves", "Gold for six months of expenses", "monthsOfReserves", Eu5Comparison.Ge, 6,
                "Save the monthly balance until the treasury covers half a year."),
            new("war-chest-balance", "Monthly balance is not negative", "balance", Eu5Comparison.Ge, 0,
                "Fix the deficit, or the reserves only shrink.")
        ])
        {
            Advice = "Say how many months the current monthly balance needs to fill the war chest, and what to cut to fill it sooner."
        }
    ];

    private static double? MonthsOfReserves(Eu5Snapshot snapshot) =>
        snapshot.Player.Finances is { Treasury: { } treasury, Expenses: { } expenses } && expenses > 0
            ? Math.Max(0, treasury) / expenses
            : null;
}
