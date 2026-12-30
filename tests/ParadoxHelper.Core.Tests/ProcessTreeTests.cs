using ParadoxHelper.Core.Agents;

namespace ParadoxHelper.Core.Tests;

public sealed class ProcessTreeTests
{
    private static readonly DateTime T0 = new(2024, 1, 1, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void StaleParentStartedBeforeRootIsExcludedIncludingDeeperDescendants()
    {
        var stale = T0.AddHours(-1);
        int[] tree = ProcessTree.SelfAndDescendants(1, [
            (1, 0, T0),
            (2, 1, stale),
            (3, 2, stale.AddMinutes(1)),
            (4, 3, stale.AddMinutes(2)),
        ]);
        Assert.Equal([1], tree);
    }

    [Fact]
    public void IncludesNormalChildrenAndGrandchildren()
    {
        int[] tree = ProcessTree.SelfAndDescendants(1, [
            (1, 0, T0),
            (2, 1, T0.AddSeconds(1)),
            (3, 2, T0.AddSeconds(2)),
            (4, 1, T0.AddSeconds(1)),
            (99, 50, T0.AddSeconds(1)),
        ]);
        Assert.Equal([1, 2, 3, 4], tree.Order().ToArray());
    }

    [Fact]
    public void ExcludesCandidateWhenStartTimeCannotBeRead()
    {
        int[] tree = ProcessTree.SelfAndDescendants(1, [
            (1, 0, T0),
            (2, 1, null),
            (3, 2, T0.AddSeconds(1)),
        ]);
        Assert.Equal([1], tree);
    }
}
