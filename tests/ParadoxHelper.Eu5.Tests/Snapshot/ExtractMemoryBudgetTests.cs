namespace ParadoxHelper.Eu5.Tests.Snapshot;

[Collection(Eu5MeltedSampleCollection.Name)]
public sealed class ExtractMemoryBudgetTests
{
    private const int LeftoverBytes = 1_800_000_000;
    private const int OverBudgetBytes = 1_600_000_000;

    [Fact]
    [Trait("Category", "Integration")]
    public void Leftover_heap_then_over_budget_allocation_fails_extract_memory_assert()
    {
        AllocateLeftoverHeap();

        using var memory = ExtractMemoryBudget.Start();
        var overBudget = AllocateTouched(OverBudgetBytes);
        memory.Stop();
        GC.KeepAlive(overBudget);

        Console.WriteLine(
            $"EU5 extract memory regression leftover_then_over_budget " +
            $"baseline_managed_heap={memory.BaselineHeap} sampled_peak_managed_heap={memory.PeakHeapOverBaseline} " +
            $"baseline_working_set={memory.BaselineWorkingSet} sampled_peak_working_set={memory.PeakWorkingSetOverBaseline} " +
            $"testhost_peak_working_set={memory.TesthostPeakWorkingSet}");

        var failure = Record.Exception(memory.AssertWithinLimit);
        Assert.NotNull(failure);
        Assert.True(
            memory.PeakHeapOverBaseline >= ExtractMemoryBudget.LimitBytes,
            $"Leftover-independent peak {memory.PeakHeapOverBaseline} did not exceed 1.5 GB after a {OverBudgetBytes}-byte allocation.");
    }

    private static void AllocateLeftoverHeap()
    {
        var leftover = AllocateTouched(LeftoverBytes);
        GC.KeepAlive(leftover);
    }

    private static byte[] AllocateTouched(int length)
    {
        var buffer = new byte[length];
        for (var i = 0; i < buffer.Length; i += 4096)
        {
            buffer[i] = 1;
        }

        buffer[^1] = 1;
        return buffer;
    }
}
