#!/usr/bin/env python3
"""Deterministic validator for Industrial Empire assets/ASSET_REGISTRY.json (M0+)."""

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

ALLOWED_SOURCE_KINDS = {"original", "procedural", "external", "AI-assisted"}
ALLOWED_STATUSES = {"placeholder", "candidate", "approved", "rejected"}


def validate_registry(path: Path) -> list[str]:
    errors: list[str] = []
    if not path.exists():
        return [f"Registry file not found: {path}"]

    try:
        data = json.loads(path.read_text(encoding="utf-8"))
    except Exception as exc:
        return [f"Invalid JSON in {path}: {exc}"]

    if not isinstance(data, dict):
        return ["Root JSON value must be an object."]

    for key in ("schema_version", "m1_human_pilot_approved", "required_asset_fields", "assets"):
        if key not in data:
            errors.append(f"Missing top-level key: '{key}'.")

    if data.get("required_asset_fields") != REQUIRED_FIELDS:
        errors.append("Top-level 'required_asset_fields' does not match canonical 24-field ASSET_PIPELINE schema.")

    assets = data.get("assets")
    if not isinstance(assets, list):
        errors.append("Top-level 'assets' must be a list.")
        return errors

    pilot_approved = bool(data.get("m1_human_pilot_approved", False))
    seen_ids: set[str] = set()

    for idx, entry in enumerate(assets):
        prefix = f"assets[{idx}]"
        if not isinstance(entry, dict):
            errors.append(f"{prefix}: entry must be an object.")
            continue

        missing = [f for f in REQUIRED_FIELDS if f not in entry]
        if missing:
            errors.append(f"{prefix}: missing required fields: {', '.join(missing)}")
            continue

        asset_id = str(entry["asset_id"]).strip()
        if not asset_id:
            errors.append(f"{prefix}: 'asset_id' must be non-empty.")
        elif asset_id in seen_ids:
            errors.append(f"{prefix}: duplicate asset_id '{asset_id}'.")
        else:
            seen_ids.add(asset_id)

        source_kind = entry["source_kind"]
        if source_kind not in ALLOWED_SOURCE_KINDS:
            errors.append(f"{prefix} ({asset_id}): invalid source_kind '{source_kind}'.")

        status = entry["review_status"]
        if status not in ALLOWED_STATUSES:
            errors.append(f"{prefix} ({asset_id}): invalid review_status '{status}'.")

        if status == "approved":
            if not pilot_approved:
                errors.append(f"{prefix} ({asset_id}): cannot approve asset before M1 human pilot approval.")
            if entry["commercial_use_verified"] is not True:
                errors.append(f"{prefix} ({asset_id}): approved asset must have commercial_use_verified=true.")
            if not str(entry["license_id"]).strip() or not str(entry["license_url"]).strip():
                errors.append(f"{prefix} ({asset_id}): approved asset requires non-empty license_id and license_url.")
            if not str(entry["reviewer"]).strip() or not str(entry["review_date"]).strip():
                errors.append(f"{prefix} ({asset_id}): approved asset requires reviewer and review_date.")

        if status == "rejected" and str(entry["runtime_path"]).strip():
            errors.append(f"{prefix} ({asset_id}): rejected asset must not reference a runtime_path.")

    return errors


def main() -> int:
    target = Path(sys.argv[1]) if len(sys.argv) > 1 else Path("assets/ASSET_REGISTRY.json")
    errors = validate_registry(target)
    if errors:
        print(f"ASSET_REGISTRY VALIDATION FAILED ({len(errors)} error(s)):")
        for err in errors:
            print(f"  - {err}")
        return 1

    data = json.loads(target.read_text(encoding="utf-8"))
    print(
        f"ASSET_REGISTRY VALIDATION PASS: schema={data['schema_version']} "
        f"m1_pilot_approved={data['m1_human_pilot_approved']} assets={len(data['assets'])}"
    )
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
