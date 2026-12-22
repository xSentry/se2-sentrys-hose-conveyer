# Sentry's Hose Conveyer

![Sentry's Hose Conveyer](workshop/media/01-launch-banner.jpg)

Connect two parked grids or run a supply line to your suit. Compact reaches 25 m. Industrial and Heavy reach 150 m. Heavy fits the large docking ring, while the two standard couplings fit a 0.5 m hatch or your backpack.

**Space Engineers 2 · Windows single-player · 4.1.1.97**

[Subscribe on Steam Workshop](https://steamcommunity.com/sharedfiles/filedetails/?id=3860932818) · [Review the scripts](mods/Sentry%27s%20Hose%20Conveyer/Scripts)

Add `-loadScripts` in Steam Launch Options and restart SE2. This allows all enabled mods to run scripts. Review them first. Remove the old Sentry Hose plugin launch entry and keep one copy of the mod active. Back up existing saves first.

Enable **Sentry's Hose Conveyer** in Manage Mods. Find **Hose Connector** under Movement → Parking. Press **F** to pick up a coupling and again to connect it. Press **J** for your backpack or **Ctrl+K** to rewind.

[Installation, controls and limitations](GUIDE.md) · [Workshop preview](workshop/page-preview.md) · [Test notes](Tests/README.md)

## Development

Clone with Git LFS and fetch the binary assets. Use PowerShell 7, .NET 9, Python 3.10+ and the Windows game installation.

- `./Release.ps1 -PackageOnly` checks content, previews, mechanics and the retail script compiler, then verifies `dist/Sentry-Hose.zip` offline. Set `-GameDir` to your Game2 directory if needed.
- `./Release.ps1` also installs the verified payload under Desktop/Games/SE2/se2-sentry-hose-conveyer. Close SE2 first. Run `./Tools/RegisterLocal.ps1` for the first local installation.
- `mods/Sentry's Hose Conveyer` is the SDK project. Edit gameplay under `Scripts/Simulation`. Keep the project and block IDs stable.
- `Assets` contains Blender sources and texture tools. See [asset notes](Assets/README.md). Use `./Tools/build.ps1 -Regenerate` to regenerate assets and content with the SDK.
- [Workshop materials](workshop/README.md) include the BBCode, gallery and preview generator. The release archive contains only runtime files.
