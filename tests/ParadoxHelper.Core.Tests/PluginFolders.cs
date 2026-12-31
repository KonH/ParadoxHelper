using System.Runtime.CompilerServices;
using System.Runtime.Loader;

namespace ParadoxHelper.Core.Tests;

internal static class PluginFolders
{
    /// <summary>Unloads the plugins under a folder and deletes it.</summary>
    public static void Delete(string root)
    {
        var contexts = Unload(root);
        for (var attempt = 0; attempt < 10 && contexts.Any(context => context.IsAlive); attempt++)
            Collect();
        Assert.All(contexts, context => Assert.False(context.IsAlive, "Test plugin context did not unload."));

        for (var attempt = 1; ; attempt++)
        {
            try
            {
                Directory.Delete(root, true);
                return;
            }
            // Windows releases a DLL some collections after its load context is gone.
            catch (UnauthorizedAccessException) when (attempt < 100)
            {
                Collect();
                Thread.Sleep(20);
            }
        }
    }

    private static void Collect()
    {
        GC.Collect();
        GC.WaitForPendingFinalizers();
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference[] Unload(string root)
    {
        var contexts = AssemblyLoadContext.All.Where(context => context.IsCollectible &&
            context.Assemblies.Any(assembly => assembly.Location.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)))
            .ToArray();
        var references = contexts.Select(context => new WeakReference(context)).ToArray();
        foreach (var context in contexts)
            context.Unload();
        return references;
    }
}
