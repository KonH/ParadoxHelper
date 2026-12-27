using ParadoxHelper.App.Overlay.Win32;

var hwnd = Win32Native.CreateWindowEx(0, "STATIC", "Overlay cross-process background", 0x10CF0000,
    40, 40, 900, 700, IntPtr.Zero, IntPtr.Zero, Win32Native.GetModuleHandle(null), IntPtr.Zero);
if (hwnd == IntPtr.Zero)
{
    throw new InvalidOperationException("Cannot create test background window.");
}
Win32Native.SetWindowPosTopMost(hwnd);
Console.WriteLine(hwnd.ToInt64());
_ = Task.Run(() =>
{
    while (Console.ReadLine() is { } line)
    {
        var coordinates = line.Split(' ').Select(int.Parse).ToArray();
        var hit = Win32Native.WindowFromPoint(new Win32Native.Point(coordinates[0], coordinates[1]));
        Console.WriteLine(Win32Native.GetAncestor(hit, 2).ToInt64());
    }
    Environment.Exit(0);
});
while (Win32Native.GetMessage(out var message, IntPtr.Zero, 0, 0))
{
    Win32Native.TranslateMessage(ref message);
    Win32Native.DispatchMessage(ref message);
}
