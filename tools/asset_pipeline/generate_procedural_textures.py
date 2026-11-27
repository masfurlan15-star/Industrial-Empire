#!/usr/bin/env python3
"""Deterministic procedural industrial texture generator (grating, wear mask, signage, gauge dial, HMI faceplate).
Uses pure Python stdlib (zero extra dependencies) for crisp, reproducible industrial maps with SHA-256 provenance.
"""

from __future__ import annotations

import datetime as dt
import hashlib
import json
import math
import struct
import zlib
from pathlib import Path


def write_png_rgba(path: Path, width: int, height: int, pixels: bytearray) -> str:
    path.parent.mkdir(parents=True, exist_ok=True)
    raw = bytearray()
    stride = width * 4
    for y in range(height):
        raw.append(0)  # Filter type 0 (None)
        raw.extend(pixels[y * stride : (y + 1) * stride])

    def chunk(tag: bytes, data: bytes) -> bytes:
        crc = zlib.crc32(tag + data) & 0xFFFFFFFF
        return struct.pack(">I", len(data)) + tag + data + struct.pack(">I", crc)

    ihdr = struct.pack(">IIBBBBB", width, height, 8, 6, 0, 0, 0)
    compressed = zlib.compress(bytes(raw), level=6)
    png = b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", ihdr) + chunk(b"IDAT", compressed) + chunk(b"IEND", b"")
    path.write_bytes(png)
    return hashlib.sha256(png).hexdigest()


def hash2d(ix: int, iy: int, seed: int) -> float:
    n = (ix * 374761393 + iy * 668265263 + seed * 1442695041) & 0xFFFFFFFF
    n = ((n ^ (n >> 13)) * 1274126177) & 0xFFFFFFFF
    return ((n ^ (n >> 16)) & 0xFFFFFF) / 16777216.0


def value_noise(x: float, y: float, period_x: int, period_y: int, seed: int) -> float:
    fx = math.floor(x)
    fy = math.floor(y)
    tx = x - fx
    ty = y - fy
    ux = tx * tx * (3.0 - 2.0 * tx)
    uy = ty * ty * (3.0 - 2.0 * ty)
    x0 = fx % period_x
    y0 = fy % period_y
    x1 = (x0 + 1) % period_x
    y1 = (y0 + 1) % period_y
    a = hash2d(x0, y0, seed)
    b = hash2d(x1, y0, seed)
    c = hash2d(x0, y1, seed)
    d = hash2d(x1, y1, seed)
    return (a * (1.0 - ux) + b * ux) * (1.0 - uy) + (c * (1.0 - ux) + d * ux) * uy


def fbm_tileable(u: float, v: float, base_px: int, base_py: int, octaves: int, seed: int) -> float:
    total = 0.0
    amp = 0.5
    norm = 0.0
    px, py = base_px, base_py
    for o in range(octaves):
        total += amp * value_noise(u * px, v * py, px, py, seed + o * 97)
        norm += amp
        amp *= 0.5
        px *= 2
        py *= 2
    return total / norm


def set_px(buf: bytearray, w: int, h: int, x: int, y: int, r: int, g: int, b: int, a: int = 255) -> None:
    if 0 <= x < w and 0 <= y < h:
        idx = (y * w + x) * 4
        buf[idx] = max(0, min(255, r))
        buf[idx + 1] = max(0, min(255, g))
        buf[idx + 2] = max(0, min(255, b))
        buf[idx + 3] = max(0, min(255, a))


def fill_rect(buf: bytearray, w: int, h: int, x0: int, y0: int, x1: int, y1: int, col: tuple[int, int, int, int]) -> None:
    r, g, b, a = col
    for y in range(max(0, y0), min(h, y1)):
        row = y * w * 4
        for x in range(max(0, x0), min(w, x1)):
            idx = row + x * 4
            buf[idx] = r
            buf[idx + 1] = g
            buf[idx + 2] = b
            buf[idx + 3] = a


def draw_line(buf: bytearray, w: int, h: int, x0: int, y0: int, x1: int, y1: int, col: tuple[int, int, int, int], thick: int = 1) -> None:
    dx = abs(x1 - x0)
    dy = abs(y1 - y0)
    steps = max(dx, dy, 1)
    r, g, b, a = col
    half = thick // 2
    for i in range(steps + 1):
        t = i / steps
        cx = int(round(x0 + (x1 - x0) * t))
        cy = int(round(y0 + (y1 - y0) * t))
        for oy in range(-half, half + 1):
            for ox in range(-half, half + 1):
                set_px(buf, w, h, cx + ox, cy + oy, r, g, b, a)


