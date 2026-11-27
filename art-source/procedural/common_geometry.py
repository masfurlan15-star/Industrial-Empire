"""Reusable parameterized industrial geometry helpers for Blender 4.5+ Python procedural generation.

Conventions:
- Units: SI meters (1.0 Blender unit = 1.0 m).
- Coordinate system: Blender Z-up; glTF 2.0 export converts cleanly to Godot Y-up (+Y up, -Z forward).
- Every helper assigns explicit material slot indices so Godot Proposal A and Proposal B can share
  the same modular mesh families while swapping calibrated PBR materials cleanly.
"""

from __future__ import annotations

import math
from typing import Sequence

import bmesh
import bpy
from mathutils import Euler, Matrix, Vector

# Canonical material slot table shared across all M1 procedural meshes
MATERIAL_SLOTS = [
    ("mat_painted_steel_primary", (0.20, 0.34, 0.43, 1.0), 0.12, 0.56),   # 0: Industrial steel blue
    ("mat_painted_steel_secondary", (0.37, 0.47, 0.40, 1.0), 0.10, 0.58), # 1: Muted utility green/slate
    ("mat_steel_structural", (0.22, 0.25, 0.27, 1.0), 0.72, 0.52),        # 2: Dark structural carbon steel
    ("mat_steel_galvanized", (0.56, 0.59, 0.60, 1.0), 0.80, 0.44),        # 3: Galvanized steel
    ("mat_stainless_steel", (0.72, 0.75, 0.77, 1.0), 0.90, 0.32),         # 4: Brushed stainless steel
    ("mat_concrete", (0.68, 0.67, 0.63, 1.0), 0.00, 0.88),                # 5: Poured industrial concrete
    ("mat_rubber_gasket", (0.11, 0.12, 0.13, 1.0), 0.00, 0.82),           # 6: Industrial EPDM rubber
    ("mat_safety_accent", (0.73, 0.57, 0.28, 1.0), 0.08, 0.48),           # 7: Muted industrial amber/ochre
    ("mat_glass_gauge", (0.76, 0.84, 0.86, 1.0), 0.05, 0.12),             # 8: Instrument glass
    ("mat_grating_deck", (0.48, 0.51, 0.53, 1.0), 0.78, 0.48),            # 9: Catwalk bar grating
    ("mat_sign_face", (0.86, 0.86, 0.82, 1.0), 0.04, 0.42),               # 10: Enamel signage / dial face
    ("mat_panel_enclosure", (0.63, 0.65, 0.64, 1.0), 0.12, 0.52),         # 11: NEMA light-gray painted steel
    ("mat_hmi_screen", (0.14, 0.18, 0.21, 1.0), 0.05, 0.30),              # 12: MCC HMI bezel screen
    ("mat_valve_accent", (0.56, 0.37, 0.28, 1.0), 0.08, 0.50),            # 13: Terracotta valve/pipe accent
]


def reset_scene() -> None:
    bpy.ops.wm.read_factory_settings(use_empty=True)


def get_or_create_materials() -> list[bpy.types.Material]:
    mats: list[bpy.types.Material] = []
    for name, color, metallic, roughness in MATERIAL_SLOTS:
        mat = bpy.data.materials.get(name)
        if mat is None:
            mat = bpy.data.materials.new(name=name)
            mat.use_nodes = True
            bsdf = mat.node_tree.nodes.get("Principled BSDF")
            if bsdf is not None:
                bsdf.inputs["Base Color"].default_value = color
                bsdf.inputs["Metallic"].default_value = metallic
                bsdf.inputs["Roughness"].default_value = roughness
        mats.append(mat)
    return mats


def create_mesh_object(name: str, bm: bmesh.types.BMesh, materials: Sequence[bpy.types.Material]) -> bpy.types.Object:
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()

    for mat in materials:
        mesh.materials.append(mat)

    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    apply_box_uv(mesh, scale=1.0)
    set_smooth_shading_by_angle(mesh, angle_deg=38.0)
    return obj


