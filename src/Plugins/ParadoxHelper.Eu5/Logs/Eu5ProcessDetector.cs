using System.Diagnostics;

namespace ParadoxHelper.Eu5.Logs;

public sealed class Eu5ProcessDetector : IEu5ProcessDetector
{
    public bool IsRunning => Process.GetProcessesByName("eu5").Length > 0;
}