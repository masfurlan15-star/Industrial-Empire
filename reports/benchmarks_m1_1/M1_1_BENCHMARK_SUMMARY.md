# M1.1 Scalability Benchmark Summary — Adaptive Industrial Realism (`0.2.1`)

- **Engine:** Godot `4.7.2-stable (official)` | **GPU:** `Intel(R) Iris(R) Xe Graphics`
- **CPU / RAM:** Intel Core i5-1135G7 (4C/8T) • ~8 GB RAM | **VSync:** Disabled
- **Thermal Probe:** ﻿Unavailable without Windows admin privileges (WMI MSAcpi_ThermalZoneTemperature requires elevation).

## 1. Render Mode Ablation on S2 (100 Equipments, `1280×720`, Medium, Identical Camera & Seed)

| Run | Renderer | Scenario (Eq) | Render Mode | Res / Qual | Avg FPS | Med FPS | 1% Low | P95/P99 ms | Draws | Tris | LOD 0/1/2/3 | RAM/VRAM | Load |
|---|---|---|---|---|---:|---:|---:|---:|---:|---:|---|---|---:|
| `triage_s2_tech_nodes_720p_med` | `forward_plus` | S2 (100) | TechnicalIsolated | 1280x720 Medium | 32.9 | 32.1 | 24.8 | 34.72/37.27 | 205 | 129,500 | 100/0/0/0 | 62.9/185 MB | 1855 ms |
| `triage_s2_diorama_nodes_720p_med` | `forward_plus` | S2 (100) | DioramaIsolated | 1280x720 Medium | 48.0 | 46.7 | 38.9 | 23.33/25.00 | 186 | 88,232 | 0/100/0/0 | 62.6/185 MB | 1221 ms |
| `triage_s2_air_lod_nodes_720p_med` | `forward_plus` | S2 (100) | AirLodNodes | 1280x720 Medium | 36.0 | 36.0 | 30.4 | 31.67/31.98 | 179 | 58,110 | 0/37/55/8 | 62.7/185 MB | 1084 ms |
| `triage_s2_air_instanced_720p_med` | `forward_plus` | S2 (100) | AirHybridInstanced | 1280x720 Medium | 34.1 | 33.8 | 23.5 | 32.41/34.32 | 171 | 92,878 | 0/37/55/8 | 64.9/185 MB | 1194 ms |

## 2. Primary Sustained Benchmarks — 3 × 60s Runs (`forward_plus`, AIR Hybrid Instanced, Medium)

| Scenario | Res (3×60s) | Mean Avg FPS | Mean Med FPS | Mean 1% Low | Mean P95 / P99 ms | Draws | Tris | LOD 0/1/2/3 | Peak RAM / VRAM |
|---|---|---:|---:|---:|---:|---:|---:|---|---|
| **S1 (25 eq)** | `1600x900` (3×60s) | 30.7 | 30.0 | 20.9 | 35.57 / 38.21 | 85 | 35,482 | 0/21/4/0 | 62.4 / 201 MB |
| **S2 (100 eq)** | `1600x900` (3×60s) | 26.4 | 26.4 | 18.7 | 42.19 / 44.94 | 168 | 97,928 | 0/45/53/2 | 70.6 / 201 MB |
| **S3 (500 eq)** | `1280x720` (3×60s) | 31.0 | 31.3 | 19.8 | 34.72 / 36.99 | 200 | 77,694 | 0/31/265/204 | 83.2 / 187 MB |

## 3. Separated Conditions on S3 (Static vs Camera Sweep vs Selection vs Simultaneous State Updates)

| Condition | Cam | Sel | State Rate | Avg FPS | 1% Low | P95 ms | State Driver ms | Visual Sync ms | Draws | Tris |
|---|---|---|---:|---:|---:|---:|---:|---:|---:|---:|
| `cond_s3_static_720p_med` | static | False | 0% | 31.5 | 27.6 | 33.33 | 0.000 | 0.000 | 212 | 77,106 |
| `rend_s3_forward_plus_720p_med` | sweep | False | 0% | 30.0 | 14.5 | 35.92 | 0.000 | 0.000 | 226 | 76,186 |
| `cond_s3_selected_720p_med` | sweep | True | 0% | 31.5 | 19.6 | 34.72 | 0.000 | 0.000 | 237 | 78,194 |
| `cond_s3_state25_720p_med` | sweep | False | 25% | 30.9 | 16.6 | 34.72 | 0.118 | 0.415 | 222 | 75,286 |
| `cond_s3_state100_720p_med` | sweep | False | 100% | 31.5 | 18.0 | 34.72 | 0.267 | 0.800 | 226 | 76,186 |