def set_smooth_shading_by_angle(mesh: bpy.types.Mesh, angle_deg: float = 38.0) -> None:
    # Blender 4.x clean smooth shading with sharp-edge split via edge split or face smoothing
    for poly in mesh.polygons:
        poly.use_smooth = True
    bm = bmesh.new()
    bm.from_mesh(mesh)
    threshold = math.radians(angle_deg)
    sharp_edges = [e for e in bm.edges if len(e.link_faces) == 2 and e.calc_face_angle(0.0) > threshold]
    if sharp_edges:
        bmesh.ops.split_edges(bm, edges=sharp_edges)
    bm.to_mesh(mesh)
    bm.free()
    mesh.update()


def apply_box_uv(mesh: bpy.types.Mesh, scale: float = 1.0) -> None:
    uv_layer = mesh.uv_layers.new(name="UVMap")
    verts = mesh.vertices
    for poly in mesh.polygons:
        n = poly.normal
        ax, ay, az = abs(n.x), abs(n.y), abs(n.z)
        for loop_idx in poly.loop_indices:
            v = verts[mesh.loops[loop_idx].vertex_index].co
            if az >= ax and az >= ay:
                u, w = v.x * scale, v.y * scale
            elif ax >= ay and ax >= az:
                u, w = v.y * scale, v.z * scale
            else:
                u, w = v.x * scale, v.z * scale
            uv_layer.data[loop_idx].uv = (u, w)


def apply_planar_uv_to_material(mesh: bpy.types.Mesh, material_index: int, axis: str = "Y") -> None:
    """Maps faces of a specific material slot to [0, 1] x [0, 1] for crisp signage/gauge/HMI textures."""
    if not mesh.uv_layers:
        mesh.uv_layers.new(name="UVMap")
    uv_layer = mesh.uv_layers.active
    verts = mesh.vertices

    coords: list[tuple[float, float]] = []
    target_polys = [p for p in mesh.polygons if p.material_index == material_index]
    if not target_polys:
        return

    for poly in target_polys:
        for loop_idx in poly.loop_indices:
            co = verts[mesh.loops[loop_idx].vertex_index].co
            if axis == "X":
                coords.append((co.y, co.z))
            elif axis == "Y":
                coords.append((co.x, co.z))
            else:
                coords.append((co.x, co.y))

    min_u = min(c[0] for c in coords)
    max_u = max(c[0] for c in coords)
    min_v = min(c[1] for c in coords)
    max_v = max(c[1] for c in coords)
    du = max(1e-6, max_u - min_u)
    dv = max(1e-6, max_v - min_v)

    for poly in target_polys:
        for loop_idx in poly.loop_indices:
            co = verts[mesh.loops[loop_idx].vertex_index].co
            if axis == "X":
                pu, pv = co.y, co.z
            elif axis == "Y":
                pu, pv = co.x, co.z
            else:
                pu, pv = co.x, co.y
            uv_layer.data[loop_idx].uv = ((pu - min_u) / du, (pv - min_v) / dv)


def _tag_faces(faces: Sequence[bmesh.types.BMFace], mat_index: int) -> None:
    for f in faces:
        f.material_index = mat_index


def add_box(
    bm: bmesh.types.BMesh,
    size: tuple[float, float, float],
    center: tuple[float, float, float] = (0.0, 0.0, 0.0),
    rot_deg: tuple[float, float, float] = (0.0, 0.0, 0.0),
    mat_index: int = 0,
    bevel: float = 0.0,
) -> list[bmesh.types.BMFace]:
    mat = (
        Matrix.Translation(Vector(center))
        @ Euler(tuple(math.radians(a) for a in rot_deg), "XYZ").to_matrix().to_4x4()
        @ Matrix.Diagonal((size[0], size[1], size[2], 1.0))
    )
    res = bmesh.ops.create_cube(bm, size=1.0, matrix=mat)
    verts = res["verts"]
    faces = list({f for v in verts for f in v.link_faces})
    _tag_faces(faces, mat_index)
    if bevel > 0.0:
        edges = list({e for v in verts for e in v.link_edges})
        bres = bmesh.ops.bevel(bm, geom=edges, offset=bevel, segments=1, affect="EDGES", clamp_overlap=True)
        extra_faces = [g for g in bres.get("faces", []) if isinstance(g, bmesh.types.BMFace)]
        _tag_faces(extra_faces, mat_index)
        faces.extend(extra_faces)
    return faces


