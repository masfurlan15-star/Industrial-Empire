---
name: context-management
description: >-
  Apply Industrial Empire token-economy and modular context protocols. Use at
  the start of sessions, before reading multiple docs, when updating CURRENT_STATE.md,
  or when recording an ADR to avoid redundant reads and bloated prompts.
---

# Context Management & Token Economy

## Loading Order
1. Read `AGENTS.md` (always active) and `docs/development/CURRENT_STATE.md` first.
2. Consult `README.md` only as an index to select which specific spec is needed for the active task.
3. Read GDD/specs (`GDD_MASTER.md`, `SIMULATION_SPEC.md`, `ECONOMY_SPEC.md`, `ART_BIBLE.md`) strictly on demand. Never bulk-read unrelated specs.
4. Check `docs/development/MODEL_POLICY.md` before recommending models or reasoning effort.

## Maintenance Rules
- Keep `docs/development/CURRENT_STATE.md` under 60 lines: active milestone, last Git commit, objective, gate statuses, active blockers, and immediate next tasks.
- Record irreversible or architectural technical choices as concise ADRs under `docs/decisions/ADR-NNN-title.md` instead of repeating rationale across docs.
- Never paste raw binary outputs or multi-thousand-line build logs into reports; summarize metrics and link to raw log files under `reports/logs/`.
- Never duplicate `AGENTS.md` into `GEMINI.md` or modify global user rules under `~/.gemini`.
