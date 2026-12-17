# Sentry Hose Conveyer

[![Space Engineers 2](https://img.shields.io/badge/Space_Engineers_2-4.1.1.97-E5B64C?style=flat-square)](https://store.steampowered.com/app/1133870/Space_Engineers_2/)
![Windows single-player plugin](https://img.shields.io/badge/Windows-Single--player-496D92?style=flat-square)
[![Git LFS](https://img.shields.io/badge/Assets-Git_LFS-4C8CBF?style=flat-square)](https://git-lfs.com/)
[![Conventional Commits 1.0.0](https://img.shields.io/badge/Conventional_Commits-1.0.0-FE5196?style=flat-square&logo=conventionalcommits&logoColor=white)](https://www.conventionalcommits.org/en/v1.0.0/)

Park a rover beside your base, pull a hose across the deck and plug it into a small conveyor hatch. **Sentry Hose Conveyer** lets two powered grids share their conveyor networks while they move independently. The hose carries cargo and applies no towing force.

## Hose Connectors

| Reel | Reach | Conveyor ports on the housing | Gauge |
| --- | ---: | --- | ---: |
| <img src="Workshop/Assets/Hose50.png" width="72" alt=""> **0.5 m** | 25 m | One small rear port | 6 lights |
| <img src="Workshop/Assets/Hose150.png" width="72" alt=""> **1.5 m** | 150 m | One large rear port and four small side ports | 10 lights |

Both reels fit the same **0.5 m yellow hatch**, including a small side port on a 1.5 m connector. Large docking rings and large hatches cannot accept the coupling. Bends count toward the length limit, so leave slack for corners and movement.

## Play on Steam

Version **0.5.19** requires **Space Engineers 2 retail 4.1.1.97** on Windows. The plugin checks the game assembly version at startup. The companion mod supplies the blocks. The DLL handles input, hose movement and inventory access. Keep them together.

1. Back up your world and close the game. Extract the entire release ZIP, or build it locally using the instructions below.
2. With Steam running, open **Launch Sentry Hose.cmd**. The launcher includes Sentry’s Build Planner if it finds the sibling installation.
3. Choose **Load**, select your world and click the **cube with a gear** above the Worlds column. In **Manage Mods**, move **Sentry Hose** from Available Mods to the active list, then load the world.
4. Press **G** and search for **Hose Connector** under **Movement → Parking**. Pin the shared tile. Tap **R** to change size or hold **R** to choose a color.

In survival, each size follows the starting unlock of its stock connector. Both use construction components and electronic parts.

## Connect two grids

Connect the reel to the first grid’s conveyor network. Power both grids and enable the blocks. A straight or elbow on the receiving grid needs a live conveyor node at its other end.

| Action | Default control |
| --- | --- |
| Take the coupling | On foot in first person, stand within 4 m and press **F** on the reel, a loose end or an attached coupling. |
| Attach | Aim at a free small hatch on the other grid and press **F**. The gauge turns green when the coupling locks. |
| Drop | Press **F** away from a compatible port and the yellow return switch. |
| Rewind | Press **F** on the yellow return switch, or **Ctrl+K** for the selected or nearest deployed reel. |

The carry display shows remaining length and explains why a target is unavailable. The gauge changes from cyan to amber to red as the line runs out. Excess tension or a blocked route can release the hose. After a power loss, restore power and reconnect by hand.

Select one reel in the control panel to see **Hose status**, toggle automatic rewind or retract the line. The toolbar’s **Connect** action needs exactly one eligible small connector in range. Attach by hand to select a specific hatch. **Disconnect** rewinds the hose.

### Settings and saves

Copy `SentryHose.example.json` to `SentryHose.json` beside the DLL. Choose distinct uppercase letters for `Grab` and `Retract`. Retract also requires Ctrl. `AutoRetract` sets the default for new reels. Turn it off to release the hose immediately after a tension warning. Restart the game to apply changes.

Several reels can stay connected while you carry one end. Saves retain attached endpoints and per-reel rewind settings. Loose, carried and rewinding hoses return to the reel on reload. Check links after pasting a blueprint or loading distant grids. A receiver that loads late, loses power or falls outside the reel’s reach can leave the line stowed.

If the blocks appear but the hose does not respond, check `%LOCALAPPDATA%\SentryHose.log` for version and startup messages. Before uninstalling, remove the hose blocks and save the world.

## Develop locally

Use Git LFS, the .NET 9 SDK, Python 3 and a matching Windows game installation. From the repository root in PowerShell, fetch the assets and run the release checks.

```powershell
git lfs pull
python Tests/content.py
.\Release.ps1 -GameDir 'D:\SteamLibrary\steamapps\common\SpaceEngineers2\Game2'
```

The script builds the plugin, checks the installed content, runs the simulation tests and verifies the retail API with graphics disabled. It installs under `%USERPROFILE%\Desktop\Games\SE2\se2-sentry-hose-conveyer` and writes a ZIP and SHA-256 checksum to `dist\`. Pass `-Output` to change the installation parent or `-UseInstalled` to check and package an existing build.

For a faster simulation check, run `dotnet run --project Tests -c Release`. See `Tests/README.md` for live tests. Use a disposable world for diagnostic builds.

The compiled blocks in `Workshop/Content` are ready to use. To change the models or definitions, follow `Workshop/README.md`. The regeneration script requires the matching Mod SDK, Blender 5.2, NumPy and OpenCV. Commit the affected source assets, SDK metadata and compiled content together.
