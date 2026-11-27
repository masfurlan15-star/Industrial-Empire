# M1 Performance Benchmark Summary — Reference Hardware

- **Engine:** Godot `4.7.2-stable (official)`
- **GPU Adapter Reported by Engine:** `Intel(R) Iris(R) Xe Graphics`
- **CPU / RAM:** Intel Core i5-1135G7 (4C/8T) • ~8 GB RAM (7.74 GiB usable)
- **VSync:** Disabled during benchmark measurement to capture real frame-time ceiling & 1% low.
- **Camera Motion:** Continuous smooth orbital/zoom sweep active on every run; Proposal A↔B live switch exercised on final 1080p primary run.

## 1. Renderer Comparison (`1280×720`, Medium, Proposal A)

| Renderer | Actual Res | Duration | Avg FPS | Median FPS | 1% Low FPS | Avg FT (ms) | P95 FT (ms) | Draw Calls | Triangles | Static RAM | VRAM | Load (ms) |
|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| `forward_plus` | 1280x720 | 25.01s | 45.7 | 45.0 | 42.5 | 21.90 | 22.73 | 95 | 28,750 | 56.1 MB | 189.4 MB | 1384 |
| `mobile` | 1280x720 | 25s | 33.6 | 34.3 | 28.0 | 29.80 | 33.44 | 54 | 28,730 | 51.9 MB | 156.0 MB | 1175 |
| `gl_compatibility` | 1280x720 | 25.01s | 61.3 | 60.0 | 45.8 | 16.32 | 18.35 | 345 | 28,750 | 41.4 MB | 101.5 MB | 1173 |

## 2. Primary Sustained Benchmarks — 3 × 60s Runs (`forward_plus` Renderer, Medium, Proposal A)

| Requested Res | Actual Res (Avg across 3 runs) | Mean Avg FPS | Mean Median FPS | Mean 1% Low FPS | Mean P95 FT (ms) | Draw Calls | Triangles | Peak Static RAM | Peak VRAM |
|---|---|---:|---:|---:|---:|---:|---:|---:|---:|
| `1280x720` | `1280x720` (3×60s) | 46.3 | 46.7 | 33.4 | 24.05 | 96 | 28,946 | 58.1 MB | 189.4 MB |
| `1600x900` | `1600x900` (3×60s) | 36.4 | 36.6 | 27.4 | 30.15 | 94 | 29,446 | 58.1 MB | 205.0 MB |
| `1920x1080` | `1920x1080` (3×60s) | 30.1 | 32.3 | 16.6 | 41.07 | 93 | 29,774 | 61.8 MB | 260.2 MB |

## 3. Quality Presets, Proposal B & Compatibility 1080p Comparison

| Scenario ID | Renderer | Proposal | Quality | Actual Res | Duration | Avg FPS | Median FPS | 1% Low FPS | P95 FT (ms) | Draw Calls | Triangles |
|---|---|---|---|---|---:|---:|---:|---:|---:|---:|---:|
| `preset_forward_plus_1600x900_low_a` | `forward_plus` | TechnicalRealism | Low | 1600x900 | 25s | 38.1 | 38.8 | 25.8 | 30.56 | 95 | 29,570 |
| `primary_forward_plus_1600x900_med_a_r1` | `forward_plus` | TechnicalRealism | Medium | 1600x900 | 60.02s | 37.5 | 37.5 | 32.4 | 28.33 | 94 | 29,446 |
| `preset_forward_plus_1600x900_high_a` | `forward_plus` | TechnicalRealism | High | 1600x900 | 25.01s | 15.0 | 15.0 | 10.7 | 73.16 | 95 | 29,570 |
| `proposal_b_forward_plus_1600x900_med` | `forward_plus` | StylizedDiorama | Medium | 1600x900 | 25.01s | 57.0 | 58.4 | 38.2 | 19.85 | 89 | 17,212 |
| `proposal_b_forward_plus_1600x900_high` | `forward_plus` | StylizedDiorama | High | 1600x900 | 25.04s | 20.9 | 21.3 | 15.2 | 51.55 | 89 | 17,212 |
| `proposal_b_forward_plus_1080p_med` | `forward_plus` | StylizedDiorama | Medium | 1920x1080 | 25.02s | 41.1 | 42.4 | 24.4 | 29.51 | 90 | 17,362 |
| `compat_gl_1080p_med_a` | `gl_compatibility` | TechnicalRealism | Medium | 1920x1080 | 25.02s | 38.6 | 40.0 | 14.7 | 33.33 | 345 | 30,064 |

