"""Blender 4.5+ parameterized procedural generator for the Industrial Empire M1 Pilot Station.

Generates reusable modular industrial assets in two geometric profiles sharing identical SI port dimensions:
  - technical (Proposal A — Realismo Industrial Técnico): full bolts, cooling fins, weld rings, structural bevels
  - diorama   (Proposal B — Diorama Industrial Estilizado): streamlined isometric silhouettes, reduced triangle count

Usage:
  blender --background --python art-source/procedural/build_station_kit.py -- --profiles technical diorama
"""

from __future__ import annotations

import argparse
import datetime as dt
import hashlib
import json
import math
import sys
from pathlib import Path

import bmesh
import bpy

SCRIPT_DIR = Path(__file__).resolve().parent
if str(SCRIPT_DIR) not in sys.path:
    sys.path.insert(0, str(SCRIPT_DIR))

from common_geometry import (
    add_box,
    add_cylinder,
    add_dished_head,
    add_flange,
    add_handrail_segment,
    add_swept_elbow,
    apply_planar_uv_to_material,
    create_mesh_object,
    export_glb_and_blend,
    get_or_create_materials,
    reset_scene,
)


def build_tank_vertical(profile: str) -> None:
    """20 m^3 vertical industrial water storage tank.
    Ports (Blender Z-up):
      - Bottom Suction/Discharge DN150: (+1.55, 0.0, 0.65)
      - Top Inlet DN150:                (-1.55, 0.0, 3.15)
    """
    detailed = profile == "technical"
    mats = get_or_create_materials()
    bm = bmesh.new()

    segs = 36 if detailed else 20
    radius = 1.30
    shell_h = 3.10
    plinth_h = 0.28

    # Chamfered concrete ring foundation plinth
    add_cylinder(bm, radius + 0.16, radius + 0.13, plinth_h, segs, (0.0, 0.0, plinth_h * 0.5), mat_index=5)
    # Steel base skirt flange + anchor chairs
    add_cylinder(bm, radius + 0.06, radius + 0.06, 0.05, segs, (0.0, 0.0, plinth_h + 0.025), mat_index=2)
    chair_count = 8 if detailed else 6
    for i in range(chair_count):
        ang = (2.0 * math.pi * i) / chair_count
        cx = math.cos(ang) * (radius + 0.04)
        cy = math.sin(ang) * (radius + 0.04)
        yaw = math.degrees(ang)
        add_box(bm, (0.14, 0.10, 0.16), (cx, cy, plinth_h + 0.10), (0.0, 0.0, yaw), mat_index=2)
        if detailed:
            add_cylinder(bm, 0.016, 0.016, 0.20, 6, (math.cos(ang) * (radius + 0.09), math.sin(ang) * (radius + 0.09), plinth_h + 0.08), mat_index=4)

    # Main welded cylindrical shell
    z_shell_base = plinth_h + 0.05
    add_cylinder(bm, radius, radius, shell_h, segs, (0.0, 0.0, z_shell_base + shell_h * 0.5), mat_index=0)

    # Horizontal structural stiffening / weld-seam rings
    ring_heights = (z_shell_base + 0.85, z_shell_base + 1.85, z_shell_base + 2.85) if detailed else (z_shell_base + 1.05, z_shell_base + 2.45)
    for rz in ring_heights:
        add_cylinder(bm, radius + 0.032, radius + 0.032, 0.055, segs, (0.0, 0.0, rz), mat_index=2)

    # Dished elliptical top dome
    z_dome_base = z_shell_base + shell_h
    add_dished_head(bm, radius, 0.56, z_dome_base, ring_steps=7 if detailed else 4, segs=segs, mat_index=0)

    # Top central gooseneck breather vent
    add_cylinder(bm, 0.055, 0.055, 0.34, 14 if detailed else 10, (0.0, 0.0, z_dome_base + 0.68), mat_index=4)
    add_box(bm, (0.20, 0.11, 0.09), (0.07, 0.0, z_dome_base + 0.86), mat_index=4)

    # Top bolted inspection manway
    add_cylinder(bm, 0.28, 0.28, 0.24, 20 if detailed else 12, (0.55, 0.0, z_dome_base + 0.42), mat_index=2)
    add_flange(bm, (0.55, 0.0, z_dome_base + 0.54), "Z", 0.22, 0.34, 0.035, 10 if detailed else 0, 2, 4, 6, detailed)

    # Side lower bolted manway (facing -Y front)
    add_cylinder(bm, 0.26, 0.26, 0.28, 20 if detailed else 12, (0.0, -radius - 0.06, 0.96), (90.0, 0.0, 0.0), mat_index=2)
    add_flange(bm, (0.0, -radius - 0.20, 0.96), "Y", 0.20, 0.32, 0.035, 10 if detailed else 0, 2, 4, 6, detailed)
    # Davit hinge arm on side manway
    add_box(bm, (0.04, 0.18, 0.04), (0.30, -radius - 0.12, 1.12), mat_index=3)
    add_cylinder(bm, 0.02, 0.02, 0.34, 8, (0.32, -radius - 0.18, 0.98), mat_index=3)

    # Process Nozzle 1: Bottom Suction/Discharge DN150 at (+1.55, 0, 0.65)
    add_cylinder(bm, 0.084, 0.084, 0.42, 18 if detailed else 12, (radius + 0.06, 0.0, 0.65), (0.0, 90.0, 0.0), mat_index=2)
    add_flange(bm, (1.55, 0.0, 0.65), "X", 0.084, 0.142, 0.026, 8 if detailed else 0, 2, 4, 6, detailed)

    # Process Nozzle 2: Top Inlet DN150 at (-1.55, 0, 3.15)
    add_cylinder(bm, 0.084, 0.084, 0.42, 18 if detailed else 12, (-radius - 0.06, 0.0, 3.15), (0.0, 90.0, 0.0), mat_index=2)
    add_flange(bm, (-1.55, 0.0, 3.15), "X", 0.084, 0.142, 0.026, 8 if detailed else 0, 2, 4, 6, detailed)

    # External magnetic level sight-glass gauge (front-right angle -50 deg)
    lg_ang = math.radians(-52.0)
    lg_x = math.cos(lg_ang) * (radius + 0.18)
    lg_y = math.sin(lg_ang) * (radius + 0.18)
    add_cylinder(bm, 0.032, 0.032, 2.35, 12, (lg_x, lg_y, 1.92), mat_index=4)
    # Level sight scale backing + glass tube (slot 11 clean industrial ivory-gray, never sign_face!)
    add_box(bm, (0.05, 0.06, 2.18), (lg_x + math.cos(lg_ang) * 0.04, lg_y + math.sin(lg_ang) * 0.04, 1.92), (0.0, 0.0, math.degrees(lg_ang)), mat_index=11)
    add_box(bm, (0.02, 0.04, 1.38), (lg_x + math.cos(lg_ang) * 0.065, lg_y + math.sin(lg_ang) * 0.065, 1.52), (0.0, 0.0, math.degrees(lg_ang)), mat_index=7)
    for tz in (0.80, 3.04):
        add_box(bm, (0.24, 0.05, 0.05), (math.cos(lg_ang) * (radius + 0.08), math.sin(lg_ang) * (radius + 0.08), tz), (0.0, 0.0, math.degrees(lg_ang)), mat_index=2)

    # Top perimeter safety handrail ring
    rail_r = radius - 0.08
    rail_posts = 12 if detailed else 8
    z_rail_base = z_dome_base + 0.14
    for i in range(rail_posts):
        a0 = (2.0 * math.pi * i) / rail_posts
        a1 = (2.0 * math.pi * ((i + 1) % rail_posts)) / rail_posts
        p0 = (math.cos(a0) * rail_r, math.sin(a0) * rail_r, z_rail_base)
        p1 = (math.cos(a1) * rail_r, math.sin(a1) * rail_r, z_rail_base)
        add_handrail_segment(bm, p0, p1, height=1.02, post_spacing=1.5, mat_index=7, include_kickplate=detailed)

    # Vertical caged steel access ladder on +Y side
    lad_y = radius + 0.16
    lad_h = z_dome_base + 0.90
    for sx in (-0.21, 0.21):
        add_box(bm, (0.035, 0.05, lad_h - 0.20), (sx, lad_y, 0.20 + (lad_h - 0.20) * 0.5), mat_index=3)
    rung_count = int((lad_h - 0.40) / 0.30)
    for r in range(rung_count):
        rz = 0.42 + r * 0.30
        add_cylinder(bm, 0.013, 0.013, 0.42, 8, (0.0, lad_y, rz), (0.0, 90.0, 0.0), mat_index=3)
    # Ladder standoff brackets
    for bz in (0.90, 2.10, 3.30):
        for sx in (-0.21, 0.21):
            add_box(bm, (0.04, 0.22, 0.04), (sx, radius + 0.06, bz), mat_index=2)
    # Safety cage hoops above 2.1m
    hoop_heights = (2.20, 2.85, 3.50, 4.10) if detailed else (2.30, 3.20, 4.10)
    cage_segs = 10 if detailed else 6
    for hz in hoop_heights:
        for s in range(cage_segs):
            a0 = -0.15 * math.pi + (1.30 * math.pi) * (s / cage_segs)
            a1 = -0.15 * math.pi + (1.30 * math.pi) * ((s + 1) / cage_segs)
            p0 = (math.cos(a0) * 0.36, lad_y + 0.30 + math.sin(a0) * 0.34, hz)
            p1 = (math.cos(a1) * 0.36, lad_y + 0.30 + math.sin(a1) * 0.34, hz)
            mid = ((p0[0] + p1[0]) * 0.5, (p0[1] + p1[1]) * 0.5, hz)
            seg_len = math.hypot(p1[0] - p0[0], p1[1] - p0[1])
            yaw = math.degrees(math.atan2(p1[1] - p0[1], p1[0] - p0[0]))
            add_box(bm, (seg_len + 0.01, 0.025, 0.032), mid, (0.0, 0.0, yaw), mat_index=3)
    for bar_ang in (math.radians(30), math.radians(90), math.radians(150)):
        bx = math.cos(bar_ang) * 0.36
        by = lad_y + 0.30 + math.sin(bar_ang) * 0.34
        add_box(bm, (0.024, 0.024, 1.92), (bx, by, 3.15), mat_index=3)

    create_mesh_object("TankVertical20m3", bm, mats)


