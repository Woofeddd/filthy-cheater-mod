# Filthy Cheater Mod

A plugin framework for LocalExile in the style of ExileApi / PoeHud, with cheats as built-in plugins, split out of LE.trade (the MapHack lived in LE.trade up to 0.4.10).

Everything needs LECE 1.8.1 or newer. The settings window "HUD S3ttings" opens with **F12** (or together with LECE's overlay,
Insert): Core, ThemeEditor and the plugins with their switches on the left, the chosen page on the right. Settings are kept
per profile, one file per plugin.

## Built-in plugins

After [ExileApiPlugins](https://github.com/Qvin0000/ExileApiPlugins), with the same names and settings; off until you turn them on
where marked:

- **AdvancedTooltip** (off): item level, tier and range of every mod, weapon DPS.
- **AdvancedUberLabLayout** (Delete): the day's Labyrinth of your own server.
- **Dev Tree** (off; Num9, Num6, Num5): shows what a plugin can read.
- **DPSMeter** (off), **KillCounter** (off), **MiscInformation**, **XPBar**, **Skill DPS**: numbers about you and the area.
- **EliteBar** (off), **HealthBars** (off): life of the enemies around.
- **IconsBuilder** and **MinimapIcons** (off): icons on the map; the first decides which, the second draws them, with the
  pictures of your installed game.
- **ItemAlert**: the drops your item filter marks. **PreloadAlert** (F5): what is in the area.
- **MapsExchange**: three equal maps in the stash, completed maps, and beside the open Atlas what you own of each map and what is
  still to do.
- **PassiveSkillTreePlanter**: what is missing of a build and what does not belong to it, from any link or code Path of Building takes: tree addresses
  (pathofexile.com, poeplanner.com, poeskilltree.com, poeurl.com), build links (pobb.in, pastebin.com, poe.ninja, maxroll.gg,
  pob.codes, rentry.co, poedb.tw) and build codes. A build link is loaded from that site once, when you press the button.
- **Pickit** (off; hold F1): picks up items. **Stashie** (off; F3): puts items into the stash tabs you choose.
- **Radar**, after ExileApi's plugin of that name: outline of the whole area on the map, named targets, and the ways to them on
  the map and on the ground. The targets are in `Radar\targets.json` in the mod's data folder; the file of the original fits.
  Named terrain needs the mod's server half and an area the server generated itself.

The mod does not ask for LECE's raw memory access, which the mod catalogue does not allow. So it cannot see how far you zoomed: set
the map's zoom once by hand in MinimapIcons; the PassiveSkillTreePlanter and MapsExchange show lists instead of marks on the
passive tree and the Atlas.

Own pictures: put ExileApi's texture files you have (`healthbar.png`, `healthbar_bg.png`, `directions.png`, `currency.png`, `item_icons.png`,
`sprites.png`, `preload-new.png`, `preload-end.png`, `menu-colors.png`) into `textures` in the mod's data folder. The mod brings
none; without them it draws its own shapes.

Our own:

- **MapHack** (off; F9): map outline, trace lines to exits, objectives and bosses, monsters, icons also of what the game hides.
- **Auto Keys** (off; F10): flasks, buff and timed skills, chicken (`/exit`). Never in town or hideout, in chat or while dead.

Pickit, Stashie and Auto Keys press keys and mouse buttons for you.

## Your own plugins

Plugins live in `<LocalExile>\Client\Mods\.data\filthy-cheater-mod\Plugins\` and survive updates of the mod:

- `Source\<Name>\<Name>.csproj`: built at every start and with Core > Compile Source now. Needs the .NET 10 SDK.
- `Compiled\<Name>\<Name>.dll`: loaded as it is, no SDK needed.

New and changed DLLs are loaded while you play. A plugin has full access to your computer, like any program: only use
ones you trust.

Start with [examples/HelloPlugin](examples/HelloPlugin): copy the folder to `Source`. The project file is one line, the
mod writes the references beside it. A whole plugin:

```csharp
public sealed class MySettings : ISettings
{
    public ToggleNode Enable { get; set; } = new(true);
    public RangeNode<int> Size { get; set; } = new(14, 5, 50);
}

