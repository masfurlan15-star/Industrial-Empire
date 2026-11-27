---
name: asset-licensing
description: >-
  Enforce Industrial Empire asset provenance, license verification, registry
  schema validation, and M1 pilot art gate rules. Use before importing any
  external or procedural asset, updating assets/ASSET_REGISTRY.json, or
  preparing visual deliverables.
---

# Asset Licensing & Visual Pipeline Gate

## Hard Rules
1. Read `docs/art/ART_BIBLE.md` and `docs/art/ASSET_PIPELINE.md` before any visual task.
2. **M1 Pilot Gate**: Do not produce final assets at scale until the user explicitly approves one of the two rendered in-engine M1 pilot proposals. Until then, mark temporary visuals explicitly as `placeholder`.
3. Never accept assets with unknown, unverified, non-commercial, or incompatible licenses, nor generic overly-saturated AI aesthetics.
4. Never download paid assets, bypass logins/terms, or install local AI image/3D models.

## Registry Validation Procedure
1. Record every candidate asset in `assets/ASSET_REGISTRY.json` using the canonical 24-field schema before runtime import.
2. Document license proofs in `licenses/ASSET_LICENSES.md`.
3. Run the deterministic schema & compliance validator:
   `python tools/asset_pipeline/validate_registry.py assets/ASSET_REGISTRY.json`
4. Verify exit code `0`:
   - All required schema fields exist.
   - No `approved` asset is missing `license_id`, `license_url`, `commercial_use_verified: true`, `reviewer`, or `review_date`.
   - No `rejected` asset points to an active runtime path.
