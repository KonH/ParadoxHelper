using System.Diagnostics;
using System.Runtime.InteropServices;

namespace ParadoxHelper.Agents.Claude;

internal static class ProcessTree
{
    public static int[] SelfAndDescendants(int pid) =>
        OperatingSystem.IsWindows() ? WindowsSelfAndDescendants(pid) : [pid];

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

    public static string DescribeAliveUnder(string directory)
    {
        var full = Path.GetFullPath(directory);
        List<string> alive = [];
        foreach (var process in Process.GetProcesses())
        {
            try
            {
                string? file = null;
                try { file = process.MainModule?.FileName; }
                catch (System.ComponentModel.Win32Exception) { }
                catch (InvalidOperationException) { }
                if (file is not null && file.StartsWith(full, StringComparison.OrdinalIgnoreCase))
                    alive.Add($"{process.ProcessName} ({process.Id}) {file}");
            }
            finally { process.Dispose(); }
        }
        return alive.Count == 0
            ? "no process image paths under the layout"
            : string.Join("; ", alive);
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

    private static int[] WindowsSelfAndDescendants(int pid)
    {
        var snapshot = CreateToolhelp32Snapshot(SnapProcess, 0);
        if (snapshot is 0 or -1)
            throw new InvalidOperationException($"Could not snapshot processes ({Marshal.GetLastPInvokeError()}).");
        Dictionary<int, List<int>> children = [];
        try
        {
            var entry = new ProcessEntry32 { Size = Marshal.SizeOf<ProcessEntry32>() };
            if (!Process32First(snapshot, ref entry))
                throw new InvalidOperationException($"Could not read process snapshot ({Marshal.GetLastPInvokeError()}).");
            do
            {
                if (!children.TryGetValue(entry.ParentProcessId, out var list))
                    children[entry.ParentProcessId] = list = [];
                list.Add(entry.ProcessId);
            } while (Process32Next(snapshot, ref entry));
        }
        finally { CloseHandle(snapshot); }

        List<int> tree = [];
        Queue<int> pending = new();
        HashSet<int> seen = [];
        pending.Enqueue(pid);
        while (pending.Count > 0)
        {
            var current = pending.Dequeue();
            if (!seen.Add(current)) continue;
            tree.Add(current);
            if (children.TryGetValue(current, out var kids))
                foreach (var kid in kids) pending.Enqueue(kid);
        }
        return [.. tree];
    }
}
