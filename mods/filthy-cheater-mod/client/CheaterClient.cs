using LocalExile.Client.Sdk;

namespace FilthyCheater.Client;

/// <summary>The one <see cref="IClientMod"/> LECE loads from this assembly; each cheat hangs off it.</summary>
public sealed class CheaterClient : IClientMod
{
    public void Load(IClientContext context) => MapHack.Load(context);

    public void Unload() => MapHack.Unload();
}
