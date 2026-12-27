using ParadoxHelper.Core;

namespace ParadoxHelper.Mcp.Tests;

public sealed class AppPathsTests
{
    [Fact]
    public void AbsoluteOverrideIsUsedAndUnsetUsesLocalAppData()
    {
        var absolute = Path.Combine(Path.GetTempPath(), "ParadoxHelper.Data");
        Assert.Equal(absolute, AppPaths.ResolveDataDirectory(absolute));
        Assert.EndsWith("ParadoxHelper", AppPaths.ResolveDataDirectory(null));
        Assert.Equal(AppPaths.ResolveDataDirectory(null), AppPaths.ResolveDataDirectory(""));
    }

    [Theory]
    [InlineData("data")]
    [InlineData(@".\data")]
    [InlineData(@"\data")]
    [InlineData("   ")]
    public void RelativeOrBlankOverrideFailsLoudly(string value)
    {
        var error = Assert.Throws<InvalidOperationException>(() => AppPaths.ResolveDataDirectory(value));
        Assert.Contains("PARADOX_HELPER_DATA_DIR must be an absolute path", error.Message);
    }
}
