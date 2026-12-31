namespace ParadoxHelper.App;

/// <summary>Copies the assemblies that plugins compile against to <c>&lt;data&gt;/sdk</c>: the single-file exe has none to reference.</summary>
internal static class PluginSdk
{
    public const string FolderName = "sdk";

    private static readonly string[] Assemblies = ["ParadoxHelper.Core.dll", "ParadoxHelper.Ui.dll", "plugins/eu5/ParadoxHelper.Eu5.dll"];

    public static void Export(string appDirectory, string dataDirectory)
    {
        var target = Directory.CreateDirectory(Path.Combine(dataDirectory, FolderName)).FullName;
        foreach (var relative in Assemblies)
        {
            var source = Path.Combine(appDirectory, relative);
            var destination = Path.Combine(target, Path.GetFileName(relative));
            if (!File.Exists(destination) || !File.ReadAllBytes(source).AsSpan().SequenceEqual(File.ReadAllBytes(destination)))
                File.Copy(source, destination, overwrite: true);
        }
    }
}
