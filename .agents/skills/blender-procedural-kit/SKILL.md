---
name: blender-procedural-kit
description: >-
  Generate, modify, and export parameterized industrial 3D GLB assets and
  editable .blend sources using portable Blender 4.5.9 LTS and Python bmesh
  scripts under art-source/procedural/. Use for any modular equipment modeling
  or geometry profile update.
---

# Blender Procedural Modeling Kit (M1+)

## Tool Location
- Portable isolated Blender 4.5.9 LTS: `.tools/blender/blender-4.5.9-windows-x64/blender.exe`
- Geometry helpers: `art-source/procedural/common_geometry.py`
- Station kit generator: `art-source/procedural/build_station_kit.py`

## Engineering Conventions
1. **Units & Coordinates:** SI meters (`1.0 BU = 1.0 m`), Blender Z-up exported to Godot Y-up (`export_yup=True`).
2. **Shared Profiles:** Always export matching port dimensions across `technical` (Proposal A) and `diorama` (Proposal B) profiles so stations switch cleanly without breaking pipe/flange connections.
3. **Material Slots:** Assign only canonical material slot names from `MATERIAL_SLOTS` in `common_geometry.py`. Never map signage (`mat_sign_face`, slot 10) onto unrelated gauge/level strips.
4. **Source Preservation:** Keep editable `.blend` files under `art-source/blender/` and runtime `.glb` files under `src/IndustrialEmpire.Game/assets/models/`.

## Workflow
1. Run generator:
   `.tools\blender\blender-4.5.9-windows-x64\blender.exe --background --python art-source/procedural/build_station_kit.py -- --profiles technical diorama`
2. Refresh and validate provenance:
   `python tools/asset_pipeline/update_asset_registry.py`
   `python tools/asset_pipeline/validate_registry.py assets/ASSET_REGISTRY.json`
3. Re-import in Godot:
   `.tools\godot-dotnet\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64_console.exe --headless --path src/IndustrialEmpire.Game --import --quit`
