# Filthy Cheater Mod

Cheats for LocalExile, split out of LE.trade (the MapHack lived in LE.trade up to 0.4.10).

- **MapHack (F9, needs LECE):** map outline, dotted trace lines to waypoints, checkpoints, exits, objectives and bosses,
  monsters and packs on the map. Switches in LECE's mod menu in game.

## Build

```
dotnet build mods/filthy-cheater-mod -c Release -p:LocalExileRoot=<LocalExile folder>
```

Builds the server half into `<LocalExile>\Mods\Binaries\filthy-cheater-mod\` and, when the LECE SDK is there
(`-p:LeceSdk=<path>`), the client half into `<LocalExile>\Client\Mods\filthy-cheater-mod\`.

## Install

Waypoint: Mods > Browse, or "Another mod repository" with `github.com/Woofeddd/filthy-cheater-mod`. For the MapHack turn
LECE on in Waypoint -> Settings -> LECE first.

## Release

```
scripts/package-release.ps1 -LocalExileRoot <LocalExile folder>
```

Builds `release/filthy-cheater-mod-<version>.zip` (+ `.sha256`): attach it to a full GitHub release tagged
`filthy-cheater-mod-v<version>` on the commit whose `mod.json` and `mods.json` carry that version.