# Minimal 5x7 crisp industrial bitmap font for signage (zero garbled AI glyphs!)
FONT_5X7 = {
    "A": ["01110", "10001", "10001", "11111", "10001", "10001", "10001"],
    "B": ["11110", "10001", "10001", "11110", "10001", "10001", "11110"],
    "C": ["01111", "10000", "10000", "10000", "10000", "10000", "01111"],
    "D": ["11110", "10001", "10001", "10001", "10001", "10001", "11110"],
    "E": ["11111", "10000", "10000", "11110", "10000", "10000", "11111"],
    "F": ["11111", "10000", "10000", "11110", "10000", "10000", "10000"],
    "G": ["01111", "10000", "10000", "10111", "10001", "10001", "01110"],
    "H": ["10001", "10001", "10001", "11111", "10001", "10001", "10001"],
    "I": ["11111", "00100", "00100", "00100", "00100", "00100", "11111"],
    "K": ["10001", "10010", "10100", "11000", "10100", "10010", "10001"],
    "L": ["10000", "10000", "10000", "10000", "10000", "10000", "11111"],
    "M": ["10001", "11011", "10101", "10101", "10001", "10001", "10001"],
    "N": ["10001", "11001", "10101", "10011", "10001", "10001", "10001"],
    "O": ["01110", "10001", "10001", "10001", "10001", "10001", "01110"],
    "P": ["11110", "10001", "10001", "11110", "10000", "10000", "10000"],
    "R": ["11110", "10001", "10001", "11110", "10100", "10010", "10001"],
    "S": ["01111", "10000", "10000", "01110", "00001", "00001", "11110"],
    "T": ["11111", "00100", "00100", "00100", "00100", "00100", "00100"],
    "U": ["10001", "10001", "10001", "10001", "10001", "10001", "01110"],
    "V": ["10001", "10001", "10001", "10001", "10001", "01010", "00100"],
    "W": ["10001", "10001", "10001", "10101", "10101", "11011", "10001"],
    "0": ["01110", "10011", "10101", "10101", "11001", "10001", "01110"],
    "1": ["00100", "01100", "00100", "00100", "00100", "00100", "01110"],
    "2": ["01110", "10001", "00001", "00110", "01000", "10000", "11111"],
    "3": ["11110", "00001", "00001", "01110", "00001", "00001", "11110"],
    "4": ["00010", "00110", "01010", "10010", "11111", "00010", "00010"],
    "5": ["11111", "10000", "11110", "00001", "00001", "10001", "01110"],
    "6": ["01110", "10000", "11110", "10001", "10001", "10001", "01110"],
    "7": ["11111", "00001", "00010", "00100", "01000", "01000", "01000"],
    "8": ["01110", "10001", "10001", "01110", "10001", "10001", "01110"],
    "9": ["01110", "10001", "10001", "01111", "00001", "00001", "01110"],
    "-": ["00000", "00000", "00000", "11111", "00000", "00000", "00000"],
    "/": ["00001", "00010", "00010", "00100", "01000", "01000", "10000"],
    ".": ["00000", "00000", "00000", "00000", "00000", "01100", "01100"],
    " ": ["00000", "00000", "00000", "00000", "00000", "00000", "00000"],
}


def draw_text(buf: bytearray, w: int, h: int, x: int, y: int, text: str, scale: int, col: tuple[int, int, int, int]) -> None:
    cursor = x
    for ch in text.upper():
        glyph = FONT_5X7.get(ch, FONT_5X7[" "])
        for row_idx, row in enumerate(glyph):
            for col_idx, bit in enumerate(row):
                if bit == "1":
                    fill_rect(
                        buf,
                        w,
                        h,
                        cursor + col_idx * scale,
                        y + row_idx * scale,
                        cursor + (col_idx + 1) * scale,
                        y + (row_idx + 1) * scale,
                        col,
                    )
        cursor += 6 * scale