def add_cylinder(
    bm: bmesh.types.BMesh,
    radius1: float,
    radius2: float,
    depth: float,
    segments: int = 24,
    center: tuple[float, float, float] = (0.0, 0.0, 0.0),
    rot_deg: tuple[float, float, float] = (0.0, 0.0, 0.0),
    mat_index: int = 0,
    cap_ends: bool = True,
) -> list[bmesh.types.BMFace]:
    mat = (
        Matrix.Translation(Vector(center))
        @ Euler(tuple(math.radians(a) for a in rot_deg), "XYZ").to_matrix().to_4x4()
    )
    res = bmesh.ops.create_cone(
        bm,
        cap_ends=cap_ends,
        cap_tris=False,
        segments=segments,
        radius1=radius1,
        radius2=radius2,
        depth=depth,
        matrix=mat,
    )
    verts = res["verts"]
    faces = list({f for v in verts for f in v.link_faces})
    _tag_faces(faces, mat_index)
    return faces


def add_flange(
    bm: bmesh.types.BMesh,
    center: tuple[float, float, float],
    axis: str = "X",
    pipe_radius: float = 0.084,
    flange_radius: float = 0.142,
    thickness: float = 0.024,
    bolt_count: int = 8,
    flange_mat: int = 2,
    bolt_mat: int = 4,
    gasket_mat: int = 6,
    detailed: bool = True,
) -> None:
    """Adds an ANSI/DIN-style bolted steel flange with raised gasket ring and hex bolts."""
    rot = {"X": (0.0, 90.0, 0.0), "Y": (90.0, 0.0, 0.0), "Z": (0.0, 0.0, 0.0)}[axis]
    segs = 20 if detailed else 12

    add_cylinder(bm, flange_radius, flange_radius, thickness, segs, center, rot, flange_mat)
    # Raised gasket face
    add_cylinder(bm, pipe_radius + 0.022, pipe_radius + 0.022, thickness + 0.005, segs, center, rot, gasket_mat)
    # Weld neck collar
    add_cylinder(bm, pipe_radius + 0.015, pipe_radius + 0.015, thickness + 0.020, segs, center, rot, flange_mat)

    if detailed and bolt_count > 0:
        bolt_circle_r = (pipe_radius + flange_radius) * 0.54
        cx, cy, cz = center
        for i in range(bolt_count):
            ang = (2.0 * math.pi * i) / bolt_count
            u = math.cos(ang) * bolt_circle_r
            v = math.sin(ang) * bolt_circle_r
            if axis == "X":
                pos = (cx, cy + u, cz + v)
            elif axis == "Y":
                pos = (cx + u, cy, cz + v)
            else:
                pos = (cx + u, cy + v, cz)
            add_cylinder(bm, 0.011, 0.011, thickness + 0.022, 6, pos, rot, bolt_mat)


def add_swept_elbow(
    bm: bmesh.types.BMesh,
    pipe_radius: float,
    bend_radius: float,
    arc_steps: int = 12,
    ring_segs: int = 18,
    mat_index: int = 0,
) -> None:
    """Creates a smooth 90-degree elbow from (0, 0, 0) pointing +X to (bend_radius, 0, bend_radius) pointing +Z."""
    rings: list[list[bmesh.types.BMVert]] = []
    for s in range(arc_steps + 1):
        theta = (math.pi * 0.5) * (s / arc_steps)
        # Arc center at (0, 0, bend_radius), start at (0, 0, 0) with tangent +X, end at (bend_radius, 0, bend_radius) with tangent +Z
        center = Vector((math.sin(theta) * bend_radius, 0.0, bend_radius - math.cos(theta) * bend_radius))
        radial = Vector((math.sin(theta), 0.0, -math.cos(theta)))
        binormal = Vector((0.0, 1.0, 0.0))
        ring = []
        for k in range(ring_segs):
            phi = (2.0 * math.pi * k) / ring_segs
            pt = center + (radial * math.cos(phi) + binormal * math.sin(phi)) * pipe_radius
            ring.append(bm.verts.new(pt))
        rings.append(ring)

    for s in range(arc_steps):
        r0 = rings[s]
        r1 = rings[s + 1]
        for k in range(ring_segs):
            kn = (k + 1) % ring_segs
            f = bm.faces.new((r0[k], r0[kn], r1[kn], r1[k]))
            f.material_index = mat_index


