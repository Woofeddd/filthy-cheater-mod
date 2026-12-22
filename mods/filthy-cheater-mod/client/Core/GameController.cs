using System.Numerics;
using LocalExile.Client.Sdk;
using LocalExile.Client.Sdk.Engine;

namespace FilthyCheater.Core;

/// <summary>What plugins see of the game.</summary>
public sealed class GameController
{
    internal GameController(IClientContext context, SettingsContainer settings, CoreSettings core)
    {
        Context = context;
        Settings = settings;
        Core = core;
        SoundController = new SoundController(context.Game.Audio, core);
        Server = new ServerData(context);
        ItemData = new ItemData(context.Game.DatTables, context.Game.Files.ReadAllBytes);
        EntityListWrapper = new EntityListWrapper(context.Game.World);
        // Adds nothing to the game's tooltip: only tells which window it is.
        _tooltips = context.Game.Tooltips.RegisterItemTooltipAugmenter(tooltip =>
        {
            _itemTooltip = tooltip.PopupHandle;
            ItemTooltipVersion++;
            return [];
        });
    }

    readonly IDisposable _tooltips;
    nint _itemTooltip;

    /// <summary>Grows with every item tooltip the game builds.</summary>
    public int ItemTooltipVersion { get; private set; }

    /// <summary>Where the game's item tooltip is, while one is open (screen pixels).</summary>
    public bool TryGetItemTooltip(out Vector2 min, out Vector2 max)
    {
        min = max = default;
        return _itemTooltip != 0 && Game.Hover.HoveredItem is not null && Game.Ui.WrapControl(_itemTooltip) is { Visible: true } popup && TryGetScreenRect(popup.Rect, out min, out max);
    }

    internal void Dispose()
    {
        _tooltips.Dispose();
        Server.Dispose();
    }

    /// <summary>LECE's context: server channel, scheduler, mod folder.</summary>
    public IClientContext Context { get; }

    /// <summary>LECE's game services: world, player, buffs, inventory, terrain, camera, input, audio, screens.</summary>
    public IGameServices Game => Context.Game;

    public SettingsContainer Settings { get; }
    public EntityListWrapper EntityListWrapper { get; }
    public IReadOnlyCollection<WorldEntitySnapshot> Entities => EntityListWrapper.Entities;
    public WorldEntitySnapshot? Player => EntityListWrapper.Player;
    public AreaInfo? Area { get; private set; }

    /// <summary>A color for the area's name, if a plugin found something special in it.</summary>
    public uint? AreaColorName { get; set; }

    /// <summary>In an area with a player; Tick and Render only come then.</summary>
    public bool InGame { get; private set; }

    /// <summary>In an area with enemies: not in town, not in a hideout.</summary>
    public bool InCombatArea => InGame && Area is { IsTown: false, IsHideout: false };

    /// <summary>Seconds since the frame before.</summary>
    public float DeltaTime { get; internal set; }

    /// <summary>Panels one below the other left of the minimap: their right edge.</summary>
    public PluginPanel LeftPanel { get; } = new();

    /// <summary>The same below the minimap, for lines that end at its right edge.</summary>
    public PluginPanel UnderPanel { get; } = new();

    public PluginBridge PluginBridge { get; } = new();
    public SoundController SoundController { get; }

    /// <summary>Runs the coroutines, on the game thread.</summary>
    public Runner MainRunner { get; } = new("Main");

    /// <summary>What only the server knows; empty where the mod's server half is missing.</summary>
    public ServerData Server { get; }

    public ItemData ItemData { get; }

    /// <summary>Turns a virtual UI position (<c>IUiControl.Rect</c>) into screen pixels.</summary>
    public bool TryGetScreenRect(UiRect rect, out Vector2 min, out Vector2 max)
    {
        max = default;
        ICameraService camera = Game.Camera;
        bool ok = camera.TryVirtualUiToClientPixels(rect.X, rect.Y, out float x0, out float y0);
        min = new Vector2(x0, y0);
        if (!ok || !camera.TryVirtualUiToClientPixels(rect.X + rect.Width, rect.Y + rect.Height, out float x1, out float y1)) return false;
        max = new Vector2(x1, y1);
        return x1 > x0 && y1 > y0;
    }

    bool _noRawAccess;

    /// <summary>Reads the game's memory; false for what is not there. Also false where the player did not allow the mod to do that: have
    /// another way for them.</summary>
    public bool TryReadMemory<T>(nint address, out T value) where T : unmanaged
    {
        value = default;
        if (_noRawAccess || address == 0) return false;
        try { return Context.Raw.TryRead(address, out value); }
        catch (RawAccessDeniedException)
        {
            _noRawAccess = true;
            return false;
        }
    }

    internal CoreSettings Core { get; }

    /// <summary>What the plugins took since the last frame.</summary>
    internal double PluginMilliseconds { get; set; }

    internal void Refresh()
    {
        InGame = Game.Screens.IsInGame;
        Area = Game.Lifecycle.CurrentArea;
        EntityListWrapper.Player = InGame ? Game.World.GetLocalPlayer() : null;
        InGame &= Player is not null;
    }
}

/// <summary>Where the next panel starts; each plugin that draws there moves it down (in <c>Order</c>).</summary>
public sealed class PluginPanel
{
    public Vector2 StartDrawPoint { get; set; }
}

/// <summary>Functions plugins offer each other by name.</summary>
public sealed class PluginBridge
{
    readonly Dictionary<string, Delegate> _methods = [];

    public T? GetMethod<T>(string name) where T : Delegate => _methods.GetValueOrDefault(name) as T;

    public void SaveMethod(string name, Delegate method) => _methods[name] = method;
}
