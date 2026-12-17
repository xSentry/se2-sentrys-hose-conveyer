# Sentry Hose block content

The SDK project holds two independent World-set blocks. Each size has its own prefab binding, client and server prefabs and compositions, recipe copy, model definition, powerable block and icon. One shared kind and group expose both sizes through the native size selector. Assets/build_models.py in the repository creates the two Blender scenes, renders transparent toolbar icons and exports four display meshes and three damage meshes per size. The SDK builds normal, fractured and damaged assets from the corresponding size’s geometry. They share the original collision and mount data, build thresholds and game materials. The damage states reuse the reel silhouette. Partial copies preserve vanilla gameplay components. The project does not override stock definitions. Stable GUIDs are generated from the project namespace.

Texture generation needs Python with NumPy and OpenCV. Assets/finish.py writes five 4096 × 4096 source maps. The SDK packs them into three DDS files for the SentryFinish material. Conveyor meshes retain the SDK section metadata for native mouseover. Keep section IDs distinct from fracture groups, especially the opposing left and right IDs.

Build with the matching Steam Mod SDK and the PowerShell script in this folder. Pass -Regenerate to regenerate Blender files, FBX meshes, definitions and icons after changing the generators. This replaces generated source assets and recreates their SDK metadata. Keep Assets.meta because it assigns the World definition set.

The normal plugin build copies the project descriptor and compiled Content directory to Mods/Sentry Hose next to the DLL. The game resolves this through the local project locator only when selected in Manage Mods. No Workshop item has been published. A future Workshop-only port needs public gameplay code for the moving nozzle, input and conveyor link.

