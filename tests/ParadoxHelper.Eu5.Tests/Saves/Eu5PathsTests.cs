using ParadoxHelper.Eu5.Saves;

namespace ParadoxHelper.Eu5.Tests.Saves;

public sealed class Eu5PathsTests
{
    [Fact]
    public void Absolute_override_is_used_and_unset_uses_documents()
    {
        var absolute = Path.Combine(Path.GetTempPath(), "ParadoxHelper.Eu5");
        Assert.Equal(absolute, Eu5Paths.ResolveGameDirectory(absolute));
        Assert.EndsWith(Path.Combine("Paradox Interactive", "Europa Universalis V"), Eu5Paths.ResolveGameDirectory(null));
        Assert.Equal(Eu5Paths.ResolveGameDirectory(null), Eu5Paths.ResolveGameDirectory(""));
    }

    [Theory]
    [InlineData("eu5")]
    [InlineData(@".\eu5")]
    [InlineData(@"\eu5")]
    [InlineData("   ")]
    public void Relative_or_blank_override_fails_loudly(string value)
    {
        var error = Assert.Throws<InvalidOperationException>(() => Eu5Paths.ResolveGameDirectory(value));
        Assert.Contains("PARADOX_HELPER_EU5_DIR must be an absolute path", error.Message);
    }
}
