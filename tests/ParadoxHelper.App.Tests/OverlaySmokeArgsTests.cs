namespace ParadoxHelper.App.Tests;

public sealed class OverlaySmokeArgsTests
{
    [Fact]
    public void TryGetOverlaySmokeProcessName_default_eu5()
    {
        var found = Program.TryGetOverlaySmokeProcessName(["--overlay-smoke"], out var name, out var remaining);
        Assert.True(found);
        Assert.Equal("eu5", name);
        Assert.Empty(remaining);
    }

    [Fact]
    public void TryGetOverlaySmokeProcessName_custom_process()
    {
        var found = Program.TryGetOverlaySmokeProcessName(["--overlay-smoke", "notepad", "--other"], out var name, out var remaining);
        Assert.True(found);
        Assert.Equal("notepad", name);
        Assert.Equal(["--other"], remaining);
    }
}