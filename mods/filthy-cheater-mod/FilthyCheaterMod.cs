using GameServer.Modding;

namespace FilthyCheater;

/// <summary>Cheats for LocalExile. Server half: MapMobs for the MapHack overlay (client/).</summary>
public sealed class FilthyCheaterMod : IMod, IDisposable
{
    MapMobs? _mapMobs;

    public void Load(IModContext mod)
    {
        CopyClientSettings(mod);
        _mapMobs = new MapMobs(mod);
    }

    public void Dispose() => _mapMobs?.Dispose();

    /// <summary>The client half reads its switches from Client\Mods\filthy-cheater-mod\settings.json, which a Waypoint install
    /// does not write: the release carries it as client-settings.json here, copied over before the client starts.</summary>
    static void CopyClientSettings(IModContext mod)
    {
        string source = Path.Combine(mod.Folder, "client-settings.json");
        string clientMod = Path.Combine(GameServer.Core.ServerConfig.ClientFolder, "Mods", mod.Manifest.Id);
        if (!File.Exists(source) || !Directory.Exists(clientMod)) return;
        string target = Path.Combine(clientMod, "settings.json");
        try
        {
            if (File.Exists(target) && File.ReadAllText(target) == File.ReadAllText(source)) return;
            File.Copy(source, target, true);
            mod.Log($"client settings copied to {target}");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { mod.Log($"client settings not copied: {e.Message}"); }
    }
}