def build_pump_centrifugal_skid(profile: str) -> None:
    """Horizontal centrifugal pump + finned TEFC electric motor on C-channel structural steel skid.
    Ports (Blender Z-up):
      - Horizontal Suction DN150: (-0.85, 0.0, 0.65)
      - Vertical Discharge DN150: (-0.42, 0.0, 1.08)
    Separate child mesh 'PumpShaftRotor' allows real operational shaft rotation in Godot.
    """
    detailed = profile == "technical"
    mats = get_or_create_materials()
    bm = bmesh.new()

    # Heavy C-channel welded structural baseplate skid (2.06 x 0.86 x 0.18)
    add_box(bm, (2.06, 0.86, 0.14), (0.05, 0.0, 0.11), mat_index=2, bevel=0.012 if detailed else 0.008)
    # Recessed drip-pan lip on skid top
    add_box(bm, (1.92, 0.72, 0.03), (0.05, 0.0, 0.185), mat_index=3)
    # 6 rubber vibration isolators + anchor feet
    for fx in (-0.86, 0.05, 0.96):
        for fy in (-0.36, 0.36):
            add_box(bm, (0.14, 0.12, 0.045), (fx, fy, 0.0225), mat_index=6)
            add_box(bm, (0.16, 0.14, 0.025), (fx, fy, 0.052), mat_index=2)

    # Raised mounting pedestals on skid (pump end & motor end)
    add_box(bm, (0.56, 0.46, 0.16), (-0.42, 0.0, 0.26), mat_index=2)
    add_box(bm, (0.76, 0.50, 0.16), (0.52, 0.0, 0.26), mat_index=2)

    # --- CENTRIFUGAL PUMP END (X = -0.85..-0.10, shaft axis Z = 0.65) ---
    # Spiral volute casing (thick circular shell + offset discharge scroll neck)
    volute_segs = 28 if detailed else 16
    add_cylinder(bm, 0.27, 0.27, 0.22, volute_segs, (-0.48, 0.0, 0.65), (0.0, 90.0, 0.0), mat_index=0)
    # Bolted volute backplate flange ring
    add_cylinder(bm, 0.30, 0.30, 0.045, volute_segs, (-0.36, 0.0, 0.65), (0.0, 90.0, 0.0), mat_index=2)
    if detailed:
        for i in range(10):
            ang = (2.0 * math.pi * i) / 10
            add_cylinder(bm, 0.012, 0.012, 0.07, 6, (-0.36, math.cos(ang) * 0.28, 0.65 + math.sin(ang) * 0.28), (0.0, 90.0, 0.0), mat_index=4)

    # Horizontal End-Suction nozzle -> flange at (-0.85, 0, 0.65)
    add_cylinder(bm, 0.105, 0.084, 0.26, 20 if detailed else 12, (-0.70, 0.0, 0.65), (0.0, 90.0, 0.0), mat_index=0)
    add_flange(bm, (-0.85, 0.0, 0.65), "X", 0.084, 0.142, 0.026, 8 if detailed else 0, 2, 4, 6, detailed)

    # Vertical Top-Discharge neck -> flange at (-0.42, 0, 1.08)
    add_cylinder(bm, 0.095, 0.084, 0.30, 20 if detailed else 12, (-0.42, 0.0, 0.91), mat_index=0)
    add_flange(bm, (-0.42, 0.0, 1.08), "Z", 0.084, 0.142, 0.026, 8 if detailed else 0, 2, 4, 6, detailed)

    # Bearing pedestal & pump support foot
    add_cylinder(bm, 0.11, 0.11, 0.32, 16 if detailed else 10, (-0.20, 0.0, 0.65), (0.0, 90.0, 0.0), mat_index=0)
    add_box(bm, (0.28, 0.26, 0.28), (-0.46, 0.0, 0.44), mat_index=0)
    add_box(bm, (0.14, 0.22, 0.28), (-0.16, 0.0, 0.44), mat_index=2)

    # Safety yellow/amber coupling guard arch (open bottom so rotating shaft is visible on close inspection!)
    add_cylinder(bm, 0.135, 0.135, 0.24, 16 if detailed else 10, (0.05, 0.0, 0.65), (0.0, 90.0, 0.0), mat_index=7)
    add_box(bm, (0.24, 0.27, 0.18), (0.05, 0.0, 0.52), mat_index=7)

    # --- TEFC ELECTRIC MOTOR (X = +0.20..+0.96, shaft axis Z = 0.65) ---
    motor_r = 0.23
    motor_segs = 24 if detailed else 16
    add_cylinder(bm, motor_r, motor_r, 0.56, motor_segs, (0.50, 0.0, 0.65), (0.0, 90.0, 0.0), mat_index=1)
    # Front and rear motor endbells
    add_cylinder(bm, motor_r * 0.96, motor_r * 0.80, 0.09, motor_segs, (0.20, 0.0, 0.65), (0.0, 90.0, 0.0), mat_index=2)
    add_cylinder(bm, motor_r * 0.98, motor_r * 0.92, 0.20, motor_segs, (0.86, 0.0, 0.65), (0.0, 90.0, 0.0), mat_index=2)
    # Rear fan cowl vent slots
    add_cylinder(bm, motor_r * 0.72, motor_r * 0.72, 0.04, 16, (0.96, 0.0, 0.65), (0.0, 90.0, 0.0), mat_index=6)

    # Radial cooling fins along motor stator
    fin_count = 20 if detailed else 10
    for i in range(fin_count):
        ang = (2.0 * math.pi * i) / fin_count
        # Skip bottom mounting foot zone and top junction box zone
        deg = math.degrees(ang)
        if 75 < deg < 105 or 245 < deg < 295:
            continue
        fy = math.cos(ang) * (motor_r + 0.018)
        fz = 0.65 + math.sin(ang) * (motor_r + 0.018)
        add_box(bm, (0.52, 0.036, 0.012), (0.50, fy, fz), (deg, 0.0, 0.0), mat_index=1)

    # Motor mounting feet bolted to pedestal
    for fy in (-0.18, 0.18):
        add_box(bm, (0.54, 0.12, 0.18), (0.50, fy, 0.41), mat_index=2)

    # Top cast electrical terminal/junction box + cable gland + lifting eyebolt
    add_box(bm, (0.20, 0.22, 0.16), (0.50, 0.0, 0.94), mat_index=2, bevel=0.01)
    add_cylinder(bm, 0.025, 0.025, 0.08, 10, (0.50, -0.14, 0.93), (90.0, 0.0, 0.0), mat_index=4)
    add_cylinder(bm, 0.045, 0.045, 0.02, 12, (0.32, 0.0, 0.93), (0.0, 90.0, 0.0), mat_index=4)

    create_mesh_object("PumpCentrifugalSkid", bm, mats)

    # Separate rotating shaft/coupling mesh for live animation in Godot
    bm_shaft = bmesh.new()
    add_cylinder(bm_shaft, 0.042, 0.042, 0.42, 14, (0.04, 0.0, 0.65), (0.0, 90.0, 0.0), mat_index=4)
    add_cylinder(bm_shaft, 0.085, 0.085, 0.08, 14, (0.04, 0.0, 0.65), (0.0, 90.0, 0.0), mat_index=2)
    for k in range(4):
        ang = (math.pi * 0.5) * k
        add_box(bm_shaft, (0.09, 0.02, 0.03), (0.04, math.cos(ang) * 0.08, 0.65 + math.sin(ang) * 0.08), mat_index=7)
    rotor = create_mesh_object("PumpShaftRotor", bm_shaft, mats)
    # Pivot rotor at shaft centerline for clean X-axis spin in Godot
    for v in rotor.data.vertices:
        v.co.x -= 0.04
        v.co.z -= 0.65
    rotor.location = (0.04, 0.0, 0.65)


