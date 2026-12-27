using ParadoxHelper.App.Overlay;

namespace ParadoxHelper.App.Tests;

internal sealed class FakeForegroundWindowSource : IForegroundWindowSource
{
    private ForegroundInfo _info;

    public FakeForegroundWindowSource(ForegroundInfo initial) => _info = initial;

    public void Set(ForegroundInfo info) => _info = info;

    public ForegroundInfo GetForeground() => _info;
}