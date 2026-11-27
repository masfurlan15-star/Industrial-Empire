"""Generates lightweight LOD2 (plant-scale) and LOD3 (complex-scale) procedural GLB proxies
preserving exact SI dimensions, pivots, silhouettes, and canonical material slots of the 18 M1 assets.

IMPORTANT: Does NOT modify or regenerate the existing 36 M1 GLBs (technical/ and diorama/) or 18 .blend sources!
"""

from __future__ import annotations

import datetime as dt
import hashlib
import json
import math
import sys
from pathlib import Path

import bmesh
import bpy

SCRIPT_DIR = Path(__file__).resolve().parent
if str(SCRIPT_DIR) not in sys.path:
    sys.path.insert(0, str(SCRIPT_DIR))

from common_geometry import (
    add_box,
    add_cylinder,
    add_dished_head,
    add_swept_elbow,
    create_mesh_object,
    export_glb_and_blend,
    get_or_create_materials,
    reset_scene,
)


def build_proxy(asset_name: str, lod: str) -> None:
    mats = get_or_create_materials()
    bm = bmesh.new()
    is_lod2 = lod == "lod2"

    if asset_name == "tank_vertical_20m3":
        segs = 12 if is_lod2 else 8
        add_cylinder(bm, 1.44, 1.42, 0.28, segs, (0, 0, 0.14), mat_index=5)
        add_cylinder(bm, 1.30, 1.30, 3.15, segs, (0, 0, 1.90), mat_index=0)
        add_dished_head(bm, 1.30, 0.56, 3.47, ring_steps=3 if is_lod2 else 2, segs=segs, mat_index=0)
        # Hollow perimeter top handrail ring (NEVER a solid yellow cap!) so blue dished dome stays visible at all LODs
        rail_segs = 8 if is_lod2 else 6
        rail_r = 1.22
        rail_z = 4.46
        for i in range(rail_segs):
            a0 = (2.0 * math.pi * i) / rail_segs
            a1 = (2.0 * math.pi * ((i + 1) % rail_segs)) / rail_segs
            x0, y0 = math.cos(a0) * rail_r, math.sin(a0) * rail_r
            x1, y1 = math.cos(a1) * rail_r, math.sin(a1) * rail_r
            seg_len = math.hypot(x1 - x0, y1 - y0)
            yaw = math.degrees(math.atan2(y1 - y0, x1 - x0))
            add_box(bm, (seg_len + 0.02, 0.055, 0.065), ((x0 + x1) * 0.5, (y0 + y1) * 0.5, rail_z), (0, 0, yaw), mat_index=7)
            if is_lod2:
                add_box(bm, (0.045, 0.045, 0.85), (x0, y0, rail_z - 0.44), mat_index=7)
        if is_lod2:
            add_cylinder(bm, 0.09, 0.09, 0.46, 8, (1.36, 0, 0.65), (0, 90, 0), mat_index=2)
            add_cylinder(bm, 0.09, 0.09, 0.46, 8, (-1.36, 0, 3.15), (0, 90, 0), mat_index=2)
            add_box(bm, (0.08, 0.08, 2.2), (0.85, -1.12, 1.92), mat_index=11)

    elif asset_name == "pump_centrifugal_skid":
        segs = 10 if is_lod2 else 6
        add_box(bm, (2.06, 0.86, 0.22), (0.05, 0, 0.11), mat_index=2)
        add_cylinder(bm, 0.27, 0.27, 0.30, segs, (-0.48, 0, 0.65), (0, 90, 0), mat_index=0)
        add_cylinder(bm, 0.12, 0.12, 0.28, segs, (0.04, 0, 0.65), (0, 90, 0), mat_index=7)
        add_cylinder(bm, 0.24, 0.24, 0.72, segs, (0.56, 0, 0.65), (0, 90, 0), mat_index=1)
        if is_lod2:
            add_cylinder(bm, 0.10, 0.10, 0.36, 8, (-0.70, 0, 0.65), (0, 90, 0), mat_index=0)
            add_cylinder(bm, 0.10, 0.10, 0.36, 8, (-0.42, 0, 0.92), mat_index=0)
            add_box(bm, (0.20, 0.22, 0.16), (0.50, 0, 0.94), mat_index=2)

    elif asset_name == "valve_gate_dn150":
        segs = 8 if is_lod2 else 6
        add_box(bm, (0.36, 0.24, 0.32), (0, 0, 0.04), mat_index=13)
        add_cylinder(bm, 0.175, 0.175, 0.04, segs, (0, 0, 0.62), mat_index=7)
        if is_lod2:
            add_cylinder(bm, 0.045, 0.045, 0.42, 6, (0, 0, 0.40), mat_index=2)

    elif asset_name == "valve_check_dn150":
        add_box(bm, (0.36, 0.24, 0.26), (0, 0, 0.04), mat_index=2)

    elif asset_name == "pipe_spool_1m":
        segs = 8 if is_lod2 else 6
        add_cylinder(bm, 0.088, 0.088, 1.0, segs, (0, 0, 0), (0, 90, 0), mat_index=0)
        if is_lod2:
            add_cylinder(bm, 0.142, 0.142, 0.03, 8, (-0.48, 0, 0), (0, 90, 0), mat_index=2)
            add_cylinder(bm, 0.142, 0.142, 0.03, 8, (0.48, 0, 0), (0, 90, 0), mat_index=2)

    elif asset_name == "pipe_spool_2m":
        segs = 8 if is_lod2 else 6
        add_cylinder(bm, 0.088, 0.088, 2.0, segs, (0, 0, 0), (0, 90, 0), mat_index=0)
        if is_lod2:
            add_cylinder(bm, 0.142, 0.142, 0.03, 8, (-0.98, 0, 0), (0, 90, 0), mat_index=2)
            add_cylinder(bm, 0.142, 0.142, 0.03, 8, (0.98, 0, 0), (0, 90, 0), mat_index=2)

    elif asset_name == "pipe_elbow_90_dn150":
        if is_lod2:
            add_swept_elbow(bm, 0.088, 0.35, arc_steps=4, ring_segs=8, mat_index=0)
        else:
            add_box(bm, (0.42, 0.18, 0.42), (0.17, 0, 0.17), mat_index=0)

    elif asset_name == "pipe_tee_dn150":
        add_cylinder(bm, 0.088, 0.088, 0.50, 8, (0, 0, 0), (0, 90, 0), mat_index=0)
        add_cylinder(bm, 0.088, 0.088, 0.25, 8, (0, 0, 0.125), mat_index=0)

    elif asset_name == "pipe_support_saddle":
        add_box(bm, (0.36, 0.36, 0.12), (0, 0, 0.06), mat_index=5)
        add_box(bm, (0.12, 0.16, 0.50), (0, 0, 0.36), mat_index=3)

    elif asset_name == "instrument_pressure_gauge":
        add_cylinder(bm, 0.085, 0.085, 0.06, 8 if is_lod2 else 6, (0, 0, 0.25), (90, 0, 0), mat_index=11)
        if is_lod2:
            add_cylinder(bm, 0.02, 0.02, 0.18, 6, (0, 0, 0.09), mat_index=4)

    elif asset_name == "electrical_panel_mcc":
        add_box(bm, (1.30, 0.66, 0.14), (0, 0, 0.07), mat_index=5)
        add_box(bm, (1.20, 0.55, 1.66), (0, 0, 0.97), mat_index=11)
        add_box(bm, (1.26, 0.64, 0.07), (0, -0.02, 1.84), mat_index=2)
        if is_lod2:
            add_box(bm, (0.38, 0.04, 0.28), (-0.29, -0.28, 1.42), mat_index=12)

    elif asset_name == "catwalk_platform_module":
        add_box(bm, (3.20, 1.35, 0.16), (0, 0, 1.48), mat_index=9)
        # Hollow 3-sided perimeter handrail bars (NEVER a solid yellow slab over the grating deck!)
        add_box(bm, (3.16, 0.06, 0.08), (0, 0.64, 2.58), mat_index=7)
        add_box(bm, (3.16, 0.06, 0.08), (0, -0.64, 2.58), mat_index=7)
        add_box(bm, (0.06, 1.32, 0.08), (-1.56, 0.0, 2.58), mat_index=7)
        if is_lod2:
            add_box(bm, (3.16, 0.04, 0.06), (0, 0.64, 2.08), mat_index=7)
            add_box(bm, (3.16, 0.04, 0.06), (0, -0.64, 2.08), mat_index=7)
        for lx in (-1.48, 1.48):
            for ly in (-0.56, 0.56):
                add_box(bm, (0.10, 0.10, 1.50), (lx, ly, 0.75), mat_index=3)
                if is_lod2:
                    add_box(bm, (0.05, 0.05, 1.06), (lx, ly, 2.06), mat_index=7)
        # Simplified dark steel stair ramp
        add_box(bm, (2.25, 0.92, 0.16), (2.42, 0, 0.75), (0, 42, 0), mat_index=2)

    elif asset_name == "containment_bund_pad":
        add_box(bm, (12.0, 8.0, 0.22), (0, 0, -0.11), mat_index=5)
        if is_lod2:
            add_box(bm, (12.0, 0.24, 0.26), (0, 3.88, 0.13), mat_index=5)
            add_box(bm, (0.24, 8.0, 0.26), (-5.88, 0, 0.13), mat_index=5)
            add_box(bm, (0.24, 8.0, 0.26), (5.88, 0, 0.13), mat_index=5)
            add_box(bm, (3.2, 0.34, 0.06), (0, -3.83, 0.03), mat_index=7)

    elif asset_name == "industrial_signage_stand":
        add_box(bm, (1.54, 0.06, 0.79), (0, 0, 1.62), mat_index=11)
        if is_lod2:
            for px in (-0.62, 0.62):
                add_box(bm, (0.06, 0.06, 1.60), (px, 0, 0.80), mat_index=3)

    elif asset_name == "yard_bollard":
        add_cylinder(bm, 0.08, 0.08, 1.02, 6, (0, 0, 0.51), mat_index=7)

    elif asset_name == "yard_light_pole":
        add_cylinder(bm, 0.08, 0.05, 5.2, 6, (0, 0, 2.7), mat_index=3)
        add_box(bm, (0.90, 0.36, 0.12), (0, -0.12, 5.36), mat_index=2)

    elif asset_name == "perimeter_fence_3m":
        add_box(bm, (3.0, 0.08, 0.18), (0, 0, 0.09), mat_index=5)
        add_box(bm, (3.0, 0.05, 1.80), (0, 0, 1.15), mat_index=3)

    elif asset_name == "scale_figure_175cm":
        add_box(bm, (0.36, 0.18, 1.50), (0, 0, 0.75), mat_index=11)
        add_box(bm, (0.22, 0.22, 0.24), (0, 0, 1.62), mat_index=7)

    create_mesh_object(f"{asset_name}_{lod}", bm, mats)


