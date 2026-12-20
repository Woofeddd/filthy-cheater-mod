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
