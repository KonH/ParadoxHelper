using ParadoxHelper.Core;

namespace ParadoxHelper.Core.Tests;

public sealed class SaveAgeFormatterTests
{
    [Theory]
    [InlineData(0, "just now")]
    [InlineData(30, "just now")]
    [InlineData(59, "just now")]
    [InlineData(60, "1 min ago")]
    [InlineData(12 * 60, "12 min ago")]
    [InlineData(59 * 60, "59 min ago")]
    [InlineData(60 * 60, "1 h ago")]
    [InlineData(5 * 60 * 60, "5 h ago")]
    [InlineData(23 * 60 * 60, "23 h ago")]
    [InlineData(24 * 60 * 60, "1 d ago")]
    [InlineData(900 * 60 * 60, "37 d ago")]
    [InlineData(37 * 24 * 60 * 60, "37 d ago")]
    public void FormatAgo_uses_compact_units(int seconds, string expected) =>
        Assert.Equal(expected, SaveAgeFormatter.FormatAgo(TimeSpan.FromSeconds(seconds)));

    [Fact]
    public void Negative_age_is_just_now() =>
        Assert.Equal("just now", SaveAgeFormatter.FormatAgo(TimeSpan.FromMinutes(-3)));

    [Theory]
    [InlineData(23 * 60 * 60, "23 h")]
    [InlineData(24 * 60 * 60, "1 d")]
    [InlineData(900 * 60 * 60, "37 d")]
    public void FormatCompact_matches_ago_units(int seconds, string expected) =>
        Assert.Equal(expected, SaveAgeFormatter.FormatCompact(TimeSpan.FromSeconds(seconds)));
}
