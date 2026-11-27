#!/usr/bin/env python3
"""Builds/updates assets/ASSET_REGISTRY.json from real provenance manifests (Poly Haven CC0, procedural textures, Blender GLBs)."""

from __future__ import annotations

import json
import sys
from pathlib import Path

REQUIRED_FIELDS = [
    "asset_id",
    "type",
    "family",
    "source_kind",
    "source_url",
    "creator",
    "license_id",
    "license_url",
    "license_evidence_path",
    "retrieved_at",
    "attribution",
    "commercial_use_verified",
    "redistribution_constraints",
    "source_hash",
    "derived_from",
    "tool_version",
    "generation_notes",
    "changes",
    "runtime_path",
    "review_status",
    "reviewer",
    "review_date",
    "qa_evidence",
    "performance_notes",
]


def main() -> int:
    repo_root = Path(__file__).resolve().parents[2]
    ph_manifest = repo_root / "art-source" / "references" / "polyhaven_cc0_manifest.json"
    proc_tex_manifest = repo_root / "art-source" / "procedural" / "procedural_textures_manifest.json"
    mesh_manifest = repo_root / "art-source" / "procedural" / "generated_meshes_manifest.json"
    lod_proxy_manifest = repo_root / "art-source" / "procedural" / "generated_lod_proxies_manifest.json"
    registry_path = repo_root / "assets" / "ASSET_REGISTRY.json"

    assets: list[dict] = []

    if ph_manifest.exists():
        for entry in json.loads(ph_manifest.read_text(encoding="utf-8")):
            albedo_path = entry["maps"]["albedo"]["runtime_path"]
            total_kb = sum(m["size_bytes"] for m in entry["maps"].values()) // 1024
            assets.append(
                {
                    "asset_id": entry["asset_id"],
                    "type": "texture_pbr_set",
                    "family": "materials",
                    "source_kind": "external",
                    "source_url": entry["source_url"],
                    "creator": entry["creator"],
                    "license_id": entry["license_id"],
                    "license_url": entry["license_url"],
                    "license_evidence_path": "licenses/ASSET_LICENSES.md",
                    "retrieved_at": entry["retrieved_at"],
                    "attribution": f"Poly Haven CC0 ({entry['creator']}) — attribution not legally required under CC0-1.0, credited voluntarily.",
                    "commercial_use_verified": True,
                    "redistribution_constraints": "None (CC0-1.0 Public Domain). Re-verify license before final commercial release.",
                    "source_hash": f"sha256:{entry['combined_sha256']}",
                    "derived_from": entry["polyhaven_id"],
                    "tool_version": "Poly Haven Public API (1K JPG)",
                    "generation_notes": f"Downloaded maps: {', '.join(sorted(entry['maps'].keys()))}.",
                    "changes": "Unmodified 1K PBR maps; color/roughness calibrated via Godot StandardMaterial3D.",
                    "runtime_path": albedo_path,
                    "review_status": "approved",
                    "reviewer": "Project Founder (Human Approval — DEC-015)",
                    "review_date": "2026-11-27",
                    "qa_evidence": "docs/decisions/M1_1_HUMAN_APPROVAL.md; reports/M1_1_HYBRID_SCALABILITY_REPORT.md",
                    "performance_notes": f"1K PBR set total {total_kb} KB on disk.",
                }
            )

    if proc_tex_manifest.exists():
        for entry in json.loads(proc_tex_manifest.read_text(encoding="utf-8")):
            first_map = next(iter(entry["maps"].values()))
            total_kb = sum(m["size_bytes"] for m in entry["maps"].values()) // 1024
            assets.append(
                {
                    "asset_id": entry["asset_id"],
                    "type": "texture_procedural",
                    "family": "materials_and_signage",
                    "source_kind": "procedural",
                    "source_url": entry["script"],
                    "creator": "Industrial Empire Project (Original Procedural Script)",
                    "license_id": "PROPRIETARY-ORIGINAL",
                    "license_url": "licenses/ASSET_LICENSES.md",
                    "license_evidence_path": "licenses/ASSET_LICENSES.md",
                    "retrieved_at": entry["generated_at"],
                    "attribution": "Original project procedural output.",
                    "commercial_use_verified": True,
                    "redistribution_constraints": "Original project asset.",
                    "source_hash": f"sha256:{entry['combined_sha256']}",
                    "derived_from": entry["script"],
                    "tool_version": "Python 3.13.14 stdlib deterministic PNG generator",
                    "generation_notes": f"Deterministic maps: {', '.join(sorted(entry['maps'].keys()))}.",
                    "changes": "Initial M1 candidate generation.",
                    "runtime_path": first_map["runtime_path"],
                    "review_status": "approved",
                    "reviewer": "Project Founder (Human Approval — DEC-015)",
                    "review_date": "2026-11-27",
                    "qa_evidence": "docs/decisions/M1_1_HUMAN_APPROVAL.md; reports/M1_1_HYBRID_SCALABILITY_REPORT.md",
                    "performance_notes": f"Procedural PNG family total {total_kb} KB on disk.",
                }
            )

    for manifest_file in (mesh_manifest, lod_proxy_manifest):
        if manifest_file.exists():
            for entry in json.loads(manifest_file.read_text(encoding="utf-8")):
                assets.append(
                    {
                        "asset_id": entry["asset_id"],
                        "type": "mesh_glb",
                        "family": entry["family"],
                        "source_kind": "procedural",
                        "source_url": entry["script"],
                        "creator": "Industrial Empire Project (Blender Python Procedural Kit)",
                        "license_id": "PROPRIETARY-ORIGINAL",
                        "license_url": "licenses/ASSET_LICENSES.md",
                        "license_evidence_path": "licenses/ASSET_LICENSES.md",
                        "retrieved_at": entry["generated_at"],
                        "attribution": "Original project procedural 3D model.",
                        "commercial_use_verified": True,
                        "redistribution_constraints": "Original project asset (Blender output is not subject to Blender GPL).",
                        "source_hash": f"sha256:{entry['sha256']}",
                        "derived_from": entry["source_blend"] or entry["script"],
                        "tool_version": entry["tool_version"],
                        "generation_notes": f"Profile={entry['profile']}; objects={','.join(entry['objects'])}; materials={len(entry['materials'])}.",
                        "changes": "Procedural modular kit export (meters, Y-up GLB; M1 technical/diorama + M1.1 lod2/lod3 proxies).",
                        "runtime_path": entry["runtime_path"],
                        "review_status": "approved",
                        "reviewer": "Project Founder (Human Approval — DEC-015)",
                        "review_date": "2026-11-27",
                        "qa_evidence": "docs/decisions/M1_1_HUMAN_APPROVAL.md; reports/M1_1_HYBRID_SCALABILITY_REPORT.md",
                        "performance_notes": f"triangles={entry['triangles']}, vertices={entry['vertices']}, glb_kb={entry['size_bytes'] // 1024}.",
                    }
                )

    registry = {
        "schema_version": "0.3.0-m2",
        "project": "Industrial Empire",
        "m1_human_pilot_approved": True,
        "human_approval_record": "docs/decisions/M1_1_HUMAN_APPROVAL.md",
        "human_approval_checkpoint": "v0.2.1-m1.1-candidate (cf442f6)",
        "policy_note": "M1.1 Adaptive Industrial Realism (AIR) formally approved by founder (DEC-015, 2026-11-27). Historical M1/M1.1 reports and tags preserved untouched.",
        "required_asset_fields": REQUIRED_FIELDS,
        "allowed_source_kinds": ["original", "procedural", "external", "AI-assisted"],
        "allowed_review_statuses": ["placeholder", "candidate", "approved", "rejected"],
        "assets": assets,
    }

    registry_path.write_text(json.dumps(registry, indent=2), encoding="utf-8")
    print(f"ASSET_REGISTRY_UPDATE=PASS ({len(assets)} approved assets registered, m1_human_pilot_approved=True)")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