def build_valve_gate(profile: str) -> None:
    """DN150 Flanged Gate Valve (face-to-face 0.36m along X, centered at origin)."""
    detailed = profile == "technical"
    mats = get_or_create_materials()
    bm = bmesh.new()

    segs = 18 if detailed else 12
    # Main flanged pipe throat along X (-0.18..+0.18)
    add_cylinder(bm, 0.095, 0.095, 0.34, segs, (0.0, 0.0, 0.0), (0.0, 90.0, 0.0), mat_index=13)
    add_flange(bm, (-0.18, 0.0, 0.0), "X", 0.084, 0.142, 0.024, 8 if detailed else 0, 2, 4, 6, detailed)
    add_flange(bm, (0.18, 0.0, 0.0), "X", 0.084, 0.142, 0.024, 8 if detailed else 0, 2, 4, 6, detailed)

    # Gate wedge body & bolted bonnet flange
    add_box(bm, (0.16, 0.22, 0.30), (0.0, 0.0, 0.05), mat_index=13, bevel=0.015)
    add_box(bm, (0.20, 0.26, 0.04), (0.0, 0.0, 0.21), mat_index=2, bevel=0.008)
    # Yoke arch columns + top yoke nut
    add_cylinder(bm, 0.055, 0.042, 0.22, segs, (0.0, 0.0, 0.33), mat_index=13)
    add_box(bm, (0.03, 0.16, 0.20), (0.0, 0.0, 0.45), mat_index=2)
    # Rising threaded stainless stem
    add_cylinder(bm, 0.018, 0.018, 0.34, 12, (0.0, 0.0, 0.56), mat_index=4)

    create_mesh_object("ValveGateBody", bm, mats)

    # Separate spoked cast handwheel for animation
    bm_wheel = bmesh.new()
    wheel_r = 0.175
    wheel_segs = 20 if detailed else 12
    for i in range(wheel_segs):
        a0 = (2.0 * math.pi * i) / wheel_segs
        a1 = (2.0 * math.pi * ((i + 1) % wheel_segs)) / wheel_segs
        p0 = (math.cos(a0) * wheel_r, math.sin(a0) * wheel_r, 0.0)
        p1 = (math.cos(a1) * wheel_r, math.sin(a1) * wheel_r, 0.0)
        seg_len = math.hypot(p1[0] - p0[0], p1[1] - p0[1])
        yaw = math.degrees(math.atan2(p1[1] - p0[1], p1[0] - p0[0]))
        add_box(bm_wheel, (seg_len + 0.012, 0.026, 0.026), ((p0[0] + p1[0]) * 0.5, (p0[1] + p1[1]) * 0.5, 0.0), (0.0, 0.0, yaw), mat_index=7)
    for k in range(5):
        ang = (2.0 * math.pi * k) / 5
        add_box(bm_wheel, (wheel_r, 0.022, 0.020), (math.cos(ang) * wheel_r * 0.5, math.sin(ang) * wheel_r * 0.5, 0.0), (0.0, 0.0, math.degrees(ang)), mat_index=7)
    add_cylinder(bm_wheel, 0.036, 0.036, 0.045, 12, (0.0, 0.0, 0.0), mat_index=2)
    wheel = create_mesh_object("ValveHandwheel", bm_wheel, mats)
    wheel.location = (0.0, 0.0, 0.62)