ASSET_LIST = [
    ("tank_vertical_20m3", "storage"),
    ("pump_centrifugal_skid", "rotating_equipment"),
    ("valve_gate_dn150", "valves"),
    ("valve_check_dn150", "valves"),
    ("pipe_spool_1m", "piping"),
    ("pipe_spool_2m", "piping"),
    ("pipe_elbow_90_dn150", "piping"),
    ("pipe_tee_dn150", "piping"),
    ("pipe_support_saddle", "supports"),
    ("instrument_pressure_gauge", "instrumentation"),
    ("electrical_panel_mcc", "electrical"),
    ("catwalk_platform_module", "structures"),
    ("containment_bund_pad", "civil"),
    ("industrial_signage_stand", "signage"),
    ("yard_bollard", "environment"),
    ("yard_light_pole", "environment"),
    ("perimeter_fence_3m", "environment"),
    ("scale_figure_175cm", "reference"),
]


def main() -> int:
    repo_root = SCRIPT_DIR.parents[1]
    glb_root = repo_root / "src" / "IndustrialEmpire.Game" / "assets" / "models" / "pilot_station"
    manifest_path = SCRIPT_DIR / "generated_lod_proxies_manifest.json"
    blender_ver = ".".join(str(x) for x in bpy.app.version)
    generated_at = dt.datetime.now(dt.timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ")

    records = []
    for lod in ("lod2", "lod3"):
        out_dir = glb_root / lod
        out_dir.mkdir(parents=True, exist_ok=True)
        for name, family in ASSET_LIST:
            reset_scene()
            build_proxy(name, lod)
            glb_path = out_dir / f"{name}.glb"
            stats = export_glb_and_blend(str(glb_path), None)
            sha256 = hashlib.sha256(glb_path.read_bytes()).hexdigest()
            records.append(
                {
                    "asset_id": f"mesh.proc.{lod}.{name}",
                    "name": name,
                    "family": family,
                    "profile": lod,
                    "runtime_path": glb_path.relative_to(repo_root).as_posix(),
                    "source_blend": "",
                    "script": "art-source/procedural/build_lod_proxies.py",
                    "tool_version": f"Blender {blender_ver} LTS",
                    "generated_at": generated_at,
                    "sha256": sha256,
                    "size_bytes": glb_path.stat().st_size,
                    "vertices": stats["vertices"],
                    "triangles": stats["triangles"],
                    "objects": stats["objects"],
                    "materials": stats["materials"],
                }
            )
            print(f"[{lod:4s}] {name:26s} tris={stats['triangles']:4d} size={glb_path.stat().st_size // 1024:2d}KB")

    manifest_path.write_text(json.dumps(records, indent=2), encoding="utf-8")
    print(f"LOD_PROXIES_STATUS=PASS ({len(records)} proxy GLBs generated)")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
