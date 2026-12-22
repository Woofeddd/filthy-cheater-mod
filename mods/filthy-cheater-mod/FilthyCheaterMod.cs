using GameServer.Modding;

namespace FilthyCheater;

/// <summary>Cheats for LocalExile. Server half: what the client's plugins need and the game's client does not know.</summary>
public sealed class FilthyCheaterMod : IMod, IDisposable
{
    MapMobs? _mapMobs;
    PluginData? _pluginData;

    public void Load(IModContext mod)
    {
        _mapMobs = new MapMobs(mod);
        _pluginData = new PluginData(mod);
    }

    public void Dispose()
    {
        _mapMobs?.Dispose();
        _pluginData?.Dispose();
    }
}