def build_valve_check(profile: str) -> None:
    """DN150 Flanged Swing Check Valve (face-to-face 0.36m along X)."""
    detailed = profile == "technical"
    mats = get_or_create_materials()
    bm = bmesh.new()

    segs = 18 if detailed else 12
    add_cylinder(bm, 0.095, 0.095, 0.34, segs, (0.0, 0.0, 0.0), (0.0, 90.0, 0.0), mat_index=2)
    add_flange(bm, (-0.18, 0.0, 0.0), "X", 0.084, 0.142, 0.024, 8 if detailed else 0, 2, 4, 6, detailed)
    add_flange(bm, (0.18, 0.0, 0.0), "X", 0.084, 0.142, 0.024, 8 if detailed else 0, 2, 4, 6, detailed)
    # Cast swing chamber + bolted top access cap
    add_cylinder(bm, 0.14, 0.14, 0.24, segs, (0.0, 0.0, 0.04), mat_index=2)
    add_flange(bm, (0.0, 0.0, 0.16), "Z", 0.09, 0.155, 0.028, 6 if detailed else 0, 2, 4, 6, detailed)
    # Side hinge pin boss
    add_cylinder(bm, 0.032, 0.032, 0.30, 10, (0.0, 0.0, 0.08), (90.0, 0.0, 0.0), mat_index=4)

    create_mesh_object("ValveCheckDN150", bm, mats)


def build_pipe_spool(length: float, profile: str) -> None:
    """Flanged DN150 straight pipe spool along X centered at origin (-L/2 .. +L/2)."""
    detailed = profile == "technical"
    mats = get_or_create_materials()
    bm = bmesh.new()

    segs = 20 if detailed else 12
    add_cylinder(bm, 0.084, 0.084, length, segs, (0.0, 0.0, 0.0), (0.0, 90.0, 0.0), mat_index=0)
    add_flange(bm, (-length * 0.5, 0.0, 0.0), "X", 0.084, 0.142, 0.024, 8 if detailed else 0, 2, 4, 6, detailed)
    add_flange(bm, (length * 0.5, 0.0, 0.0), "X", 0.084, 0.142, 0.024, 8 if detailed else 0, 2, 4, 6, detailed)

    create_mesh_object(f"PipeSpool_{int(round(length * 100))}cm", bm, mats)


def build_pipe_elbow_90(profile: str) -> None:
    """Flanged DN150 90-degree elbow from (0,0,0) pointing +X to (0.35, 0, 0.35) pointing +Z."""
    detailed = profile == "technical"
    mats = get_or_create_materials()
    bm = bmesh.new()

    bend_r = 0.35
    add_swept_elbow(bm, 0.084, bend_r, arc_steps=12 if detailed else 7, ring_segs=18 if detailed else 12, mat_index=0)
    add_flange(bm, (0.0, 0.0, 0.0), "X", 0.084, 0.142, 0.024, 8 if detailed else 0, 2, 4, 6, detailed)
    add_flange(bm, (bend_r, 0.0, bend_r), "Z", 0.084, 0.142, 0.024, 8 if detailed else 0, 2, 4, 6, detailed)

    create_mesh_object("PipeElbow90DN150", bm, mats)


def build_pipe_tee(profile: str) -> None:
    """Flanged DN150 Equal Tee: run along X (-0.25..+0.25), branch +Z to +0.25."""
    detailed = profile == "technical"
    mats = get_or_create_materials()
    bm = bmesh.new()

    segs = 18 if detailed else 12
    add_cylinder(bm, 0.084, 0.084, 0.50, segs, (0.0, 0.0, 0.0), (0.0, 90.0, 0.0), mat_index=0)
    add_cylinder(bm, 0.084, 0.084, 0.25, segs, (0.0, 0.0, 0.125), mat_index=0)
    add_flange(bm, (-0.25, 0.0, 0.0), "X", 0.084, 0.142, 0.024, 8 if detailed else 0, 2, 4, 6, detailed)
    add_flange(bm, (0.25, 0.0, 0.0), "X", 0.084, 0.142, 0.024, 8 if detailed else 0, 2, 4, 6, detailed)
    add_flange(bm, (0.0, 0.0, 0.25), "Z", 0.084, 0.142, 0.024, 8 if detailed else 0, 2, 4, 6, detailed)

    create_mesh_object("PipeTeeDN150", bm, mats)


