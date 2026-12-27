using ParadoxHelper.App.Overlay;

namespace ParadoxHelper.App.Tests;

public sealed class ForegroundMatcherTests
{
  private static readonly IntPtr OverlayHwnd = new(4242);
  private static readonly IntPtr OtherHwnd = new(1111);

  [Theory]
  [InlineData("eu5", "eu5", true)]
  [InlineData("eu5.exe", "eu5", true)]
  [InlineData("EU5", "eu5", true)]
  [InlineData("notepad", "eu5", false)]
  public void ProcessNameMatches_cases(string foreground, string target, bool expected)
  {
    Assert.Equal(expected, ForegroundMatcher.ProcessNameMatches(foreground, target));
  }

  [Fact]
  public void ShouldShowOverlay_when_target_foreground()
  {
    var fg = new ForegroundInfo(OtherHwnd, "notepad");
    Assert.True(ForegroundMatcher.ShouldShowOverlay(fg, "notepad", OverlayHwnd, interactiveMode: false));
  }

  [Fact]
  public void ShouldShowOverlay_when_overlay_foreground_and_interactive()
  {
    var fg = new ForegroundInfo(OverlayHwnd, "ParadoxHelper");
    Assert.True(ForegroundMatcher.ShouldShowOverlay(fg, "eu5", OverlayHwnd, interactiveMode: true));
  }

  [Fact]
  public void ShouldShowOverlay_when_overlay_reported_as_foreground_in_passive_mode()
  {
    var fg = new ForegroundInfo(OverlayHwnd, "ParadoxHelper");
    Assert.True(ForegroundMatcher.ShouldShowOverlay(fg, "eu5", OverlayHwnd, interactiveMode: false));
  }

  [Fact]
  public void ShouldShowOverlay_false_when_process_unknown()
  {
    var fg = new ForegroundInfo(OtherHwnd, null);
    Assert.False(ForegroundMatcher.ShouldShowOverlay(fg, "eu5", OverlayHwnd, interactiveMode: false));
  }
}