using System.Diagnostics;
using System.Runtime.InteropServices;

namespace ParadoxHelper.Core.Agents;

public static class ProcessTree
{
    /// <summary>
    /// Kills the process and its descendants and returns their ids for <see cref="WaitForExitAsync"/>.
    /// Works after the process itself has exited: its open handle keeps the id from being reused.
    /// </summary>
    public static int[] Kill(Process process)
    {
        int[] tree;
        try { tree = OperatingSystem.IsWindows() ? WindowsSelfAndDescendants(process.Id, process.StartTime) : [process.Id]; } // snapshot before kill; Windows reparents children after the parent exits
        catch (InvalidOperationException) { tree = [process.Id]; }
        foreach (var id in tree)
        {
            try
            {
                using var descendant = Process.GetProcessById(id);
                if (!descendant.HasExited) descendant.Kill(entireProcessTree: true);
            }
            catch (ArgumentException) { }
            catch (InvalidOperationException) { }
            catch (System.ComponentModel.Win32Exception) { }
        }
        return tree;
    }

    public static int[] SelfAndDescendants(int pid) =>
        OperatingSystem.IsWindows() ? WindowsSelfAndDescendants(pid, TryStartTime(pid)) : [pid];

    public static async Task WaitForExitAsync(IReadOnlyList<int> ids, TimeSpan timeout)
    {
        using var cts = new CancellationTokenSource(timeout);
        try
        {
            foreach (var id in ids)
            {
                Process? process = null;
                try { process = Process.GetProcessById(id); }
                catch (ArgumentException) { continue; }
                using (process)
                    await process.WaitForExitAsync(cts.Token);
            }
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested)
        {
            throw new TimeoutException($"Process tree did not exit within {timeout}: {DescribeAlive(ids)}");
        }
    }

    public static string DescribeAlive(IEnumerable<int> ids)
    {
        List<string> alive = [];
        foreach (var id in ids)
        {
            try
            {
                using var process = Process.GetProcessById(id);
                if (!process.HasExited) alive.Add($"{process.ProcessName} ({id})");
            }
            catch (ArgumentException) { }
            catch (InvalidOperationException) { }
        }
        return alive.Count == 0 ? "no remaining processes" : string.Join(", ", alive);
    }

    private const uint SnapProcess = 2;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct ProcessEntry32
    {
        public int Size;
        public int Usage;
        public int ProcessId;
        public nuint DefaultHeapId;
        public int ModuleId;
        public int Threads;
        public int ParentProcessId;
        public int PriClassBase;
        public int Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
        public string ExeFile;
    }

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern nint CreateToolhelp32Snapshot(uint flags, uint processId);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool Process32First(nint snapshot, ref ProcessEntry32 entry);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool Process32Next(nint snapshot, ref ProcessEntry32 entry);

    [DllImport("kernel32.dll")]
    private static extern bool CloseHandle(nint handle);

    // ParentProcessId alone is not enough: Windows keeps a dead parent's PID, and PIDs are reused.
    // A child is kept only when its start time is not earlier than its parent's; unread times are excluded.
    internal static int[] SelfAndDescendants(
        int rootPid,
        IEnumerable<(int Pid, int ParentPid, DateTime? StartTime)> snapshot)
    {
        Dictionary<int, DateTime?> startTimes = [];
        Dictionary<int, List<(int Pid, DateTime? StartTime)>> children = [];
        foreach (var (pid, parentPid, startTime) in snapshot)
        {
            startTimes[pid] = startTime;
            if (!children.TryGetValue(parentPid, out var list))
                children[parentPid] = list = [];
            list.Add((pid, startTime));
        }

        List<int> tree = [];
        Queue<int> pending = new();
        HashSet<int> seen = [];
        pending.Enqueue(rootPid);
        while (pending.Count > 0)
        {
            var current = pending.Dequeue();
            if (!seen.Add(current)) continue;
            tree.Add(current);
            if (!children.TryGetValue(current, out var kids)) continue;
            startTimes.TryGetValue(current, out var parentStart);
            foreach (var (kid, kidStart) in kids)
            {
                if (kidStart is null || parentStart is null) continue;
                if (kidStart.Value < parentStart.Value) continue;
                pending.Enqueue(kid);
            }
        }
        return [.. tree];
    }

    private static int[] WindowsSelfAndDescendants(int pid, DateTime? rootStart)
    {
        var snapshot = CreateToolhelp32Snapshot(SnapProcess, 0);
        if (snapshot is 0 or -1)
            throw new InvalidOperationException($"Could not snapshot processes ({Marshal.GetLastPInvokeError()}).");
        List<(int Pid, int ParentPid, DateTime? StartTime)> entries = [];
        try
        {
            var entry = new ProcessEntry32 { Size = Marshal.SizeOf<ProcessEntry32>() };
            if (!Process32First(snapshot, ref entry))
                throw new InvalidOperationException($"Could not read process snapshot ({Marshal.GetLastPInvokeError()}).");
            do
                if (entry.ProcessId != pid) entries.Add((entry.ProcessId, entry.ParentProcessId, TryStartTime(entry.ProcessId)));
            while (Process32Next(snapshot, ref entry));
        }
        finally { CloseHandle(snapshot); }

        return SelfAndDescendants(pid, [.. entries, (pid, 0, rootStart)]);
    }

    private static DateTime? TryStartTime(int pid)
    {
        try
        {
            using var process = Process.GetProcessById(pid);
            return process.StartTime;
        }
        catch (ArgumentException) { return null; }
        catch (InvalidOperationException) { return null; }
        catch (System.ComponentModel.Win32Exception) { return null; }
    }
}
