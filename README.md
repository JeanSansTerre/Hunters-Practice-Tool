# Hunter's Practice Tool

A practice tool for **Bloodborne on the PC ports**, made for no-hit run practice: no death, boss HP control, warps, items, menus anywhere, Chalice dungeons without the grind, and global hotkeys for everything.

It runs next to the game as its own window, finds the game by itself, and works at any frame rate (30, 60 or uncapped).

> **Offline practice only.** Don't use it while playing online.

<img src="docs/cheats-tab-compact.png" alt="Hunter's Practice Tool, Cheats tab" width="640">

## Download

**[Download the latest release (HuntersPracticeTool.exe)](https://github.com/JeanSansTerre/Hunters-Practice-Tool/releases/latest/download/HuntersPracticeTool.exe)**

A single exe: nothing to install or unzip. Put it in its own folder (it saves `HuntersPracticeTool.settings.json` next to itself).
Windows SmartScreen may warn that the exe isn't signed: click **More info**, then **Run anyway**.

The tool updates itself: **Settings > Updates > Check for updates**. Tick **Get test builds** for the newest test build instead of the latest release.

## Requirements

- Windows 10 or 11, 64-bit.
- Bloodborne **CUSA03173 v1.09** running on a PC port. Tested on **LanternEngine 0.9.43**; the Mrsuss60 Windows port and bbhost are recognised too.

## Features

- **Cheats:** no death, no damage, one-shot kill, infinite stamina, bullets, poise and items, stealth; jump on L3, no roll / dash / backstep; status effect immunities (slow poison, rapid poison, frenzy); everyone and enemy switches (no death, no damage, don't attack, don't move, AI off...); no clip; game, character and enemy speed; new characters start in NG+7. Cheats stay ticked until you close the tool.
- **Player:** live HP, set HP, stats (through the game's own level-up), Blood Echoes and Insight; repair or break either hand's weapon; give Blood Bullets; save and load your position.
- **Enemies:** set boss HP (full, 75%, 50%, 25%, kill), bosses no death / no damage, Shadows of Yharnam HP set up at the start of every fight, kill Rom's spiders phase by phase, **Repeat last action** (a boss or your lock-on target repeats the same attack), and floating **boss and target windows** with HP, poise, status buildups and breakable limbs.
- **Warps:** every lamp (even unlit ones), every boss fog gate, and your own saved spots.
- **Items:** give any item, weapon (with upgrade level and Normal / Lost / Uncanny) or blood gem.
- **Menus:** open the Hunter's Dream menus anywhere (messenger shops, storage, level up, upgrade, blood gems, memory altar, repair, haze extractor...).
- **Debug:** the game's own debug views (hitboxes, collision, navmeshes, enemy sight...).
- **Chalices:** give all chalices and ritual materials, cheap rituals, enter any altar's dungeon, warp to any layer, boss gates always open.
- **Hotkeys:** a global hotkey for every action, grouped by tab, that also sets cheats before the game starts, with duplicate keys flagged. Optional controller shortcut to close the game.
- **Skins:** Old Hunters (teal, the default), Hunter's Dream, Cosmos, Cainhurst and Blood Moon, in Settings.

Hover the **(i)** icons in the tool for details on each feature.

## Build it yourself

Needs the .NET 8 SDK.

```
dotnet publish src/HuntersPracticeTool/HuntersPracticeTool.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o publish
```

## How it works

All the PC ports run the unmodified v1.09 game code natively, so the game's data layout is the same on every port; only where the game image sits in memory changes.
The tool finds the image base with a signature scan and reads and writes game memory with `ReadProcessMemory` / `WriteProcessMemory`. Offsets are in `src/HuntersPracticeTool/Game/Offsets.cs` (image-relative).

## Credits

Inspired by borgCode's SilkySouls tools, TarnishedTool and SekiroTool, and by Demons Tools Classic.
Offsets and findings come from the LanternEngine and bbhost sources and the Bloodborne debug-menu restoration patch.
Headings use Cormorant Garamond (SIL Open Font License).

## License

GPL-3.0. See `LICENSE`.