def build_pipe_support_saddle(profile: str) -> None:
    """Structural steel pipe support pedestal for DN150 centerline at Z = 0.65m."""
    detailed = profile == "technical"
    mats = get_or_create_materials()
    bm = bmesh.new()

    # Concrete footing block
    add_box(bm, (0.38, 0.38, 0.12), (0.0, 0.0, 0.06), mat_index=5, bevel=0.01)
    # Steel baseplate + anchor bolts
    add_box(bm, (0.26, 0.26, 0.022), (0.0, 0.0, 0.131), mat_index=2)
    if detailed:
        for bx in (-0.095, 0.095):
            for by in (-0.095, 0.095):
                add_cylinder(bm, 0.012, 0.012, 0.04, 6, (bx, by, 0.15), mat_index=4)
    # H-beam vertical column (Z = 0.14..0.54)
    add_box(bm, (0.10, 0.02, 0.40), (0.0, 0.0, 0.34), mat_index=3)
    add_box(bm, (0.02, 0.10, 0.40), (-0.045, 0.0, 0.34), mat_index=3)
    add_box(bm, (0.02, 0.10, 0.40), (0.045, 0.0, 0.34), mat_index=3)
    # Saddle cross-bar & U-bolt clamp cradling Z = 0.65m pipe
    add_box(bm, (0.16, 0.34, 0.045), (0.0, 0.0, 0.545), mat_index=2)
    add_box(bm, (0.12, 0.03, 0.11), (0.0, -0.105, 0.60), (15.0, 0.0, 0.0), mat_index=2)
    add_box(bm, (0.12, 0.03, 0.11), (0.0, 0.105, 0.60), (-15.0, 0.0, 0.0), mat_index=2)
    # Upper U-bolt strap
    add_cylinder(bm, 0.094, 0.094, 0.035, 16 if detailed else 10, (0.0, 0.0, 0.65), (0.0, 90.0, 0.0), mat_index=4)

    create_mesh_object("PipeSupportSaddle", bm, mats)


def build_instrument_gauge(profile: str) -> None:
    """Industrial Bourdon pressure gauge + isolation needle valve + animated needle."""
    detailed = profile == "technical"
    mats = get_or_create_materials()
    bm = bmesh.new()

    # Impulse stem + hex union + isolation needle valve
    add_cylinder(bm, 0.018, 0.018, 0.18, 10, (0.0, 0.0, 0.09), mat_index=4)
    add_cylinder(bm, 0.026, 0.026, 0.035, 6, (0.0, 0.0, 0.04), mat_index=4)
    add_box(bm, (0.08, 0.03, 0.03), (0.04, 0.0, 0.12), mat_index=7)
    # Gauge stainless housing (facing -Y)
    add_cylinder(bm, 0.082, 0.082, 0.055, 22 if detailed else 14, (0.0, 0.0, 0.25), (90.0, 0.0, 0.0), mat_index=4)
    # Planar dial plate (mat_sign_face -> slot 10)
    add_box(bm, (0.132, 0.006, 0.132), (0.0, -0.028, 0.25), mat_index=10)
    # Glass front lens ring
    add_cylinder(bm, 0.075, 0.075, 0.008, 20 if detailed else 12, (0.0, -0.033, 0.25), (90.0, 0.0, 0.0), mat_index=8)

    obj = create_mesh_object("InstrumentPressureGauge", bm, mats)
    apply_planar_uv_to_material(obj.data, material_index=10, axis="Y")

    # Separate animated pointer needle
    bm_n = bmesh.new()
    add_box(bm_n, (0.008, 0.005, 0.055), (0.0, 0.0, 0.022), mat_index=13)
    add_cylinder(bm_n, 0.010, 0.010, 0.008, 10, (0.0, 0.0, 0.0), (90.0, 0.0, 0.0), mat_index=2)
    needle = create_mesh_object("GaugeNeedle", bm_n, mats)
    needle.location = (0.0, -0.032, 0.25)


def build_electrical_panel_mcc(profile: str) -> None:
    """Industrial NEMA/IP65 Motor Control Center (MCC) cabinet (1.20 x 0.55 x 1.85m)."""
    detailed = profile == "technical"
    mats = get_or_create_materials()
    bm = bmesh.new()

    # Concrete plinth
    add_box(bm, (1.32, 0.68, 0.14), (0.0, 0.0, 0.07), mat_index=5, bevel=0.012)
    # Dark steel plinth kick-base
    add_box(bm, (1.20, 0.55, 0.12), (0.0, 0.0, 0.20), mat_index=2)
    # Main IP65 sheet-steel cabinet enclosure
    add_box(bm, (1.20, 0.55, 1.56), (0.0, 0.0, 1.04), mat_index=11, bevel=0.014 if detailed else 0.008)
    # Sloped rain hood top overhang (outdoor industrial panel!)
    add_box(bm, (1.26, 0.64, 0.06), (0.0, -0.02, 1.84), (4.0, 0.0, 0.0), mat_index=2, bevel=0.008)

    # Double recessed front doors (-Y face)
    for dx in (-0.29, 0.29):
        add_box(bm, (0.54, 0.026, 1.44), (dx, -0.28, 1.04), mat_index=11, bevel=0.006)
        # Door rubber seam frame
        add_box(bm, (0.555, 0.012, 1.455), (dx, -0.272, 1.04), mat_index=6)
        # Stainless latch handle
        hx = dx + (0.21 if dx < 0 else -0.21)
        add_box(bm, (0.032, 0.042, 0.14), (hx, -0.305, 1.04), mat_index=2)

    # Ventilation louver slats at bottom of right door
    louver_count = 6 if detailed else 3
    for i in range(louver_count):
        add_box(bm, (0.34, 0.018, 0.022), (0.29, -0.295, 0.44 + i * 0.042), (-25.0, 0.0, 0.0), mat_index=2)

    # Embedded industrial HMI display bezel on left door (slot 12 -> planar UV)
    add_box(bm, (0.38, 0.025, 0.28), (-0.29, -0.295, 1.42), mat_index=2)
    add_box(bm, (0.34, 0.012, 0.24), (-0.29, -0.308, 1.42), mat_index=12)

    # Status indicator pilot lamps (green/amber/terracotta) + Emergency Stop mushroom button
    for idx, (lx, mat_i) in enumerate([(-0.40, 1), (-0.30, 7), (-0.20, 13)]):
        add_cylinder(bm, 0.018, 0.018, 0.028, 12, (lx, -0.302, 1.63), (90.0, 0.0, 0.0), mat_index=mat_i)
    # Rotary main disconnect switch on right door
    add_box(bm, (0.09, 0.022, 0.09), (0.29, -0.298, 1.46), mat_index=7)
    add_box(bm, (0.03, 0.045, 0.11), (0.29, -0.320, 1.46), (0.0, 35.0, 0.0), mat_index=13)
    # E-stop mushroom
    add_box(bm, (0.08, 0.025, 0.08), (0.29, -0.298, 1.24), mat_index=7)
    add_cylinder(bm, 0.028, 0.028, 0.035, 14, (0.29, -0.322, 1.24), (90.0, 0.0, 0.0), mat_index=13)

    # Bottom galvanized cable conduit risers emerging on right side
    for cy in (-0.10, 0.06):
        add_cylinder(bm, 0.028, 0.028, 0.85, 10, (0.64, cy, 0.425), mat_index=3)
        add_box(bm, (0.09, 0.06, 0.06), (0.61, cy, 0.84), mat_index=2)

    obj = create_mesh_object("ElectricalPanelMCC", bm, mats)
    apply_planar_uv_to_material(obj.data, material_index=12, axis="Y")


