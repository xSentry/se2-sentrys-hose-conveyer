# Sentry Hose block content

The SDK project holds three independent World-set blocks. Each size has its own prefab binding, client and server prefabs and compositions, recipe copy, model definition, powerable block and icon. Both standard sizes share a kind and group. The Heavy Hose Connector uses a separate kind in the same toolbar group with the same 150 cm stock template. Assets/build_models.py in the repository creates the three Blender scenes, renders transparent toolbar icons and exports four display meshes and three damage meshes per size. The SDK builds normal, fractured and damaged assets from the corresponding size’s geometry. They share the original collision and mount data, build thresholds and game materials. The damage states reuse the reel silhouette. Partial copies preserve vanilla gameplay components. The project does not override stock definitions. Stable GUIDs are generated from the project namespace.

Texture generation needs Python with NumPy and OpenCV. Assets/finish.py writes five 4096 × 4096 source maps. Assets/shoe_finish.py adds dedicated relief, metal, paint wear and roughness to the front, upper and side faces of the two retaining shoes in unused areas of the rubber and steel strips. Assets/paint.py renders seven coverage masks from the LOD0 Blender scenes. The generator places them alongside the distant face bakes and binds the mask to the blue channel of the extensions texture. The SDK packs all six maps into the existing three DDS files for the SentryFinish material. Conveyor meshes retain the SDK section metadata for native mouseover. Keep section IDs distinct from fracture groups, especially the opposing left and right IDs.

Build with the matching Steam Mod SDK and the PowerShell script in this folder. Pass -Regenerate to regenerate Blender files, FBX meshes, definitions and icons after changing the generators. This replaces generated source assets and recreates their SDK metadata. Keep Assets.meta because it assigns the World definition set.

The normal plugin build copies the project descriptor and compiled Content directory to Mods/Sentry Hose next to the DLL. The game resolves this through the local project locator only when selected in Manage Mods. No Workshop item has been published. A future Workshop-only port needs public gameplay code for the moving nozzle, input and conveyor link.


## Heavy connector review

From the repository root, use Blender 5.2 on the saved model to test the rigid pickup sweep and the fitted hose against the fixed housing. The second test uses the same centerline and rib positions as the plugin. Both tests sample the 920 mm travel in 5 mm steps.

```powershell
$blender = "$env:ProgramFiles\Blender Foundation\Blender 5.2\blender.exe"
$sdk = "${env:ProgramFiles(x86)}\Steam\steamapps\common\Space Engineers 2 - Mod SDK"
New-Item -ItemType Directory -Force -Path bin | Out-Null
dotnet run --project Tests -c Release -- --export-travel bin/travel.json
& $blender -b --python-exit-code 1 -P Assets/check_bay.py
& $blender -b Assets/HoseHeavy.blend --python-exit-code 1 -P Assets/check_travel.py
& $blender -b Assets/HoseHeavy.blend --python-exit-code 1 -P Assets/review_travel.py -- --check-only
& $blender -b Assets/HoseHeavy.blend --python-exit-code 1 -P Assets/review_travel.py
& $blender -b Assets/HoseHeavy.blend --python-exit-code 1 -P Assets/review_light.py
& $blender -b --python-exit-code 1 -P Assets/review_cradle.py
& $blender -b Assets/HoseHeavy.blend --python-exit-code 1 -P Assets/review_heavy.py -- $sdk
```

The gauge detail images illustrate the UI colors at 60%, 20% and 5% remaining. The pull poses all show a nearly full 150 m reel. Check engine lighting, UI alignment and interaction separately in game.
