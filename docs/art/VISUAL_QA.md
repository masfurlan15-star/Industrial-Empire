# Visual QA Protocol & M1 Inspection Log

> **Important:** Automated checks and agent visual inspection are strictly **preliminary**. Final artistic approval of Proposal A vs Proposal B belongs exclusively to the human project founder (`m1_human_pilot_approved = false` until explicit user sign-off).

## Mandatory Rejection Criteria (from `docs/art/ART_BIBLE.md`)
- Unknown/unverified license or provenance
- Oversaturation, neon/bloom excess, or plastic sheen on matte/painted industrial surfaces
- Floating equipment, misaligned flanges, or implausible process routing
- Garbled/fake AI text on signage, dials, or screens
- Excessive polygon/texture weight without visual justification

## Automated Capture Procedure
- Main comparison suite (`1600×900`, `mobile` renderer): `reports/visual_qa/`
  - `proposal_a_isometric.png` vs `proposal_b_isometric.png`
  - `proposal_a_pump_closeup.png` vs `proposal_b_pump_closeup.png`
  - `proposal_a_panel_gauges.png` vs `proposal_b_panel_gauges.png`
  - `proposal_a_overview.png` vs `proposal_b_overview.png`
  - `ui_proposal_a_ptbr.png` & `ui_proposal_b_en.png`
  - `quality_low_proposal_a.png`, `quality_medium_proposal_a.png`, `quality_high_proposal_a.png`
- Isolated hero asset sheets (`1280×720`): `reports/visual_qa/asset_sheets/`
  - `sheet_tank_vertical_20m3.png`, `sheet_pump_centrifugal_skid.png`, `sheet_valve_gate_dn150.png`, `sheet_electrical_panel_mcc.png`, `sheet_catwalk_platform_module.png`, `sheet_instrument_pressure_gauge.png`

## Real Defects Caught & Fixed During M1 Visual QA (Pass 1 → Pass 2)
1. **Proposal A crushed dark metals (`PASS 1 FAIL -> PASS 2 FIXED`):** Dark `AlbedoColor` tints multiplied against dark Poly Haven scans produced near-black tanks and skids. Fixed via bright calibration tints (`PilotMaterialLibrary.cs`, `OL-006`).
2. **Proposal B flat untextured background (`PASS 1 FAIL -> PASS 2 FIXED`):** Added textured earthy ground + subtle horizon fog matching sky color.
3. **Tank sight-glass UV bleed (`PASS 1 FAIL -> PASS 2 FIXED`):** Vertical level gauge backing accidentally shared `mat_sign_face` (slot 10). Moved to `mat_panel_enclosure` (slot 11) in `build_station_kit.py`.
4. **Tank & Valve showcase framing (`PASS 1 MINOR -> PASS 2 FIXED`):** Increased tank showcase camera distance to `9.6 m` and raised valve showcase by `+0.16 m` above turntable plinth.
5. **HUD runtime renderer readout & Mobile SSAO warning (`PASS 1 FAIL -> PASS 2 FIXED`):** Switched to `RenderingServer.GetCurrentRenderingMethod()` and guarded `SsaoEnabled` on Mobile renderer (`OL-005`).

---

## M1.1 (`0.2.1`) — Adaptive Industrial Realism & Scalability Visual QA
### Automated Capture Suite (`1600×900`, `forward_plus`, `reports/visual_qa_m1_1/`)
- **13 Real PNG Captures:**
  - `air_closeup_lod0.png` — Close-up technical inspection (`LOD 0` valves, gauges, flanges, motor fins, grating, MCC signage)
  - `air_s1_25eq_unit.png` — `S1` (25 identifiable equipments, 1 sector)
  - `compare_s2_tech_isolated.png`, `compare_s2_diorama_isolated.png`, `compare_s2_air_hybrid.png` — Side-by-side comparison on `S2` (100 equipments)
  - `air_s2_quality_low.png`, `air_s2_quality_medium.png`, `air_s2_quality_high.png` — Quality presets on `S2` AIR
  - `air_s3_500eq_complex.png` & `air_s3_500eq_lod_overlay.png` — `S3` (500 equipments across 6 sectors, natural AIR vs LOD 0–3 color overlay)
  - `air_s4_1000eq_complex.png` — `S4` (1,000 equipments across 12 sectors)
  - `air_ui_s3_ptbr.png` & `air_ui_s3_en.png` — Localized PT-BR & EN industrial HUD + collapsible Diagnostics drawer on `S3`
