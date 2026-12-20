# Filthy Cheater Mod

Cheats for LocalExile, split out of LE.trade (the MapHack lived in LE.trade up to 0.4.10).

Everything needs LECE and is switched in LECE's mod menu in game.

- **MapHack (F9):** map outline, dotted trace lines to waypoints, checkpoints, exits, objectives and bosses, monsters
  and packs on the map, red stars on items your filter marks.
- **Map icons:** shrines, strongboxes, essences, breaches, rituals, expeditions and other league mechanics, waypoints and
  exits as colored glyphs, also the ones the game hides until you find them; names on the large map (Tab).
- **Auto Keys (F10, off by default):** life and mana flask below a percentage, utility flasks when their effect ran out,
  buff skills when the buff is missing (`T=blood_rage, R=steelskin`), skills on a timer near rares and uniques
  (`Q=4`), chicken (`/exit`) below a life percentage. Never in town or hideout, in chat or while dead.
- **Combat and run info:** life bars over rares and uniques, a list of the elites near you, DPS meter (life the enemies
  around you lose per second, peak, total), time in the area, kills, experience per hour.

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

Asserts for the client's rule parsing, key names, icon kinds and number format.

## Release

```
scripts/package-release.ps1 -LocalExileRoot <LocalExile folder>
```

Builds `release/filthy-cheater-mod-<version>.zip` (+ `.sha256`): attach it to a full GitHub release tagged
`filthy-cheater-mod-v<version>` on the commit whose `mod.json` and `mods.json` carry that version.
