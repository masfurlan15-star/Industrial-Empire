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

---

## M3 Engineering Workspace Visual QA (0.4.0 — Real Godot 4.7.2 .NET Vulkan Forward+ Captures)

Automated 12-shot capture (`-- --m3-capture` at `1600×900`, Medium AIR preset) + 110-frame construction-to-operation MP4 (`-- --m3-build-video-frames` encoded via FFmpeg 9.0.2 to `reports/visual_qa_m3/m3_build_to_simulate.mp4`) executed and visually inspected via `read_file`:

| Artifact (`reports/visual_qa_m3/`) | Verified Scope | Status |
|---|---|---|
| `m3_01_empty_workspace_catalog.png` | Empty industrial terrain, engineering snap grid, 1.75 m human scale, Catalog search/filter/specs/comparison | **PASS** |
| `m3_02_placement_ghost_grid.png` | Translucent green 3D placement ghost snapped on grid + Catalog side-by-side comparison (`MVT-20 vs MVT-40`) | **PASS** |
| `m3_03_build_mode_routed_pipes_ptbr.png` | Full 12-eq Showcase Transfer Station in Build Mode (PT-BR): tanks, pump, valves, instruments, MCC, catwalk, bund, 3D orthogonal pipes & elbows | **PASS** |
| `m3_04_closeup_ports_and_elbows.png` | Close-up LOD0 pump skid, catwalk, routed overhead discharge pipe dropping to check valve & gauge with green/amber port markers | **PASS** |
| `m3_05_build_mode_en.png` | Full English (`EN`) workspace localization across toolbar, tabs, catalog, and inspector | **PASS** |
| `m3_06_test_mode_live_hydraulics.png` | Live M2 ISC hydraulics running on player-built station (`Solve: 0.22 ms`, `Massa: OK`, live pump Q/ΔH/η/kW & flow chevrons) | **PASS** |
| `m3_07_test_mode_flow_overlay.png` | Active Flow physical data overlay tinting pipes and equipment coherently | **PASS** |
| `m3_08_derived_2d_flowsheet.png` | Live derived 2D Process Flowsheet (PFD) with directed orthogonal arrows, live flow/level/pressure telemetry, decoupled from 3D | **PASS** |
| `m3_09_derived_bom.png` | Live derived BOM grouped by simulated, structural, procedural piping (m), and derived elbows/flanges + CSV export | **PASS** |
| `m3_10_engineering_assistant_diagnostics.png` | Deterministic Engineering Assistant showing static topological diagnostics + invalid connection rejection toast | **PASS** |
| `m3_11_challenge_c04_passed.png` | Engineering Challenge C04 (`DN100` vs `DN200`) evaluated live in ISC with all 3 physical criteria `[OK]` | **PASS** |
| `m3_12_multifacility_100eq_test.png` | Editable 100-equipment multi-facility plant (`20` live ISC networks, `140` nodes, `120` links, `Solve: 0.98 ms`) in AIR LOD 0–3 + MultiMesh | **PASS** |
| `m3_build_to_simulate.mp4` | 5.5 s (`1280×720`, 20 fps H.264) step-by-step build from empty terrain to live ISC simulation + Flow overlay | **PASS** |

### Real Defects Caught & Fixed During M3 Visual QA (`OL-013`)
8. **Missing non-LOD0 `MultiMesh` equipments (`PASS 1 CRITICAL -> PASS 2 FIXED`):** Pass 1 captures showed only LOD0 nodes rendering in `BuildProjectWorld`; root cause was swapped `sectorId`/`displayName` arguments in `EquipmentEntity` constructor inside `BuildManifestFromProject`. Fixed in `HybridWorldRenderer.cs` and verified across all 12 Pass 2 captures including `m3_12_multifacility_100eq_test.png`.
9. **Vertical wrapping of inline `HBoxContainer` labels (`PASS 1 MAJOR -> PASS 2 FIXED`):** Inline labels (`Comparar:`, `Snap:`, `Elevação Y:`, `Tag/Nome:`, `Elev(m):`, `Yaw(°):`) wrapped letter-by-letter next to `ExpandFill` inputs. Disabled `AutowrapMode` on inline labels in `WorkspaceUiController.cs`, freeing vertical space so all Test Mode controls fit on screen without scrolling.

---

