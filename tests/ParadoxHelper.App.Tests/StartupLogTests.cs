namespace ParadoxHelper.App.Tests;

public sealed class StartupLogTests
{
    [Fact]
    public void UnusableLogsFolderIsShownToTheUserAndStopsStartup()
    {
        var blocked = Path.GetTempFileName();
        try
        {
            var shown = new List<string>();
            Assert.Null(Program.StartLog(shown.Add, blocked));
            var message = Assert.Single(shown);
            Assert.StartsWith("ParadoxHelper could not start diagnostic logging: Could not create diagnostic logs folder", message);
            Assert.Contains(blocked, message);
        }
        finally
        {
            File.Delete(blocked);
        }
    }
}
