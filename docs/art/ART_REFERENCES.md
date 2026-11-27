# Art References & Source Governance (M1)

This document strictly separates **non-redistributable design/engineering references** from **verified runtime asset sources** incorporated into Industrial Empire.

## 1. Non-Redistributable Study References (Inspiration & Standards Only)
Used exclusively to study industrial proportions, legibility at isometric zoom, PBR calibration, and UI hierarchy. **Zero assets, textures, meshes, logos, or UI graphics were copied or imported.**
- *Captain of Industry*: Functional color coding of pipes/equipment, clean isometric readability, modular texture sharing and instancing.
- *Workers & Resources: Soviet Republic*: Utilitarian concrete/painted-steel/weathered-metal restraint and natural desaturated palettes.
- *Anno 1800* & *Transport Fever 2*: Grounded architectural composition, human-to-machine scale plausibility, natural daylight shadows.
- Real-world industrial engineering standards (reference proportions only): ANSI/DIN DN150 bolted flanges, horizontal end-suction centrifugal pumps coupled to finned TEFC motors on C-channel skids, vertical dished-head storage tanks with caged ladders and secondary concrete containment bunds, NEMA/IP65 outdoor MCC cabinets.

## 2. Verified Redistributable Runtime Sources (M1)
All incorporated external assets are verified **CC0-1.0 (Public Domain)** from **Poly Haven** (`https://polyhaven.com/license`), fetched programmatically via `tools/asset_pipeline/fetch_cc0_textures.py` with SHA-256 hashes recorded in `art-source/references/polyhaven_cc0_manifest.json` and `assets/ASSET_REGISTRY.json`:
- `concrete_floor_02`, `concrete_wall_006`, `metal_plate_02`, `blue_metal_plate`, `asphalt_02`, `corrugated_iron_02` (1K JPG PBR sets).

All 3D meshes (`36` GLBs + `18` `.blend` sources) and all signage/gauge/HMI/grating/wear PNGs (`5` texture families) are **100% original procedural works** generated locally by Python/Blender scripts in this repository.

## 3. Evaluated Sources Not Used in M1
- **ambientCG (CC0):** Verified strong secondary CC0 library for future concrete/metal/asphalt expansion in M2+.
- **Kenney (CC0):** Better suited for stylized UI icons/prototyping; not needed for realistic industrial 3D machinery in M1.
- **Sketchfab / Fab:** Require per-asset license inspection, login, or attribution/royalty review; skipped in M1 in favor of zero-ambiguity CC0 + original procedural Blender kit.