## 4. Multi-Resolution, Quality Presets & Large-Scale Stress Tests (S3 / S4 1,000 eq / S5 2,500 eq)

| Run | Renderer | Scenario (Eq) | Render Mode | Res / Qual | Avg FPS | Med FPS | 1% Low | P95/P99 ms | Draws | Tris | LOD 0/1/2/3 | RAM/VRAM | Load |
|---|---|---|---|---|---:|---:|---:|---:|---:|---:|---|---|---:|
| `rend_s3_forward_plus_720p_med` | `forward_plus` | S3 (500) | AirHybridInstanced | 1280x720 Medium | 30.0 | 30.0 | 14.5 | 35.92/43.68 | 226 | 76,186 | 0/0/238/262 | 68.7/185 MB | 3083 ms |
| `rend_s3_compat_gl_720p_med` | `gl_compatibility` | S3 (500) | AirHybridInstanced | 1280x720 Medium | 26.0 | 29.6 | 8.3 | 78.54/110.99 | 334 | 75,286 | 0/0/238/262 | 51.9/101 MB | 1739 ms |
| `res_s3_air_900p_low` | `forward_plus` | S3 (500) | AirHybridInstanced | 1600x900 Low | 30.0 | 30.0 | 19.9 | 36.52/40.75 | 219 | 59,866 | 0/0/97/403 | 73.7/191 MB | 2085 ms |
| `res_s3_air_900p_med` | `forward_plus` | S3 (500) | AirHybridInstanced | 1600x900 Medium | 22.7 | 23.1 | 9.3 | 50.00/67.50 | 224 | 75,546 | 0/0/267/233 | 73.7/202 MB | 2031 ms |
| `res_s3_air_900p_high` | `forward_plus` | S3 (500) | AirHybridInstanced | 1600x900 High | 11.9 | 12.0 | 9.4 | 88.12/93.42 | 262 | 145,946 | 0/40/392/68 | 69.4/264 MB | 2030 ms |
| `res_s3_air_1080p_med` | `forward_plus` | S3 (500) | AirHybridInstanced | 1920x1080 Medium | 17.8 | 17.4 | 13.3 | 61.14/66.28 | 233 | 76,810 | 0/0/287/213 | 75.5/218 MB | 2008 ms |
| `scale_s4_1000eq_fp_720p_med` | `forward_plus` | S4 (1000) | AirHybridInstanced | 1280x720 Medium | 29.5 | 30.0 | 15.7 | 36.39/40.16 | 354 | 115,772 | 0/0/158/842 | 84.4/187 MB | 1902 ms |
| `scale_s4_1000eq_fp_900p_low` | `forward_plus` | S4 (1000) | AirHybridInstanced | 1600x900 Low | 28.9 | 30.0 | 12.8 | 41.67/51.37 | 327 | 99,372 | 0/0/0/1000 | 75.7/191 MB | 2145 ms |
| `scale_s4_1000eq_compat_720p_med` | `gl_compatibility` | S4 (1000) | AirHybridInstanced | 1280x720 Medium | 20.5 | 24.2 | 7.0 | 122.90/139.05 | 415 | 114,608 | 0/0/159/841 | 56.0/102 MB | 2195 ms |
| `scale_s5_2500eq_fp_720p_low` | `forward_plus` | S5 (2500) | AirHybridInstanced | 1280x720 Low | 27.5 | 28.0 | 12.2 | 40.93/46.16 | 511 | 206,134 | 0/0/5/2495 | 70.5/180 MB | 2762 ms |
| `scale_s5_2500eq_compat_720p_low` | `gl_compatibility` | S5 (2500) | AirHybridInstanced | 1280x720 Low | 25.7 | 29.2 | 8.4 | 80.81/107.03 | 534 | 204,504 | 0/0/5/2495 | 48.0/100 MB | 1922 ms |
