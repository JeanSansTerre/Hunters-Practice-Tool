# Hunter's Practice Tool

A practice tool for **Bloodborne on PC ports** (LanternEngine and the other bbport-family ports), made for no-hit run practice.
It runs next to the game as a separate window, attaches by itself, and works at any frame rate (30, 60 or uncapped), because it only changes game data, never game code.

Target: game **CUSA03173 v1.09**, tested on **LanternEngine 0.9.43**, Windows 10/11 x64.

> Offline practice only. Don't use it while playing online.

## Features (v0.1, milestone 1)

- Attaches to the game process (`bb-probe.exe`, also `bb-probe-seamless.exe` and `bbhost.exe`) automatically, and again after a restart.
- Finds the game image by signature scan, so it doesn't depend on a fixed address.
- Live player HP (with bar), stamina and position, and a **Full HP** button.
- The game's debug flags as checkboxes, kept in sync with the in-game debug menu (all confirmed on LanternEngine):
  - Player: No death, One-hit kills, Infinite stamina, Infinite bullets, Stealth, Silent.
  - Everyone (you and enemies): All No Death, All No Damage, All No Hit.
  - Enemies: don't attack, don't move, freeze AI.
- **Infinite items** (Blood Vials and tools), by editing the item table like LanternEngine's own cheat.
- Global hotkeys for every action, with no default keys. Keys still reach the game. Optional "only while the game is focused".
- **Start game** and **Start launcher** buttons.
- **Update** button: the tool downloads the newest build and restarts (needs a read-only GitHub token while the repo is private; stored with Windows DPAPI).
- Always-on-top window; settings saved in `HuntersPracticeTool.settings.json` next to the exe.

## Download

Latest test build, always at the same link (single exe, nothing to unzip or install):
**https://github.com/JeanSansTerre/Hunters-Practice-Tool/releases/download/latest-test/HuntersPracticeTool.exe**

Every push to `main` or a `milestone-*` branch rebuilds it. The build number shows at the top right of the tool.

## Build it yourself

Needs the .NET 8 SDK.

```
dotnet publish src/HuntersPracticeTool/HuntersPracticeTool.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o publish
```

## How it works

All the PC ports run the unmodified v1.09 game code natively, so the game's data layout is the same on every port; only where the game image sits in memory changes.
The tool finds the image base with the signature in `Game/Offsets.cs` and reads/writes memory with `ReadProcessMemory`/`WriteProcessMemory`.
Offsets are in `src/HuntersPracticeTool/Game/Offsets.cs` (image-relative; LanternEngine/Binary Ninja addresses are these + `0x400000`).

## Credits

Inspired by borgCode's SilkySouls tools, TarnishedTool and SekiroTool, and by Demons Tools Classic.
Offsets and findings come from the LanternEngine and bbhost sources and the Bloodborne debug-menu restoration patch.

## License

GPL-3.0. See `LICENSE`.
