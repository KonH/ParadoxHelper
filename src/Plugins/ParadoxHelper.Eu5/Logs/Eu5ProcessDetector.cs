using System.Diagnostics;

namespace ParadoxHelper.Eu5.Logs;

public sealed class Eu5ProcessDetector : IEu5ProcessDetector
{
    public bool IsRunning
    {
        get
        {
            var processes = Process.GetProcessesByName("eu5");
            try
            {
                return processes.Length > 0;
            }
            finally
            {
                foreach (var process in processes)
                    process.Dispose();
            }
        }
    }
}
