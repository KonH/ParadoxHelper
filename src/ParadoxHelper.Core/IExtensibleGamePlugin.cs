using ParadoxHelper.Core.Plugins;

namespace ParadoxHelper.Core;

/// <summary>A game plugin that accepts extension plugins (<c>extends</c> in their manifest).</summary>
public interface IExtensibleGamePlugin : IGamePlugin
{
    /// <summary>Adds everything the extension contributes, or throws and changes nothing.</summary>
    void AddExtension(LoadedPlugin extension);
}
