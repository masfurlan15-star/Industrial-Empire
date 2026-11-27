#!/usr/bin/env python3
"""Fetch verified CC0 1K PBR texture sets from Poly Haven API with full SHA-256 provenance."""

from __future__ import annotations

import datetime as dt
import hashlib
import json
import sys
import urllib.request
from pathlib import Path

USER_AGENT = "IndustrialEmpire-M1-AssetPipeline/0.2.0"

TARGET_ASSETS = [
    ("concrete_floor_02", "industrial_concrete_floor"),
    ("concrete_wall_006", "industrial_concrete_wall"),
    ("metal_plate_02", "industrial_steel_plate"),
    ("blue_metal_plate", "industrial_painted_steel_base"),
    ("asphalt_02", "industrial_yard_asphalt"),
    ("corrugated_iron_02", "industrial_galvanized_metal"),
]


def http_get_json(url: str) -> dict:
    req = urllib.request.Request(url, headers={"User-Agent": USER_AGENT})
    with urllib.request.urlopen(req, timeout=30) as resp:
        return json.loads(resp.read().decode("utf-8"))


def download_file(url: str, dest: Path) -> str:
    dest.parent.mkdir(parents=True, exist_ok=True)
    if not dest.exists():
        req = urllib.request.Request(url, headers={"User-Agent": USER_AGENT})
        with urllib.request.urlopen(req, timeout=60) as resp:
            dest.write_bytes(resp.read())
    return hashlib.sha256(dest.read_bytes()).hexdigest()


def pick_map_url(files_data: dict, candidate_keys: list[str]) -> tuple[str, str, str] | None:
    for key in candidate_keys:
        if key not in files_data:
            continue
        res_block = files_data[key].get("1k")
        if not res_block:
            continue
        for fmt in ("jpg", "png"):
            if fmt in res_block and "url" in res_block[fmt]:
                return key, fmt, res_block[fmt]["url"]
    return None


def main() -> int:
    repo_root = Path(__file__).resolve().parents[2]
    tex_root = repo_root / "src" / "IndustrialEmpire.Game" / "assets" / "textures" / "pbr_cc0"
    manifest_path = repo_root / "art-source" / "references" / "polyhaven_cc0_manifest.json"
    manifest_path.parent.mkdir(parents=True, exist_ok=True)

    retrieved_at = dt.datetime.now(dt.timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ")
    manifest: list[dict] = []

    for ph_id, local_name in TARGET_ASSETS:
        print(f"Fetching Poly Haven CC0 metadata: {ph_id} -> {local_name}")
        info = http_get_json(f"https://api.polyhaven.com/info/{ph_id}")
        files = http_get_json(f"https://api.polyhaven.com/files/{ph_id}")

        authors = info.get("authors", {})
        creator = ", ".join(authors.keys()) if isinstance(authors, dict) and authors else "Poly Haven"

        maps_spec = {
            "albedo": ["Diffuse", "col", "albedo"],
            "normal": ["nor_gl", "Normal"],
            "roughness": ["Rough", "roughness"],
            "ao": ["AO", "ao"],
        }

        downloaded_maps: dict[str, dict] = {}
        for slot, keys in maps_spec.items():
            picked = pick_map_url(files, keys)
            if not picked:
                continue
            orig_key, fmt, url = picked
            rel_path = Path("src/IndustrialEmpire.Game/assets/textures/pbr_cc0") / local_name / f"{local_name}_{slot}.{fmt}"
            abs_path = repo_root / rel_path
            sha256 = download_file(url, abs_path)
            downloaded_maps[slot] = {
                "polyhaven_map": orig_key,
                "url": url,
                "runtime_path": rel_path.as_posix(),
                "sha256": sha256,
                "size_bytes": abs_path.stat().st_size,
            }
            print(f"  [OK] {slot:9s} ({fmt}) -> {rel_path.as_posix()} ({abs_path.stat().st_size // 1024} KB)")

        if "albedo" not in downloaded_maps or "normal" not in downloaded_maps:
            print(f"  [WARN] Missing required albedo/normal maps for {ph_id}", file=sys.stderr)
            return 1

        # Combined provenance hash over sorted individual map hashes
        combined_hash = hashlib.sha256(
            "|".join(f"{k}:{v['sha256']}" for k, v in sorted(downloaded_maps.items())).encode("utf-8")
        ).hexdigest()

        manifest.append(
            {
                "asset_id": f"tex.cc0.ph.{local_name}",
                "polyhaven_id": ph_id,
                "local_name": local_name,
                "creator": creator,
                "source_url": f"https://polyhaven.com/a/{ph_id}",
                "license_id": "CC0-1.0",
                "license_url": "https://polyhaven.com/license",
                "retrieved_at": retrieved_at,
                "combined_sha256": combined_hash,
                "maps": downloaded_maps,
            }
        )

    manifest_path.write_text(json.dumps(manifest, indent=2), encoding="utf-8")
    print(f"CC0_FETCH_STATUS=PASS ({len(manifest)} texture sets -> {manifest_path.relative_to(repo_root).as_posix()})")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