def build_catwalk_platform(profile: str) -> None:
    """Galvanized industrial access platform (3.20 x 1.35m, deck Z=1.55m) with inclined stair flight."""
    detailed = profile == "technical"
    mats = get_or_create_materials()
    bm = bmesh.new()

    deck_w, deck_d, deck_z = 3.20, 1.35, 1.55
    # 4 vertical structural steel legs + bolted baseplates
    for lx in (-deck_w * 0.5 + 0.12, deck_w * 0.5 - 0.12):
        for ly in (-deck_d * 0.5 + 0.12, deck_d * 0.5 - 0.12):
            add_box(bm, (0.10, 0.10, deck_z), (lx, ly, deck_z * 0.5), mat_index=3)
            add_box(bm, (0.24, 0.24, 0.025), (lx, ly, 0.0125), mat_index=2)
    # Cross bracing on ends
    if detailed:
        for lx in (-deck_w * 0.5 + 0.12, deck_w * 0.5 - 0.12):
            add_box(bm, (0.04, 1.48, 0.04), (lx, 0.0, deck_z * 0.5), (48.0, 0.0, 0.0), mat_index=3)

    # Perimeter C-channel stringers
    add_box(bm, (deck_w, 0.07, 0.16), (0.0, -deck_d * 0.5 + 0.035, deck_z - 0.08), mat_index=2)
    add_box(bm, (deck_w, 0.07, 0.16), (0.0, deck_d * 0.5 - 0.035, deck_z - 0.08), mat_index=2)
    add_box(bm, (0.07, deck_d, 0.16), (-deck_w * 0.5 + 0.035, 0.0, deck_z - 0.08), mat_index=2)
    add_box(bm, (0.07, deck_d, 0.16), (deck_w * 0.5 - 0.035, 0.0, deck_z - 0.08), mat_index=2)

    # Galvanized bar-grating deck surface (slot 9)
    add_box(bm, (deck_w - 0.10, deck_d - 0.10, 0.04), (0.0, 0.0, deck_z - 0.02), mat_index=9)

    # Guardrails around 3 sides + partial front (leaving stair opening on +X end)
    hx = deck_w * 0.5 - 0.04
    hy = deck_d * 0.5 - 0.04
    add_handrail_segment(bm, (-hx, hy, deck_z), (hx, hy, deck_z), 1.08, 1.1, 7, True)
    add_handrail_segment(bm, (-hx, -hy, deck_z), (hx, -hy, deck_z), 1.08, 1.1, 7, True)
    add_handrail_segment(bm, (-hx, -hy, deck_z), (-hx, hy, deck_z), 1.08, 1.1, 7, True)

    # Inclined industrial stair flight descending along +X from (deck_w/2, 0, deck_z) to (deck_w/2 + 1.65, 0, 0)
    stair_run = 1.65
    stair_w = 0.92
    steps = 8
    sx0 = deck_w * 0.5
    # Two inclined stringer beams
    diag_len = math.hypot(stair_run, deck_z)
    slope_deg = math.degrees(math.atan2(deck_z, stair_run))
    for sy in (-stair_w * 0.5, stair_w * 0.5):
        add_box(bm, (diag_len, 0.05, 0.16), (sx0 + stair_run * 0.5, sy, deck_z * 0.5 - 0.05), (0.0, slope_deg, 0.0), mat_index=2)
        # Matching stair handrails
        add_box(bm, (diag_len, 0.036, 0.036), (sx0 + stair_run * 0.5, sy, deck_z * 0.5 + 0.96), (0.0, slope_deg, 0.0), mat_index=7)
        add_box(bm, (diag_len, 0.030, 0.030), (sx0 + stair_run * 0.5, sy, deck_z * 0.5 + 0.50), (0.0, slope_deg, 0.0), mat_index=7)
        for frac in (0.0, 0.5, 1.0):
            px = sx0 + stair_run * frac
            pz = deck_z * (1.0 - frac)
            add_box(bm, (0.038, 0.038, 1.04), (px, sy, pz + 0.50), mat_index=7)

    # Stair grating treads
    for i in range(steps):
        frac = (i + 0.5) / steps
        tx = sx0 + stair_run * frac
        tz = deck_z * (1.0 - frac)
        add_box(bm, (0.24, stair_w - 0.06, 0.035), (tx, 0.0, tz), mat_index=9)

    create_mesh_object("CatwalkPlatformModule", bm, mats)