def add_dished_head(
    bm: bmesh.types.BMesh,
    radius: float,
    dome_height: float,
    z_base: float,
    ring_steps: int = 8,
    segs: int = 32,
    mat_index: int = 0,
) -> None:
    """Elliptical dished industrial tank head."""
    rings: list[list[bmesh.types.BMVert]] = []
    for r_idx in range(ring_steps):
        t = r_idx / ring_steps
        ang = t * (math.pi * 0.5)
        rr = radius * math.cos(ang)
        zz = z_base + dome_height * math.sin(ang)
        ring = []
        for s in range(segs):
            phi = (2.0 * math.pi * s) / segs
            ring.append(bm.verts.new(Vector((math.cos(phi) * rr, math.sin(phi) * rr, zz))))
        rings.append(ring)

    apex = bm.verts.new(Vector((0.0, 0.0, z_base + dome_height)))
    for r_idx in range(ring_steps - 1):
        r0, r1 = rings[r_idx], rings[r_idx + 1]
        for s in range(segs):
            sn = (s + 1) % segs
            f = bm.faces.new((r0[s], r0[sn], r1[sn], r1[s]))
            f.material_index = mat_index
    top_ring = rings[-1]
    for s in range(segs):
        sn = (s + 1) % segs
        f = bm.faces.new((top_ring[s], top_ring[sn], apex))
        f.material_index = mat_index


def add_handrail_segment(
    bm: bmesh.types.BMesh,
    p0: tuple[float, float, float],
    p1: tuple[float, float, float],
    height: float = 1.08,
    post_spacing: float = 1.15,
    mat_index: int = 7,
    include_kickplate: bool = True,
) -> None:
    v0 = Vector(p0)
    v1 = Vector(p1)
    delta = v1 - v0
    length = delta.length
    if length < 1e-4:
        return
    yaw = math.degrees(math.atan2(delta.y, delta.x))
    mid = (v0 + v1) * 0.5

    # Top rail and mid rail
    for rz in (height, height * 0.52):
        add_box(bm, (length, 0.036, 0.036), (mid.x, mid.y, mid.z + rz), (0.0, 0.0, yaw), mat_index)
    if include_kickplate:
        add_box(bm, (length, 0.016, 0.11), (mid.x, mid.y, mid.z + 0.055), (0.0, 0.0, yaw), mat_index)

    post_count = max(2, int(math.ceil(length / post_spacing)) + 1)
    for i in range(post_count):
        t = i / (post_count - 1)
        pt = v0.lerp(v1, t)
        add_box(bm, (0.038, 0.038, height), (pt.x, pt.y, pt.z + height * 0.5), (0.0, 0.0, yaw), mat_index)


def export_glb_and_blend(glb_path: str, blend_path: str | None = None) -> dict:
    """Exports all objects in current scene to GLB (Y-up) and optionally preserves editable .blend source."""
    if blend_path:
        bpy.ops.wm.save_as_mainfile(filepath=blend_path)

    tri_count = 0
    vert_count = 0
    mesh_names = []
    mat_names = set()
    for obj in bpy.data.objects:
        if obj.type == "MESH":
            mesh_names.append(obj.name)
            mesh = obj.data
            vert_count += len(mesh.vertices)
            for poly in mesh.polygons:
                tri_count += max(1, len(poly.vertices) - 2)
            for m in mesh.materials:
                if m is not None:
                    mat_names.add(m.name)

    bpy.ops.export_scene.gltf(
        filepath=glb_path,
        export_format="GLB",
        export_yup=True,
        export_apply=True,
        export_texcoords=True,
        export_normals=True,
        export_materials="EXPORT",
    )

    return {
        "objects": mesh_names,
        "vertices": vert_count,
        "triangles": tri_count,
        "materials": sorted(mat_names),
    }
