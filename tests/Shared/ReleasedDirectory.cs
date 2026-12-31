using System.Diagnostics;

namespace ParadoxHelper.Tests;

/// <summary>Windows releases the files and the folder of an exited process a moment after its exit.</summary>
internal static class ReleasedDirectory
{
    public static void Delete(string path)
    {
        var clock = Stopwatch.StartNew();
        while (true)
        {
            try
            {
                Directory.Delete(path, recursive: true);
                return;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException && clock.Elapsed < TimeSpan.FromSeconds(10))
            {
                Thread.Sleep(100);
            }
        }
    }
}
