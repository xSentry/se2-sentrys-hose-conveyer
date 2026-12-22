# Sentry's Hose Conveyer for SE2

This is the standalone script edition for Windows single-player, tested on retail 4.1.1.97. It uses the project and block IDs from the 0.5.35 companion. Back up your world before changing editions. Keep only one copy active.

## Install from Steam Workshop

[Subscribe on Steam](https://steamcommunity.com/sharedfiles/filedetails/?id=3860932818), then follow steps 2–4 below. Skip local registration for Workshop installs. [Review the scripts](mods/Sentry%27s%20Hose%20Conveyer/Scripts) before enabling script loading.

## Play locally

1. Close SE2. For a new local install, run the release build from the repository, then run `./Tools/RegisterLocal.ps1` after launching SE2 once. Keep the local folder name identical to the project filename without its extension. SE2 uses that name to find the manifest. The tool backs up the mod index before adding this project. Re-run registration after moving the folder, unregistering the previous path first.
2. In Steam launch options, remove the SentryHose.dll entry from `-plugins:`. Keep unrelated plugins. Add **`-loadScripts`** with that capitalization. This enables scripts for the game, so check the other mods you use.
3. Enable **Sentry's Hose Conveyer** in Manage Mods. Start with a copied world. In the G menu, find **Hose Connector** under Movement → Parking. Re-add toolbar shortcuts if a retired group is missing.
4. Power both grids. Aim at the coupling within 4 m and press **F**. Aim at a compatible port and press **F** again to attach. Press **F** in open space to drop it. Pick up a dropped or attached head with **F**.

| Reel | Reach | Receiver |
| --- | --- | --- |
| 0.5 m | 25 m | 0.5 m port |
| 1.5 m | 150 m | 0.5 m port |
| Heavy | 150 m | Large circular docking ring |

Use the yellow switch or **Ctrl+K** to rewind. Hold **Ctrl** while aiming at a reel for its status and press **Ctrl+F** to toggle automatic rewind. The script reuses the native panel's Connect and Disconnect actions. On reels the alignment buttons request automatic rewind toggle and status. Connect needs an unambiguous in-range connector.

With the hose connected, open inventory on the reel or receiving connector. The right pane selects the other grid. Use the arrows beside the grid name to switch back. SE2 still applies conveyor connectivity and item filters. Disconnecting the last hose removes the remote grid from the selector unless the ships are also docked.

Press **J** while carrying a standard hose to clip it to your backpack. Press **J** again to take it back. The powered grid can supply electricity, oxygen and hydrogen. Use the inventory shortcut or **Ctrl+I** for the reel inventory. Backpack connections end when you sit down, lose power or reload.

### Welding through the hose

Clip the hose on with **J** and hold the welder on a block in survival. The hose checks the powered reel's conveyor network when the welder runs short. It pulls finished parts in small batches and queues missing parts on reachable production blocks, counting existing stock and unreserved jobs. SE2 handles upstream requests such as smelting. Keep the machines powered and connected, provide raw materials and leave space in your backpack. Keep welding to collect finished parts. Unclipping stops deliveries and new requests. Jobs already accepted stay in the machine queues.

If you have the ingredients in your suit, the backpack can still craft directly. For backpack recipes without an available grid producer, the hose supplies ingredients one craft at a time. To prefer this for all backpack recipes, set `PreferRaw=true` in `Scripts/Simulation/Controls.cs` and reload the scripts. Components that require an assembler still use the grid.

Control defaults live in `mods/Sentry's Hose Conveyer/Scripts/Simulation/Controls.cs`. The plugin's adjacent JSON file is no longer read. The backpack pose uses the character transform and eye height. Native panel labels, hotkeys and animated poses should be checked in play before publishing. Avoid ordinary mechanical docking with a reel. The old plugin's global docking veto and legacy 0.5.25 toolbar redirect are absent.

Check the latest main log under `%APPDATA%/SpaceEngineers2/Temp/Logs` for `[Sentry Hose]` and the client and simulation ready messages when reels are present. Definition validation can warn about English text keys before the scripts register them. Recheck all bindings after SE2 updates because parts of the input, UI, render and save integration use reflection.

## Build and test

Run `./Release.ps1` with PowerShell 7 and .NET 9. Use `-GameDir` for a different Game2 installation. The build checks SDK content, filenames and Workshop previews, runs the simulation suite, runs the retail script compiler's generators and analyzers and verifies the Workshop archive offline. Use -PackageOnly to skip installation. To rebuild the source assets, use -Regenerate with the SE2 Mod SDK, Blender 5.2 and Python with Pillow, OpenCV and NumPy installed.

## Missing scripts

On world load or reload, the mod supplies a HUD message with the launch option. The script restores the two stock messages at initialization if they still contain this mod’s warning. This is the same shared notification used by Airlock. Another mod can replace it, so you may see only one warning. A new world may skip this notification. Check the game log if the reels do not respond.

The release is `dist/Sentry-Hose.zip`. Its root contains the project, Content and Scripts. Never publish this development folder or the old DLL bundle. Run `./Tests/CheckEvidence.ps1` to validate the recorded test results. This does not start the game. See [test notes](Tests/README.md).

## Workshop updates

[Sentry's Hose Conveyer](https://steamcommunity.com/sharedfiles/filedetails/?id=3860932818) uses project ID `dbf60043-847a-4cc7-98e9-672d4acf389b`. Run these commands from the repository root. The uploader checks the release checksum, payload, Steam app, owner and project tag.

- Build and verify offline with `./Release.ps1 -PackageOnly`.
- Upload content including Scripts with `dotnet run --project Tools/WorkshopUpdate -c Release -- dist/Sentry-Hose.zip --submit 3860932818`.
- To update just the listing text, edit the [BBCode](workshop/description.bbcode.txt), run `python Tools/workshop.py` and review the previews. Then run `dotnet run --project Tools/WorkshopUpdate -c Release -- dist/Sentry-Hose.zip --description 3860932818`.

Both upload modes preserve visibility. Avoid SDK exports that omit Scripts. For subscription testing, close SE2 and unregister the local copy with `./Tools/RegisterLocal.ps1 -Unregister` before subscribing. Load a clean test world with just the subscription and `-loadScripts`. Exercise the manual checklist in Tests/README.md. Re-register the local project only after removing the subscribed copy from testing.