def generate_grating(out_dir: Path) -> dict[str, dict]:
    w = h = 512
    albedo = bytearray(w * h * 4)
    normal = bytearray(w * h * 4)
    rough = bytearray(w * h * 4)
    height_map = [[0.0] * w for _ in range(h)]

    for y in range(h):
        for x in range(w):
            # Bearing bars every 32px, cross twisted rods every 64px
            bx = x % 32
            by = y % 64
            on_bearing = bx < 6 or bx >= 30
            on_cross = by < 5
            n = fbm_tileable(x / w, y / h, 8, 8, 3, 101)

            if on_bearing or on_cross:
                ht = 1.0 if on_bearing else 0.78
                if on_bearing and (bx == 5 or bx == 30):
                    ht = 0.65
                height_map[y][x] = ht
                base = int(126 + (n - 0.5) * 26 + (10 if on_bearing else -6))
                set_px(albedo, w, h, x, y, base, base + 3, base + 5, 255)
                rg = int(132 + (n - 0.5) * 35)
                set_px(rough, w, h, x, y, rg, rg, rg, 255)
            else:
                height_map[y][x] = 0.05
                # Dark recessed void beneath galvanized grating (opaque solid deck safe for all renderers)
                set_px(albedo, w, h, x, y, 28, 31, 35, 255)
                set_px(rough, w, h, x, y, 230, 230, 230, 255)

    for y in range(h):
        for x in range(w):
            hl = height_map[y][(x - 1) % w]
            hr = height_map[y][(x + 1) % w]
            hd = height_map[(y + 1) % h][x]
            hu = height_map[(y - 1) % h][x]
            dx = (hl - hr) * 2.4
            dy = (hu - hd) * 2.4
            dz = 1.0
            inv = 1.0 / math.sqrt(dx * dx + dy * dy + dz * dz)
            nx = int((dx * inv * 0.5 + 0.5) * 255)
            ny = int((dy * inv * 0.5 + 0.5) * 255)
            nz = int((dz * inv * 0.5 + 0.5) * 255)
            set_px(normal, w, h, x, y, nx, ny, nz, 255)

    files = {}
    for suffix, data in (("albedo", albedo), ("normal", normal), ("roughness", rough)):
        p = out_dir / f"industrial_grating_{suffix}.png"
        sha = write_png_rgba(p, w, h, data)
        files[suffix] = {"path": p, "sha256": sha}
    return files


def generate_wear_mask(out_dir: Path) -> dict[str, dict]:
    w = h = 512
    buf = bytearray(w * h * 4)
    for y in range(h):
        v = y / h
        for x in range(w):
            u = x / w
            # Subtle vertical rainwater streaking + soft mottled grime (restrained industrial aging)
            streak = fbm_tileable(u, v * 0.35, 24, 6, 4, 211)
            mottle = fbm_tileable(u, v, 8, 8, 4, 307)
            val = 0.42 + (streak * 0.35 + mottle * 0.65 - 0.5) * 0.48
            # Slightly rougher near bottom splash zone (v close to 1)
            val += max(0.0, (v - 0.72) * 0.45)
            c = int(max(90, min(225, val * 255)))
            set_px(buf, w, h, x, y, c, c, c, 255)
    p = out_dir / "industrial_wear_roughness_mask.png"
    return {"roughness": {"path": p, "sha256": write_png_rgba(p, w, h, buf)}}


def generate_station_sign(out_dir: Path) -> dict[str, dict]:
    w, h = 1024, 512
    buf = bytearray(w * h * 4)
    # Matte ivory-steel enamel plate with graphite frame and industrial blue header
    fill_rect(buf, w, h, 0, 0, w, h, (48, 54, 59, 255))
    fill_rect(buf, w, h, 18, 18, w - 18, h - 18, (223, 222, 213, 255))
    fill_rect(buf, w, h, 18, 18, w - 18, 136, (52, 91, 112, 255))
    # Subtle amber hazard stripe along bottom edge
    fill_rect(buf, w, h, 18, h - 56, w - 18, h - 18, (189, 152, 83, 255))
    for stripe_x in range(-60, w, 64):
        for dy in range(38):
            x_start = stripe_x + dy
            fill_rect(buf, w, h, x_start, h - 56 + dy, x_start + 24, h - 55 + dy, (48, 54, 59, 255))

    draw_text(buf, w, h, 52, 52, "VALE MERIDIAN UTILITIES", 6, (223, 222, 213, 255))
    draw_text(buf, w, h, 52, 174, "EST-VM-01", 11, (48, 54, 59, 255))
    draw_text(buf, w, h, 52, 276, "WATER TRANSFER STATION", 5, (52, 91, 112, 255))
    draw_text(buf, w, h, 52, 336, "DN150  MAX 6.0 BAR  400V 3PH", 4, (74, 82, 88, 255))
    draw_text(buf, w, h, 52, 386, "AUTHORIZED PERSONNEL ONLY", 4, (136, 107, 85, 255))

    # Crisp flow indicator arrow icon on right
    fill_rect(buf, w, h, 760, 184, 960, 310, (52, 91, 112, 255))
    fill_rect(buf, w, h, 795, 232, 885, 262, (223, 222, 213, 255))
    for k in range(42):
        draw_line(buf, w, h, 885 + k, 247 - (42 - k), 885 + k, 247 + (42 - k), (223, 222, 213, 255), 1)

    p = out_dir / "station_sign_est_vm_01.png"
    return {"albedo": {"path": p, "sha256": write_png_rgba(p, w, h, buf)}}


