if (args.Contains("--version"))
{
    File.WriteAllText(Path.Combine(AppContext.BaseDirectory, $"version-{Environment.ProcessId}.started"), "");
    await Task.Delay(Timeout.InfiniteTimeSpan);
}

if (args.Contains("forever"))
{
    Console.WriteLine(Environment.ProcessId);
    while (true)
    {
        Console.WriteLine("streaming-output");
        await Task.Delay(10);
    }
}

if (args.Contains("success"))
{
    Console.Out.WriteLine("successful-output");
    Console.Error.WriteLine("error word in a warning");
    return 0;
}

Console.Out.WriteLine("partial-melt-output");
Console.Error.WriteLine("melt-failed-stderr");
return 1;