public sealed class MyPlugin : BaseSettingsPlugin<MySettings>
{
    public override void Render()
    {
        foreach (var e in GameController.EntityListWrapper.Enemies(cells: 60))
            if (GameController.Game.Camera.TryWorldToScreen(e.Position, out float x, out float y))
                Graphics.DrawCircle(new(x, y), Settings.Size, OverlayColors.Bad);
    }
}
```

| | |
|---|---|
| Override | `OnLoad`, `Initialise`, `Tick`, `Render`, `AreaChange`, `EntityAdded`, `EntityRemoved`, `OnSettingsChanged`, `DrawSettings`, `ReceiveEvent`, `OnUnload` |
| Settings | `ToggleNode`, `RangeNode<int/float>`, `HotkeyNode`, `ColorNode`, `ListNode`, `ChoicesNode`, `TextNode`, `TextsNode`, `ColorsNode`, `ButtonNode`, `EmptyNode` (heading); label, tooltip and group with `[Menu]` |
| `GameController` | `Player`, `Entities`, `EntityListWrapper` (`Enemies`, `Distance`, `IsHostile`, `GetName`), `Area`, `InCombatArea`, `LeftPanel`, `UnderPanel`, `PluginBridge`, `MainRunner` (coroutines), `SoundController`, `ItemData`, `Server`, `Game` (all of LECE's services) |
| `Graphics` | `DrawText`, `DrawLine`, `DrawBox`, `DrawFrame`, `DrawCircle`, `DrawImage` (PNG), `LowLevel` (ImGui windows, tables, plots) |

A plugin that keeps throwing is stopped; the others go on. Core > Show debug window shows what each one costs per frame.

Plugins made for ExileApi do not run unchanged: they read the memory of the game, here LECE's services take that place.

## Credits

The ideas, the names, the menu and what the built-in plugins do come from these projects. Thank you to their authors:

- [ExileApi](https://github.com/Qvin0000/ExileApi) by Qvin0000, which grew out of PoeHud, with Stridemann, zaafar, TehCheat, sychotixdev and
  the other [contributors](https://github.com/Qvin0000/ExileApi/graphs/contributors).
- [ExileApiPlugins](https://github.com/Qvin0000/ExileApiPlugins) by Stridemann, Qvin0000 and DaxxTrias.
- [Radar](https://github.com/exApiTools/Radar) by instantsc, DetectiveSquirrel, ChandlerFerry, sTafnio and Eric5766.

The code here is written anew for LECE; none of their code, pictures or target lists is in this repository. They have nothing to
do with this mod: please report problems here, not to them.

## Build

```
dotnet build mods/filthy-cheater-mod -c Release -p:LocalExileRoot=<LocalExile folder>
```

Builds the server half into `<LocalExile>\Mods\Binaries\filthy-cheater-mod\` and, when the LECE SDK is there
(`-p:LeceSdk=<path>`), the client half into `<LocalExile>\Client\Mods\filthy-cheater-mod\`.

## Install

Waypoint: Mods > Browse, or "Another mod repository" with `github.com/Woofeddd/filthy-cheater-mod`. For the MapHack turn
LECE on in Waypoint -> Settings -> LECE first.

## Check

```
dotnet run --project tests/selfcheck -c Release
```

Asserts for the pure logic (`-- logic`), then (`-- host`) the built client DLL with all plugins in LECE's own host with a simulated game: menu, hotkeys, settings,
profiles, compiling and reloading a plugin. Needs the LECE repository built in Release beside the SDK (`-p:LeceHostDir=`).

## Release

```
scripts/package-release.ps1 -LocalExileRoot <LocalExile folder>
```

Builds `release/filthy-cheater-mod-<version>.zip` (+ `.sha256`): attach it to a full GitHub release tagged
`filthy-cheater-mod-v<version>` on the commit whose `mod.json` and `mods.json` carry that version.