def generate_gauge_dial(out_dir: Path) -> dict[str, dict]:
    w = h = 512
    cx = cy = 256
    buf = bytearray(w * h * 4)
    fill_rect(buf, w, h, 0, 0, w, h, (45, 50, 54, 255))

    for y in range(h):
        for x in range(w):
            dist = math.hypot(x - cx, y - cy)
            if dist <= 236:
                set_px(buf, w, h, x, y, 226, 224, 214, 255)
            elif dist <= 248:
                set_px(buf, w, h, x, y, 90, 96, 102, 255)

    # Radial scale ticks from -135 deg to +135 deg (0..10 BAR)
    for step in range(21):
        ang = math.radians(-225 + step * (270.0 / 20.0))
        is_major = step % 2 == 0
        r_out = 216
        r_in = 178 if is_major else 196
        col = (165, 76, 58, 255) if step >= 16 else (42, 48, 52, 255)
        draw_line(
            buf,
            w,
            h,
            int(cx + math.cos(ang) * r_in),
            int(cy + math.sin(ang) * r_in),
            int(cx + math.cos(ang) * r_out),
            int(cy + math.sin(ang) * r_out),
            col,
            thick=4 if is_major else 2,
        )

    draw_text(buf, w, h, 212, 330, "BAR", 5, (48, 54, 59, 255))
    draw_text(buf, w, h, 180, 140, "0 - 10", 4, (74, 82, 88, 255))

    p = out_dir / "pressure_gauge_dial.png"
    return {"albedo": {"path": p, "sha256": write_png_rgba(p, w, h, buf)}}


def generate_mcc_hmi(out_dir: Path) -> dict[str, dict]:
    w, h = 512, 384
    buf = bytearray(w * h * 4)
    fill_rect(buf, w, h, 0, 0, w, h, (34, 40, 45, 255))
    fill_rect(buf, w, h, 12, 12, w - 12, 62, (52, 91, 112, 255))
    draw_text(buf, w, h, 26, 26, "MCC-01  STATUS", 4, (223, 222, 213, 255))

    # Minimal vector process schematic (T1 -> Pump -> T2)
    fill_rect(buf, w, h, 38, 112, 118, 252, (74, 84, 92, 255))
    fill_rect(buf, w, h, 46, 152, 110, 244, (52, 91, 112, 255))
    fill_rect(buf, w, h, 394, 112, 474, 252, (74, 84, 92, 255))
    fill_rect(buf, w, h, 402, 182, 466, 244, (52, 91, 112, 255))
    draw_line(buf, w, h, 118, 210, 224, 210, (160, 170, 176, 255), 5)
    draw_line(buf, w, h, 288, 210, 394, 210, (160, 170, 176, 255), 5)
    fill_rect(buf, w, h, 224, 176, 288, 244, (98, 124, 104, 255))

    draw_text(buf, w, h, 58, 268, "TK-01", 3, (210, 212, 206, 255))
    draw_text(buf, w, h, 224, 268, "P-01", 3, (210, 212, 206, 255))
    draw_text(buf, w, h, 412, 268, "TK-02", 3, (210, 212, 206, 255))
    fill_rect(buf, w, h, 24, 316, w - 24, 360, (46, 54, 60, 255))
    draw_text(buf, w, h, 38, 328, "AUTO  OK  4.2 BAR", 3, (189, 152, 83, 255))

    p = out_dir / "mcc_hmi_faceplate.png"
    return {"albedo": {"path": p, "sha256": write_png_rgba(p, w, h, buf)}}


def main() -> int:
    repo_root = Path(__file__).resolve().parents[2]
    out_dir = repo_root / "src" / "IndustrialEmpire.Game" / "assets" / "textures" / "procedural"
    manifest_path = repo_root / "art-source" / "procedural" / "procedural_textures_manifest.json"
    manifest_path.parent.mkdir(parents=True, exist_ok=True)

    generated = {
        "industrial_grating": generate_grating(out_dir),
        "industrial_wear_mask": generate_wear_mask(out_dir),
        "station_sign_est_vm_01": generate_station_sign(out_dir),
        "pressure_gauge_dial": generate_gauge_dial(out_dir),
        "mcc_hmi_faceplate": generate_mcc_hmi(out_dir),
    }

    records = []
    now = dt.datetime.now(dt.timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ")
    for name, maps in generated.items():
        map_entries = {}
        for slot, info in maps.items():
            rel = info["path"].relative_to(repo_root).as_posix()
            map_entries[slot] = {
                "runtime_path": rel,
                "sha256": info["sha256"],
                "size_bytes": info["path"].stat().st_size,
            }
        combined = hashlib.sha256(
            "|".join(f"{k}:{v['sha256']}" for k, v in sorted(map_entries.items())).encode("utf-8")
        ).hexdigest()
        records.append(
            {
                "asset_id": f"tex.proc.{name}",
                "name": name,
                "generated_at": now,
                "script": "tools/asset_pipeline/generate_procedural_textures.py",
                "combined_sha256": combined,
                "maps": map_entries,
            }
        )

    manifest_path.write_text(json.dumps(records, indent=2), encoding="utf-8")
    print(f"PROC_TEXTURES_STATUS=PASS ({len(records)} texture families generated)")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
