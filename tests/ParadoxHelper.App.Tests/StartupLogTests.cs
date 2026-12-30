using System.Diagnostics;

namespace ParadoxHelper.App.Tests;

public sealed class StartupLogTests
{
    [Fact, Trait("Category", "Integration")]
    public async Task UnusableLogsFolderShowsAnErrorDialogAndExitsWithAnError()
    {
        var cancellation = TestContext.Current.CancellationToken;
        var data = Directory.CreateTempSubdirectory("ParadoxHelper.StartupLogTests");
        try
        {
            File.WriteAllText(Path.Combine(data.FullName, "logs"), "not a folder");
            var start = new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, "ParadoxHelper.exe"))
            {
                UseShellExecute = false,
                RedirectStandardError = true
            };
            start.Environment["PARADOX_HELPER_DATA_DIR"] = data.FullName;
            using var process = Process.Start(start)!;
            try
            {
                var deadline = DateTime.UtcNow.AddSeconds(30);
                while (process.MainWindowHandle == 0)
                {
                    Assert.False(process.HasExited, "ParadoxHelper.exe exited without showing an error dialog.");
                    Assert.True(DateTime.UtcNow < deadline, "ParadoxHelper.exe showed no error dialog.");
                    await Task.Delay(50, cancellation);
                    process.Refresh();
                }

                Assert.Equal("ParadoxHelper", process.MainWindowTitle);
                Assert.True(process.CloseMainWindow());
                await process.WaitForExitAsync(cancellation).WaitAsync(TimeSpan.FromSeconds(10), cancellation);
                Assert.Equal(1, process.ExitCode);
                Assert.Contains("could not start diagnostic logging: Could not create diagnostic logs folder", await process.StandardError.ReadToEndAsync(cancellation));
            }
            finally
            {
                if (!process.HasExited) process.Kill();
            }
        }
        finally
        {
            data.Delete(recursive: true);
        }
    }
}