def build_containment_bund_pad(profile: str) -> None:
    """Reinforced concrete industrial station pad (12.0 x 8.0m) with containment bund curbs, sump grate, and pads."""
    detailed = profile == "technical"
    mats = get_or_create_materials()
    bm = bmesh.new()

    pad_w, pad_d, slab_h = 12.0, 8.0, 0.22
    # Main slab top sits at Z = 0.0 so all equipment sits naturally at Z = 0.0!
    add_box(bm, (pad_w, pad_d, slab_h), (0.0, 0.0, -slab_h * 0.5), mat_index=5, bevel=0.03)

    # Perimeter secondary containment curb walls (leaving front equipment access ramp gap on -Y)
    curb_h = 0.26
    curb_t = 0.24
    # Back (+Y), Left (-X), Right (+X)
    add_box(bm, (pad_w, curb_t, curb_h), (0.0, pad_d * 0.5 - curb_t * 0.5, curb_h * 0.5), mat_index=5, bevel=0.02)
    add_box(bm, (curb_t, pad_d, curb_h), (-pad_w * 0.5 + curb_t * 0.5, 0.0, curb_h * 0.5), mat_index=5, bevel=0.02)
    add_box(bm, (curb_t, pad_d, curb_h), (pad_w * 0.5 - curb_t * 0.5, 0.0, curb_h * 0.5), mat_index=5, bevel=0.02)
    # Front (-Y) left & right curb wings with central 3.0m personnel/service opening + rolled threshold
    add_box(bm, (4.4, curb_t, curb_h), (-3.8, -pad_d * 0.5 + curb_t * 0.5, curb_h * 0.5), mat_index=5, bevel=0.02)
    add_box(bm, (4.4, curb_t, curb_h), (3.8, -pad_d * 0.5 + curb_t * 0.5, curb_h * 0.5), mat_index=5, bevel=0.02)
    # Low speed-bump containment threshold across entrance (amber-striped safety edge)
    add_box(bm, (3.2, 0.34, 0.06), (0.0, -pad_d * 0.5 + 0.17, 0.03), mat_index=7, bevel=0.02)

    # Central recessed galvanized floor sump drain channel (slot 9)
    add_box(bm, (5.4, 0.42, 0.03), (0.0, -1.65, 0.015), mat_index=2)
    add_box(bm, (5.3, 0.34, 0.035), (0.0, -1.65, 0.018), mat_index=9)

    # Subtle concrete expansion joint trim lines
    if detailed:
        for gx in (-3.0, 0.0, 3.0):
            add_box(bm, (0.025, pad_d - 0.6, 0.008), (gx, 0.0, 0.004), mat_index=6)
        add_box(bm, (pad_w - 0.6, 0.025, 0.008), (0.0, 0.0, 0.004), mat_index=6)

    create_mesh_object("ContainmentBundPad", bm, mats)


def build_industrial_signage(profile: str) -> None:
    """Freestanding twin-post industrial identification signboard (1.50 x 0.75m plate)."""
    detailed = profile == "technical"
    mats = get_or_create_materials()
    bm = bmesh.new()

    for px in (-0.62, 0.62):
        add_box(bm, (0.18, 0.18, 0.12), (px, 0.0, 0.06), mat_index=5)
        add_cylinder(bm, 0.032, 0.032, 2.05, 12 if detailed else 8, (px, 0.0, 1.025), mat_index=3)
    # Backing frame
    add_box(bm, (1.54, 0.04, 0.79), (0.0, 0.0, 1.62), mat_index=2, bevel=0.008)
    # Front enamel sign plate (-Y face, slot 10 -> planar UV)
    add_box(bm, (1.48, 0.012, 0.74), (0.0, -0.024, 1.62), mat_index=10)

    obj = create_mesh_object("IndustrialSignageStand", bm, mats)
    apply_planar_uv_to_material(obj.data, material_index=10, axis="Y")


def build_yard_bollard(profile: str) -> None:
    """Industrial steel crash bollard (Ø 0.16m x 1.05m)."""
    detailed = profile == "technical"
    mats = get_or_create_materials()
    bm = bmesh.new()

    segs = 16 if detailed else 10
    add_cylinder(bm, 0.13, 0.13, 0.03, segs, (0.0, 0.0, 0.015), mat_index=2)
    add_cylinder(bm, 0.078, 0.078, 0.96, segs, (0.0, 0.0, 0.51), mat_index=7)
    add_cylinder(bm, 0.080, 0.080, 0.12, segs, (0.0, 0.0, 0.80), mat_index=2)
    add_cylinder(bm, 0.078, 0.052, 0.06, segs, (0.0, 0.0, 1.02), mat_index=7)

    create_mesh_object("YardBollard", bm, mats)


def build_yard_light_pole(profile: str) -> None:
    """Galvanized 5.4m industrial yard floodlight mast with twin angled luminaire hoods."""
    detailed = profile == "technical"
    mats = get_or_create_materials()
    bm = bmesh.new()

    segs = 14 if detailed else 8
    add_box(bm, (0.48, 0.48, 0.30), (0.0, 0.0, 0.15), mat_index=5, bevel=0.02)
    add_box(bm, (0.32, 0.32, 0.03), (0.0, 0.0, 0.315), mat_index=2)
    add_cylinder(bm, 0.085, 0.052, 5.10, segs, (0.0, 0.0, 2.86), mat_index=3)
    # Cross-arm + dual industrial LED hoods aimed -Y
    add_box(bm, (0.92, 0.06, 0.06), (0.0, 0.0, 5.38), mat_index=3)
    for lx in (-0.34, 0.34):
        add_box(bm, (0.28, 0.42, 0.09), (lx, -0.18, 5.34), (-22.0, 0.0, 0.0), mat_index=2, bevel=0.01)
        add_box(bm, (0.22, 0.34, 0.02), (lx, -0.19, 5.29), (-22.0, 0.0, 0.0), mat_index=10)

    create_mesh_object("YardLightPole", bm, mats)


def build_perimeter_fence_3m(profile: str) -> None:
    """Modular 3.0m industrial steel perimeter fence panel (height 2.15m)."""
    detailed = profile == "technical"
    mats = get_or_create_materials()
    bm = bmesh.new()

    # Concrete plinth curb + end posts
    add_box(bm, (3.0, 0.16, 0.18), (0.0, 0.0, 0.09), mat_index=5)
    for px in (-1.50, 0.0, 1.50):
        add_box(bm, (0.07, 0.07, 2.10), (px, 0.0, 1.14), mat_index=3)
    # Horizontal steel rails
    for rz in (0.34, 1.15, 2.08):
        add_box(bm, (3.0, 0.04, 0.045), (0.0, 0.0, rz), mat_index=3)
    # Vertical steel pickets (clean industrial palisade readable at isometric zoom!)
    picket_count = 16 if detailed else 10
    for i in range(1, picket_count):
        px = -1.50 + 3.0 * (i / picket_count)
        add_box(bm, (0.022, 0.022, 1.84), (px, 0.0, 1.24), mat_index=2)

    create_mesh_object("PerimeterFence3m", bm, mats)


