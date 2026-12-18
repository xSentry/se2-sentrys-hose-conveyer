# Sentry Hose Conveyer

[![Space Engineers 2](https://img.shields.io/badge/Space_Engineers_2-4.1.1.97-E5B64C?style=flat-square)](https://store.steampowered.com/app/1133870/Space_Engineers_2/)
![Windows single-player plugin](https://img.shields.io/badge/Windows-Single--player-496D92?style=flat-square)
[![Git LFS](https://img.shields.io/badge/Assets-Git_LFS-4C8CBF?style=flat-square)](https://git-lfs.com/)
[![Conventional Commits 1.0.0](https://img.shields.io/badge/Conventional_Commits-1.0.0-FE5196?style=flat-square&logo=conventionalcommits&logoColor=white)](https://www.conventionalcommits.org/en/v1.0.0/)

Park a rover beside your base, pull a hose across the deck and plug it into a matching conveyor port. **Sentry Hose Conveyer** lets two powered grids share their conveyor networks while they move independently. The hose carries cargo and applies no towing force.

## Hose Connectors

| Reel | Reach | Conveyor ports on the housing | Gauge |
| --- | ---: | --- | ---: |
| <img src="Workshop/Assets/Hose50.png" width="72" alt=""> **0.5 m** | 25 m | One small rear port | 6 lights |
| <img src="Workshop/Assets/Hose150.png" width="72" alt=""> **1.5 m** | 150 m | One large rear port and four small side ports | 10 lights |
| <img src="Workshop/Assets/HoseHeavy.png" width="72" alt=""> **1.5 m Heavy** | 150 m | One large rear port and four small side ports | 10 lights |

The two standard reels fit the same **0.5 m yellow hatch**, including a small side port on a 1.5 m connector.

**Heavy Hose Connector** is in the **Hose Connector +** toolbar group. Its 306 mm hose feeds through the upper-left socket. Grab the coupling by either grip and aim at the **large circular docking ring** on a 1.5 m connector. Small ports, flat conveyor hatches and backpacks cannot accept this head. Bends count toward the length limit, so leave slack for corners and movement.

## Install and launch the SE2 plugin

**Sentry Hose 0.5.35** requires **Space Engineers 2 retail 4.1.1.97** on Windows in single-player. The plugin checks the game version at startup. SE2 loads the plugin DLL when the game starts. You enable the companion mod separately for each world.

The release ZIP includes both `SentryHose.dll` and the companion mod in `Mods\Sentry Hose`. No separate mod download is required.

1. Back up your world and close SE2. When updating, replace the bundled mod folder along with the plugin. Extract the entire ZIP to a permanent folder. Keep the DLLs and `Mods` folder together. If you have the source code, [build the release](#develop-locally) first.
2. In Steam, open **Library → Space Engineers 2 → Properties → General → Launch Options**. Add this argument using the full path to your extracted DLL. Keep the quotes around the entire argument.

   ```text
   "-plugins:C:\SE2 Plugins\se2-sentry-hose-conveyer\SentryHose.dll"
   ```

   For multiple plugins, put all DLL paths in one quoted `-plugins:` argument, separated by semicolons. Only load plugins from sources you trust. They run code inside the game.

3. Click **Play** in Steam. In SE2, choose **Load**, select your world and click the **cube with a gear** above the Worlds column. In **Manage Mods**, move **Sentry Hose** from Available Mods to the active list, then load the world.
4. Press **G** and search for **Hose Connector** under **Movement → Parking**. Select **Heavy Hose Connector** for the large docking ring. For standard hoses, tap **R** to change reel size. Hold **R** to choose a color.

In survival, each size follows the starting unlock of its stock connector. All three use construction components and electronic parts.

**Check startup** by opening `%LOCALAPPDATA%\SentryHose.log`. Look for a new `Ready.` line with the current time. If there is no new entry, close SE2 and check the DLL path. If the plugin is ready but the mod is missing, check for `Mods\Sentry Hose\Content\definitionsets.vrb` in the folder containing the DLL and reopen Manage Mods.

## Connect two grids

Connect the reel to the first grid’s conveyor network. Power both grids and enable the blocks. A straight or elbow on the receiving grid needs a live conveyor node at its other end.

| Action | Default control |
| --- | --- |
| Take the coupling | On foot, stand within 4 m and press **F** on the reel, a loose end or an attached coupling. |
| Attach | Aim at a free matching port on the other grid and press **F**. The gauge turns green when the coupling locks. |
| Drop | Press **F** away from a compatible port and the yellow return switch. |
| Rewind | Press **F** on the yellow return switch, or **Ctrl+K** for the selected or nearest deployed reel. |

The carry display shows remaining length and explains why a target is unavailable. The gauge changes from cyan to amber to red as the line runs out. Excess tension or a blocked route can release the hose. After a power loss, restore power and reconnect by hand.

Select one reel in the control panel to see **Hose status**, toggle automatic rewind or retract the line. The toolbar’s **Connect** action needs exactly one compatible connector in range. Attach by hand to select a specific hatch. **Disconnect** rewinds the hose.

## Connect your backpack

Take a standard hose with **F** in first or third person. Zooming out leaves the coupling in front of your character. Press **J** to clip it to the round socket in the middle of your backpack. You can look anywhere. Your hands are free and the hose follows you as you move.

Viewed from outside the socket, the coupling turns clockwise to lock and counterclockwise to release. Once locked to your backpack, the powered reel draws electricity, oxygen and hydrogen from its grid at the same rates as a cockpit. Each resource replenishes independently when available.

While wearing the hose, the inventory shortcut opens **Grid → Inventory**. Move items between your backpack and connected cargo in either direction. The reel needs power and the usual conveyor filters apply. Opening a block directly still shows that block’s inventory.

Press **J** again in either view to take the hose back in hand. **F** still attaches to a hatch or drops the hose. You can wear one hose at a time. Losing power or entering a seat retracts it. Backpack connections are temporary and return to the reel when you reload.

### Settings and saves

Copy `SentryHose.example.json` to `SentryHose.json` beside the DLL. Choose distinct uppercase letters for `Grab`, `Backpack` and `Retract`. Retract also requires Ctrl. `AutoRetract` sets the default for new reels. Turn it off to release the hose immediately after a tension warning. Restart the game to apply changes.

Several reels can stay connected while you carry one end. Saves retain attached endpoints and per-reel rewind settings. Loose, carried and rewinding hoses return to the reel on reload. Check links after pasting a blueprint or loading distant grids. A receiver that loads late, loses power or falls outside the reel’s reach can leave the line stowed.

**To uninstall**, remove the hose blocks from each affected world and save it while the plugin is still loaded. Disable Sentry Hose in Manage Mods, close SE2 and remove the `-plugins:` argument from Steam Launch Options. If you use multiple plugins, remove only the Sentry Hose path and its adjoining semicolon.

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
