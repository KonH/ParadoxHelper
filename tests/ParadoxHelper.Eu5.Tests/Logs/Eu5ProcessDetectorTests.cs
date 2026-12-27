using ParadoxHelper.Eu5.Logs;

namespace ParadoxHelper.Eu5.Tests.Logs;

public sealed class Eu5ProcessDetectorTests
{
    [Fact]
    public void IsRunning_does_not_throw()
    {
        _ = new Eu5ProcessDetector().IsRunning;
    }
}
