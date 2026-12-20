using LocalExile.Client.Sdk;

namespace FilthyCheater.Client;

/// <summary>The one <see cref="IClientMod"/> LECE loads from this assembly; each cheat hangs off it.</summary>
public sealed class CheaterClient : IClientMod
{
    AutoKeys? _autoKeys;
    Combat? _combat;

    public void Load(IClientContext context)
    {
        MapHack.Load(context);
        _autoKeys = new AutoKeys(context);
        _combat = new Combat(context);
    }

    public void Unload()
    {
        _combat?.Dispose();
        _autoKeys?.Dispose();
        MapHack.Unload();
    }
}
