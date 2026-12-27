using System.Diagnostics;

namespace ParadoxHelper.Eu5.Tests.Snapshot;

internal sealed class ExtractMemoryBudget : IDisposable
{
    public const long LimitBytes = 1_500_000_000;

    private readonly Process _process;
    private readonly Timer _sampler;
    private long _peakHeapOverBaseline;
    private long _peakWorkingSetOverBaseline;
    private int _stopped;

    private ExtractMemoryBudget(Process process, long baselineHeap, long baselineWorkingSet)
    {
        _process = process;
        BaselineHeap = baselineHeap;
        BaselineWorkingSet = baselineWorkingSet;
        _sampler = new Timer(
            _ => Sample(),
            null,
            TimeSpan.Zero,
            TimeSpan.FromMilliseconds(20));
    }

    public long BaselineHeap { get; }

    public long BaselineWorkingSet { get; }

    public long PeakHeapOverBaseline => Interlocked.Read(ref _peakHeapOverBaseline);

    public long PeakWorkingSetOverBaseline => Interlocked.Read(ref _peakWorkingSetOverBaseline);

    public long TesthostPeakWorkingSet
    {
        get
        {
            _process.Refresh();
            return _process.PeakWorkingSet64;
        }
    }

    public static ExtractMemoryBudget Start()
    {
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        var process = Process.GetCurrentProcess();
        process.Refresh();
        return new ExtractMemoryBudget(process, GC.GetTotalMemory(false), process.WorkingSet64);
    }

    public void Stop()
    {
        if (Interlocked.Exchange(ref _stopped, 1) != 0)
        {
            return;
        }

        _sampler.Dispose();
        Sample();
    }

    public void AssertWithinLimit()
    {
        var peak = PeakHeapOverBaseline;
        Assert.True(
            peak < LimitBytes,
            $"Sampled peak managed heap {peak} exceeds 1.5 GB " +
            $"(baseline {BaselineHeap}, testhost peak {TesthostPeakWorkingSet})");
    }

    public void Dispose() => Stop();

    private void Sample()
    {
        UpdateMax(ref _peakHeapOverBaseline, Math.Max(0, GC.GetTotalMemory(false) - BaselineHeap));
        _process.Refresh();
        UpdateMax(
            ref _peakWorkingSetOverBaseline,
            Math.Max(0, _process.WorkingSet64 - BaselineWorkingSet));
    }

    private static void UpdateMax(ref long location, long value)
    {
        long current;
        do
        {
            current = Interlocked.Read(ref location);
            if (value <= current)
            {
                return;
            }
        }
        while (Interlocked.CompareExchange(ref location, value, current) != current);
    }
}