- **Continuous Scale Navigation Video:** `reports/visual_qa_m1_1/air_scale_navigation.mp4` (`1280×720`, 30 FPS, 120 real rendered Godot frames encoded via FFmpeg `9.0.2` showing smooth zoom from close-up LOD0 out to full 500-equipment S3 complex and back).

### Real Defects Caught & Fixed During M1.1 Visual QA (Pass 1 → Pass 2)
6. **Solid yellow roof slab & tank cap on LOD2/LOD3 proxies (`PASS 1 FAIL -> PASS 2 FIXED`, `OL-008`):** Inspecting Pass 1 captures (`compare_s2_air_hybrid.png`, `air_s3_500eq_complex.png`, `air_s4_1000eq_complex.png`) revealed that `catwalk_platform_module` LOD2/LOD3 used a solid ochre box representing handrails (reading as a bright yellow roof slab) and `tank_vertical_20m3` LOD3 used a solid ochre cylinder cap on top (reading as yellow bottle-caps on distant tanks). Fixed in `art-source/procedural/build_lod_proxies.py` by replacing solid boxes/caps with hollow thin perimeter handrail segments, and increased `Lod1MaxDistance` (`54 m`) / `Lod2MaxDistance` (`112 m`) in `AdaptiveLodEvaluator`. Re-exported all 36 proxies, re-validated the 83-asset registry, re-captured all 13 PNGs + MP4, and verified seamless silhouettes in Pass 2.

---

## M2 (`0.3.0`) — Live ISC Hydraulic Integration Visual QA (`reports/visual_qa_m2/`)
> **Art Governance Status:** M1.1 AIR implementation formally approved by human founder (`DEC-015`, `docs/decisions/M1_1_HUMAN_APPROVAL.md`, `m1_human_pilot_approved = true`). M2 preserves all 83 approved assets without altering art direction.

### Automated Capture Suite (`1600×900`, `forward_plus`)
- `m2_h04_pump_station_ptbr.png` & `m2_h04_pump_station_en.png` — Live pump/tank station (`H04`) showing real sight-glass levels, flow chevrons, power & mass conservation audit in PT-BR and EN
- `m2_h06_shutoff_deadhead.png` — Full topological valve closure (`0%`), zero flow, `4.38 kW` shutoff electrical draw, and `PumpDeadHead`/`DemandUnmet` alarms
- `m2_h08_recirculation_flow_overlay.png` — Closed recirculation loop with `Flow` data overlay
- `m2_h09_overflow_boundary.png` — Empty source tank (`0%`, amber) and full overflowing destination tank (`100%`, terracotta) with `Level` overlay and exact `4.4e-16 m³` mass conservation
- `m2_h12_multifacility.png` — Multi-facility simultaneous operation (coupled shared header + independent unit)
- `m2_live_s3_500eq_pressure_overlay.png` & `m2_live_s3_500eq_energy_overlay.png` — `500` live physically-simulated equipments (`50` active hydraulic networks) with `Pressure` and `Energy` overlays + Diagnostics drawer

### Real UI Polish Defects Caught & Fixed During M2 Visual QA
7. **EN header subtitle & H06 shutoff slider sync (`PASS 1 MINOR -> PASS 2 FIXED`):** Inspecting Pass 1 captures showed `m2_h04_pump_station_en.png` left the scenario header line and `"Alarmes"` label in Portuguese, and `m2_h06_shutoff_deadhead.png` did not refresh the valve slider UI after programmatic shutoff (`0%`). Fixed in `Main.cs` and `PilotUiController.cs`, and re-captured cleanly.