## M4 Visual QA Pass 2 — Automation & Control (`0.5.0`, `reports/visual_qa_m4/`)

Captured at `1600×900` (`Medium`, Vulkan `forward_plus`, Intel Iris Xe) via `--m4-capture` + `1280×720` H.264 automation video via `--m4-auto-video-frames` + FFmpeg `9.0.2`:

| Capture File | Verified M4 Scenario / Feature | Visual Status |
| :--- | :--- | :---: |
| `m4_01_plc_station_3d_catalog.png` | Virtual PLCs (`VC-100`, `VC-300`, `VC-500`) in catalog + 3D automated station with selected `CLP-101 VC-300` cabinet & inspector | **PASS** |
| `m4_02_automated_3d_live_flow.png` | Live PLC + ISC co-simulation running in 3D AIR viewport with Flow overlay | **PASS** |
| `m4_03_fbd_editor_online_monitor_ptbr.png` | Visual FBD Editor (`STR-01` + TON sequencing) with live Online Monitoring values (`75.60`, `19.40`, `ET 2.0/2.0s Q=1`, `TRUE`), unclipped pin labels, matched Tag Picker | **PASS** |
| `m4_04_online_monitor_ton_timer_active.png` | Mid-timer Online Monitoring showing live TON `ET` progress (`Q=0`) before pump energization | **PASS** |
| `m4_05_fbd_compiler_diagnostics_error.png` | Deliberate combinational cycle (`AND_CICLO` ↔ `NOT_CICLO`) + unknown tag (`eq.999.inexistente`) highlighted with red block borders + 3 clickable diagnostics + previous running program preserved | **PASS** |
| `m4_06_pid_closed_loop_fbd_online.png` | Closed-loop FBD program running live online monitoring on automated station | **PASS** |
| `m4_07_hmi_isa101_trends_and_overview.png` | ISA-101 High-Performance HMI dark-slate overview, multi-tag process trends, controller & equipment cards, zero alarms | **PASS** |
| `m4_08_hmi_alarms_and_manual_override.png` | PLC transitioned to `STOP` (`[ActiveUnacked] PLC_STOPPED` alarm) + `XV-101` switched to `MAN`, live trend curves dropping to `0 kW` | **PASS** |
| `m4_09_commissioning_forced_signal_banner.png` | Explicit amber Virtual Commissioning Banner, forced `tank.003.fill_pct = 95.0%` triggering `LEVEL_HIGH`, `PLC_STOPPED` transitioning to `[ClearedUnacked]` | **PASS** |
| `m4_10_multi_unit_concurrent_plcs_hmi.png` | Multi-unit concurrent PLCs (`2 Hz` + `5 Hz`) operating simultaneously in ISA-101 HMI | **PASS** |
| `m4_11_challenge_a07_evaluated_pass.png` | M4 Challenge `A07` evaluated live with all 4 quantitative PLC + ISC criteria `[OK]` | **PASS** |
| `m4_12_fbd_editor_localized_en.png` | Full English localization of top bar, FBD block library, editor toolbar, and live online monitor | **PASS** |
| `m4_automate_and_run.mp4` | 7.7 s (`1280×720`, 12 fps, 92 frames H.264) automated station startup -> FBD Online Monitor -> ISA-101 HMI Trends -> 3D Flow | **PASS** |

### Real Defects Caught & Fixed During M4 Visual QA (`OL-015`)
10. **Clipped right-side FBD output pin labels & Tag Picker pre-selection order (`PASS 1 MINOR -> PASS 2 FIXED`):** `CMD_RUN`/`CMD_SPD` clipped to `MD` in `FbdEditorCanvasControl.cs` (`28 px` label width -> widened to `64 px`), and `LoadSelectedControllerProgram` ran before `RefreshAvailableTagList()` in `AutomationWorkspacePanel.cs` leaving Tag Picker on `(nenhum)`. Fixed and verified crisp in Pass 2 (`m4_03`, `m4_12`).
11. **Non-valve challenge project crash in capture step 8 + cycle diagram replacement (`PASS 1 MAJOR -> PASS 2 FIXED`):** `First()` on Valve in `A05` threw when capturing step 8, and `broken` program ID did not match `AssignedProgramId`. Fixed safely with `FirstOrDefault` + Pump fallback and matching `origProgId` so `m4_05` displays the red-bordered cycle directly on canvas.