def build_scale_figure(profile: str) -> None:
    """Indicative 1.75m human engineering scale silhouette (toggleable reference per ART_BIBLE.md)."""
    mats = get_or_create_materials()
    bm = bmesh.new()

    # Subtle architectural scale mannequin (matte steel-gray + safety hard hat, 1.75m exact)
    add_cylinder(bm, 0.24, 0.24, 0.018, 20, (0.0, 0.0, 0.009), mat_index=2)
    for lx in (-0.085, 0.085):
        add_cylinder(bm, 0.052, 0.062, 0.84, 12, (lx, 0.0, 0.44), mat_index=3)
    add_box(bm, (0.36, 0.18, 0.56), (0.0, 0.0, 1.14), mat_index=11, bevel=0.05)
    add_box(bm, (0.37, 0.19, 0.11), (0.0, 0.0, 1.13), mat_index=7)
    for ax in (-0.23, 0.23):
        add_cylinder(bm, 0.038, 0.046, 0.56, 12, (ax, 0.0, 1.10), mat_index=11)
    add_cylinder(bm, 0.090, 0.090, 0.20, 14, (0.0, 0.0, 1.56), mat_index=11)
    add_dished_head(bm, 0.112, 0.10, 1.64, ring_steps=4, segs=16, mat_index=7)
    add_cylinder(bm, 0.132, 0.132, 0.016, 16, (0.0, -0.02, 1.64), mat_index=7)

    create_mesh_object("ScaleFigure175cm", bm, mats)


ASSET_BUILDERS = [
    ("tank_vertical_20m3", "storage", lambda p: build_tank_vertical(p)),
    ("pump_centrifugal_skid", "rotating_equipment", lambda p: build_pump_centrifugal_skid(p)),
    ("valve_gate_dn150", "valves", lambda p: build_valve_gate(p)),
    ("valve_check_dn150", "valves", lambda p: build_valve_check(p)),
    ("pipe_spool_1m", "piping", lambda p: build_pipe_spool(1.0, p)),
    ("pipe_spool_2m", "piping", lambda p: build_pipe_spool(2.0, p)),
    ("pipe_elbow_90_dn150", "piping", lambda p: build_pipe_elbow_90(p)),
    ("pipe_tee_dn150", "piping", lambda p: build_pipe_tee(p)),
    ("pipe_support_saddle", "supports", lambda p: build_pipe_support_saddle(p)),
    ("instrument_pressure_gauge", "instrumentation", lambda p: build_instrument_gauge(p)),
    ("electrical_panel_mcc", "electrical", lambda p: build_electrical_panel_mcc(p)),
    ("catwalk_platform_module", "structures", lambda p: build_catwalk_platform(p)),
    ("containment_bund_pad", "civil", lambda p: build_containment_bund_pad(p)),
    ("industrial_signage_stand", "signage", lambda p: build_industrial_signage(p)),
    ("yard_bollard", "environment", lambda p: build_yard_bollard(p)),
    ("yard_light_pole", "environment", lambda p: build_yard_light_pole(p)),
    ("perimeter_fence_3m", "environment", lambda p: build_perimeter_fence_3m(p)),
    ("scale_figure_175cm", "reference", lambda p: build_scale_figure(p)),
]


def parse_args() -> argparse.Namespace:
    argv = sys.argv[sys.argv.index("--") + 1 :] if "--" in sys.argv else []
    parser = argparse.ArgumentParser()
    parser.add_argument("--profiles", nargs="+", default=["technical", "diorama"], choices=["technical", "diorama"])
    return parser.parse_args(argv)


def main() -> int:
    args = parse_args()
    repo_root = SCRIPT_DIR.parents[1]
    glb_root = repo_root / "src" / "IndustrialEmpire.Game" / "assets" / "models" / "pilot_station"
    blend_root = repo_root / "art-source" / "blender" / "pilot_station"
    manifest_path = SCRIPT_DIR / "generated_meshes_manifest.json"

    blender_ver = ".".join(str(x) for x in bpy.app.version)
    generated_at = dt.datetime.now(dt.timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ")
    manifest: list[dict] = []

    for profile in args.profiles:
        out_glb_dir = glb_root / profile
        out_blend_dir = blend_root / profile
        out_glb_dir.mkdir(parents=True, exist_ok=True)
        out_blend_dir.mkdir(parents=True, exist_ok=True)

        for asset_name, family, builder in ASSET_BUILDERS:
            reset_scene()
            builder(profile)

            glb_path = out_glb_dir / f"{asset_name}.glb"
            # Preserve editable .blend source for the primary technical profile (avoid duplicating 36 large .blend files)
            blend_path = (out_blend_dir / f"{asset_name}.blend") if profile == "technical" else None
            stats = export_glb_and_blend(str(glb_path), str(blend_path) if blend_path else None)
            sha256 = hashlib.sha256(glb_path.read_bytes()).hexdigest()

            manifest.append(
                {
                    "asset_id": f"mesh.proc.{profile}.{asset_name}",
                    "name": asset_name,
                    "family": family,
                    "profile": profile,
                    "runtime_path": glb_path.relative_to(repo_root).as_posix(),
                    "source_blend": blend_path.relative_to(repo_root).as_posix() if blend_path else "",
                    "script": "art-source/procedural/build_station_kit.py",
                    "tool_version": f"Blender {blender_ver} LTS",
                    "generated_at": generated_at,
                    "sha256": sha256,
                    "size_bytes": glb_path.stat().st_size,
                    "vertices": stats["vertices"],
                    "triangles": stats["triangles"],
                    "objects": stats["objects"],
                    "materials": stats["materials"],
                }
            )
            print(
                f"[{profile:9s}] {asset_name:26s} tris={stats['triangles']:5d} verts={stats['vertices']:5d} "
                f"size={glb_path.stat().st_size // 1024:3d}KB"
            )

    manifest_path.write_text(json.dumps(manifest, indent=2), encoding="utf-8")
    print(f"BLENDER_KIT_STATUS=PASS ({len(manifest)} GLBs generated -> {manifest_path.relative_to(repo_root).as_posix()})")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