## 4. Complete Individual Runs Inventory

| Run ID | Renderer | Proposal | Quality | Res | Dur | Avg FPS | 1% Low | Switch? |
|---|---|---|---|---|---:|---:|---:|---|
| `compat_gl_1080p_med_a` | `gl_compatibility` | TechnicalRealism | Medium | 1920x1080 | 25.02s | 38.6 | 14.7 | False |
| `preset_forward_plus_1600x900_high_a` | `forward_plus` | TechnicalRealism | High | 1600x900 | 25.01s | 15.0 | 10.7 | False |
| `preset_forward_plus_1600x900_low_a` | `forward_plus` | TechnicalRealism | Low | 1600x900 | 25s | 38.1 | 25.8 | False |
| `primary_forward_plus_1280x720_med_a_r1` | `forward_plus` | TechnicalRealism | Medium | 1280x720 | 60s | 46.0 | 32.1 | False |
| `primary_forward_plus_1280x720_med_a_r2` | `forward_plus` | TechnicalRealism | Medium | 1280x720 | 60.01s | 46.3 | 31.0 | False |
| `primary_forward_plus_1280x720_med_a_r3` | `forward_plus` | TechnicalRealism | Medium | 1280x720 | 60s | 46.7 | 37.0 | False |
| `primary_forward_plus_1600x900_med_a_r1` | `forward_plus` | TechnicalRealism | Medium | 1600x900 | 60.02s | 37.5 | 32.4 | False |
| `primary_forward_plus_1600x900_med_a_r2` | `forward_plus` | TechnicalRealism | Medium | 1600x900 | 60s | 36.9 | 26.1 | False |
| `primary_forward_plus_1600x900_med_a_r3` | `forward_plus` | TechnicalRealism | Medium | 1600x900 | 60.02s | 34.7 | 23.8 | False |
| `primary_forward_plus_1920x1080_med_a_r1` | `forward_plus` | TechnicalRealism | Medium | 1920x1080 | 60.01s | 27.7 | 17.3 | False |
| `primary_forward_plus_1920x1080_med_a_r2` | `forward_plus` | TechnicalRealism | Medium | 1920x1080 | 60.02s | 28.3 | 14.2 | False |
| `primary_forward_plus_1920x1080_med_a_r3` | `forward_plus` | StylizedDiorama | Medium | 1920x1080 | 60.02s | 34.2 | 18.2 | True |
| `proposal_b_forward_plus_1080p_med` | `forward_plus` | StylizedDiorama | Medium | 1920x1080 | 25.02s | 41.1 | 24.4 | False |
| `proposal_b_forward_plus_1600x900_high` | `forward_plus` | StylizedDiorama | High | 1600x900 | 25.04s | 20.9 | 15.2 | False |
| `proposal_b_forward_plus_1600x900_med` | `forward_plus` | StylizedDiorama | Medium | 1600x900 | 25.01s | 57.0 | 38.2 | False |
| `renderer_forward_plus_720p_med_a` | `forward_plus` | TechnicalRealism | Medium | 1280x720 | 25.01s | 45.7 | 42.5 | False |
| `renderer_gl_compatibility_720p_med_a` | `gl_compatibility` | TechnicalRealism | Medium | 1280x720 | 25.01s | 61.3 | 45.8 | False |
| `renderer_mobile_720p_med_a` | `mobile` | TechnicalRealism | Medium | 1280x720 | 25s | 33.6 | 28.0 | False |
