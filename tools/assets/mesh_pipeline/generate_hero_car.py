#!/usr/bin/env python3
"""Procedural hero-car mesh generator for 3Fareet (original design, no brands).

Pure Python + NumPy only. No Blender, no trimesh, no pip installs required.
Deterministic: same arguments -> byte-identical OBJ/MTL/GLB/manifest.

Design: an original sculpted sports coupe built as a loft of shaped
cross-sections (superellipse rings with tumblehome, fender haunches, a
character-line crease and recessed wheel-arch wells), plus a separate glass
canopy loft, carbon aero (splitter / skirts / diffuser / rear wing), front
and rear light bars, mirrors, and four separate wheel assemblies
(tire lathe + rim lip + twin spokes + hub + brake disc).

Axes / units (matches docs/ASSET_PIPELINE.md and the existing kit):
    meters, +Y up, +Z forward (nose at +Z), +X to the car's right.
    Pivot: ground centre. Overall approx 4.65 long x 1.96 wide (2.01 incl. mirrors) x 1.31 high.
    Wheel axles: z = +1.45 (front) / -1.45 (rear), x = +/-0.82, y = radius.

Outputs (into --out):
    hero_car.obj / hero_car.mtl   whole car, one group per part, wheels placed
    hero_car.glb                  glTF 2.0 binary, one node per part;
                                  wheel nodes sit at their axle pivots so
                                  they can steer/spin in Unity (via glTFast)
    parts/<Part>.obj (+ .mtl)     each part alone; wheels in LOCAL space with
                                  origin at the axle centre, axle along +X,
                                  outboard face toward +X (rotate Y by 180
                                  degrees for the left side)
    manifest.json                 counts, bounds, validation, sha256

UVs: cylindrical (angle, length) on lofts/lathes; box-projected per face on
box/spoke parts. All UVs are in [0, 1]. Normals: area-weighted smooth vertex
normals on lofts/lathes, flat normals on hard-edged parts (duplicated verts).

Usage:
    python3 generate_hero_car.py --out /tmp/hero_car --quality high
    python3 generate_hero_car.py --out out --quality mid --paint 0.75 0.08 0.05
"""
from __future__ import annotations

import argparse
import hashlib
import json
import math
import struct
import sys
from pathlib import Path

import numpy as np

VERSION = "1.0.0"

# ---------------------------------------------------------------- materials
# name -> dict(base RGB, metallic, roughness, emissive RGB, alpha)
def materials(paint):
    return {
        "M_Vehicle_Paint":  dict(base=paint,            metallic=0.85, rough=0.32, emissive=(0, 0, 0),          alpha=1.0),
        "M_Vehicle_Glass":  dict(base=(0.04, 0.07, 0.10), metallic=0.10, rough=0.08, emissive=(0, 0, 0),        alpha=0.55),
        "M_Vehicle_Carbon": dict(base=(0.05, 0.05, 0.06), metallic=0.40, rough=0.45, emissive=(0, 0, 0),        alpha=1.0),
        "M_Vehicle_Trim":   dict(base=(0.10, 0.10, 0.11), metallic=0.20, rough=0.70, emissive=(0, 0, 0),        alpha=1.0),
        "M_Vehicle_Tire":   dict(base=(0.03, 0.03, 0.03), metallic=0.00, rough=0.95, emissive=(0, 0, 0),        alpha=1.0),
        "M_Vehicle_Rim":    dict(base=(0.55, 0.57, 0.60), metallic=0.95, rough=0.28, emissive=(0, 0, 0),        alpha=1.0),
        "M_Vehicle_Brake":  dict(base=(0.16, 0.16, 0.17), metallic=0.90, rough=0.40, emissive=(0, 0, 0),        alpha=1.0),
        "M_Vehicle_Accent": dict(base=(0.85, 0.45, 0.08), metallic=0.60, rough=0.35, emissive=(0.20, 0.09, 0.01), alpha=1.0),
        "M_Vehicle_LightFront": dict(base=(0.85, 0.90, 0.95), metallic=0.0, rough=0.20, emissive=(0.75, 0.85, 0.95), alpha=1.0),
        "M_Vehicle_LightRear":  dict(base=(0.55, 0.04, 0.04), metallic=0.0, rough=0.20, emissive=(0.85, 0.05, 0.05), alpha=1.0),
    }

QUALITY = {  # rings along body, points around a ring, wheel lathe segments
    "high": dict(rings=110, around=72, wheel_seg=72, canopy_rings=56),
    "mid":  dict(rings=56,  around=40, wheel_seg=40, canopy_rings=32),
    "low":  dict(rings=28,  around=22, wheel_seg=20, canopy_rings=16),
}

WHEEL_Z = 1.45          # |z| of both axles
WHEEL_X = 0.82          # |x| of wheel centres
WHEEL_R_FRONT = 0.355
WHEEL_R_REAR = 0.375
WHEEL_W = 0.27          # tire width


# ---------------------------------------------------------------- mesh core
class Part:
    """One named part: shared verts/uvs, faces grouped by material."""

    def __init__(self, name):
        self.name = name
        self.pos = []          # list of (x, y, z)
        self.uv = []           # list of (u, v), same length as pos
        self.faces = {}        # material -> list of (i, j, k) 0-based
        self.translation = (0.0, 0.0, 0.0)   # GLB node placement
        self.rot_y_deg = 0.0

    def add_verts(self, pos, uv):
        base = len(self.pos)
        self.pos.extend(map(tuple, np.asarray(pos, dtype=float)))
        self.uv.extend(map(tuple, np.asarray(uv, dtype=float)))
        return base

    def add_faces(self, material, tris):
        self.faces.setdefault(material, []).extend(
            tuple(int(i) for i in t) for t in tris)

    def merge(self, other: "Part"):
        base = self.add_verts(other.pos, other.uv)
        for mat, tris in other.faces.items():
            self.add_faces(mat, [(a + base, b + base, c + base) for a, b, c in tris])

    # -- final arrays -------------------------------------------------------
    def arrays(self):
        pos = np.asarray(self.pos, dtype=np.float64).reshape(-1, 3)
        uv = np.asarray(self.uv, dtype=np.float64).reshape(-1, 2)
        return pos, uv

    def all_tris(self):
        out = []
        for mat in sorted(self.faces):
            out.extend(self.faces[mat])
        return np.asarray(out, dtype=np.int64).reshape(-1, 3)

    def normals(self):
        pos, _ = self.arrays()
        tris = self.all_tris()
        n = np.zeros_like(pos)
        if len(tris):
            a, b, c = pos[tris[:, 0]], pos[tris[:, 1]], pos[tris[:, 2]]
            fn = np.cross(b - a, c - a)          # area-weighted
            for k in range(3):
                np.add.at(n, tris[:, k], fn)
        ln = np.linalg.norm(n, axis=1)
        ln[ln == 0] = 1.0
        return n / ln[:, None]


def smoothstep(a, b, x):
    t = np.clip((x - a) / (b - a), 0.0, 1.0)
    return t * t * (3 - 2 * t)


def catmull_rom(stations, zs):
    """Interpolate station rows (each row: z, then values) at sample z's."""
    st = np.asarray(stations, dtype=float)
    out = np.empty((len(zs), st.shape[1] - 1))
    for i, z in enumerate(zs):
        j = int(np.searchsorted(st[:, 0], z)) - 1
        j = min(max(j, 0), len(st) - 2)
        p0, p1, p2, p3 = (st[max(j - 1, 0), 1:], st[j, 1:],
                          st[j + 1, 1:], st[min(j + 2, len(st) - 1), 1:])
        t = (z - st[j, 0]) / max(st[j + 1, 0] - st[j, 0], 1e-9)
        t = min(max(t, 0.0), 1.0)
        out[i] = 0.5 * ((2 * p1) + (-p0 + p2) * t +
                        (2 * p0 - 5 * p1 + 4 * p2 - p3) * t * t +
                        (-p0 + 3 * p1 - 3 * p2 + p3) * t * t * t)
    return out


# ---------------------------------------------------------------- lofting
def loft(name, material, stations, rings, around, shape, deform=None,
         cap_front=True, cap_rear=True):
    """Loft shaped cross-sections. stations rows: (z, half_width, y_bot, y_top).

    shape(theta, yn) -> (x_factor, y_factor) mapping the unit ring, where
    theta goes 0..2pi (0 = +X side, pi/2 = top) and yn in [-1, 1] is the
    normalised height. The ring is closed with a duplicated seam column so
    cylindrical UVs wrap cleanly.
    """
    zs = np.linspace(stations[0][0], stations[-1][0], rings)
    vals = catmull_rom(stations, zs)
    theta = np.linspace(0, 2 * np.pi, around + 1)
    part = Part(name)
    grid = np.empty((rings, around + 1, 3))
    for i in range(rings):
        z, w, yb, yt = zs[i], *vals[i]
        yc, hh = 0.5 * (yb + yt), 0.5 * (yt - yb)
        xf, yf = shape(theta)
        grid[i, :, 0] = w * xf
        grid[i, :, 1] = yc + hh * yf
        grid[i, :, 2] = z
    if deform is not None:
        grid = deform(grid)
    u = np.tile(theta / (2 * np.pi), rings)
    v = np.repeat((zs - zs[0]) / (zs[-1] - zs[0]), around + 1)
    part.add_verts(grid.reshape(-1, 3), np.stack([u, v], axis=1))
    tris = []
    for i in range(rings - 1):
        for j in range(around):
            a = i * (around + 1) + j
            b, c, d = a + around + 1, a + 1, a + around + 2
            tris += [(a, b, c), (c, b, d)]
    # end caps: fans to a centre point pushed slightly outward
    for ring_i, sign, enabled in ((0, -1, cap_rear), (rings - 1, 1, cap_front)):
        if not enabled:
            continue
        ring = grid[ring_i, :-1]
        centre = ring.mean(axis=0) + np.array([0, 0, 0.02 * sign])
        ci = part.add_verts([centre], [(0.5, 0.0 if sign < 0 else 1.0)])
        base = ring_i * (around + 1)
        for j in range(around):
            a, b = base + j, base + j + 1
            tris.append((ci, a, b) if sign < 0 else (ci, b, a))
    part.add_faces(material, tris)
    return part


def body_shape(theta):
    """Flattened superellipse with tumblehome: narrow top, tucked bottom."""
    c, s = np.cos(theta), np.sin(theta)
    xf = np.sign(c) * np.abs(c) ** 0.62          # flatter sides
    yf = np.sign(s) * np.abs(s) ** 0.78          # flatter top/bottom
    # tumblehome: pull the upper flanks in, tuck the lower flanks under
    xf = xf * (1.0 - 0.30 * smoothstep(0.15, 1.0, s) ** 1.5
               - 0.18 * smoothstep(0.2, 1.0, -s))
    # character-line crease: slight outward pinch at belt height
    xf = xf * (1.0 + 0.035 * np.exp(-((s - 0.35) / 0.16) ** 2) * np.abs(c))
    return xf, yf


def canopy_shape(theta):
    c, s = np.cos(theta), np.sin(theta)
    xf = np.sign(c) * np.abs(c) ** 0.85
    yf = np.sign(s) * np.abs(s) ** 0.90
    xf = xf * (1.0 - 0.22 * smoothstep(0.0, 1.0, s))   # dome narrows upward
    return xf, yf


def body_deform(grid):
    """Fender haunches, hood centre dip, and recessed wheel-arch wells."""
    x, y, z = grid[:, :, 0], grid[:, :, 1], grid[:, :, 2]
    # rear haunch + front fender swell (side surface only)
    side = smoothstep(0.45, 0.85, np.abs(x))
    x = x * (1.0 + side * (0.045 * np.exp(-((z + WHEEL_Z) / 0.55) ** 2)
                           + 0.030 * np.exp(-((z - WHEEL_Z) / 0.50) ** 2)))
    # gentle hood valley between raised front fenders
    hood = (smoothstep(0.75, 1.15, z) * (1 - smoothstep(1.9, 2.25, z))
            * np.exp(-(x / 0.34) ** 2) * smoothstep(0.72, 0.86, y))
    y = y - 0.028 * hood
    # wheel-arch wells: push side surface inboard inside the arch circle so
    # the tire sits in a dark recess instead of intersecting the flank.
    for wz, wr in ((WHEEL_Z, WHEEL_R_FRONT), (-WHEEL_Z, WHEEL_R_REAR)):
        d = np.sqrt((z - wz) ** 2 + (y - wr) ** 2)
        arch_r = wr + 0.085
        inside = 1.0 - smoothstep(arch_r - 0.10, arch_r + 0.02, d)
        flank = smoothstep(0.55, 0.80, np.abs(x))
        target = np.sign(x) * 0.60
        x = x + (target - x) * inside * flank
    grid[:, :, 0], grid[:, :, 1] = x, y
    return grid


# ---------------------------------------------------------------- primitives
def box(part, material, centre, size, rot=(0, 0, 0), taper_top=1.0):
    """Hard-edged box (flat normals via duplicated verts), euler rot in rad."""
    hx, hy, hz = (s / 2 for s in size)
    corners = []
    for zz in (-hz, hz):
        for yy in (-hy, hy):
            for xx in (-hx, hx):
                k = taper_top if yy > 0 else 1.0
                corners.append((xx * k, yy, zz * k))
    corners = np.asarray(corners, dtype=float)
    rx, ry, rz = rot
    for ang, ax in ((rx, 0), (ry, 1), (rz, 2)):
        if not ang:
            continue
        co, si = math.cos(ang), math.sin(ang)
        m = np.eye(3)
        i, j = (ax + 1) % 3, (ax + 2) % 3
        m[i, i], m[j, j], m[i, j], m[j, i] = co, co, -si, si
        corners = corners @ m.T
    corners += np.asarray(centre)
    faces = [(4, 5, 7, 6), (1, 0, 2, 3), (5, 1, 3, 7),
             (0, 4, 6, 2), (6, 7, 3, 2), (0, 1, 5, 4)]
    for f in faces:
        pts = corners[list(f)]
        # box-projected UVs from the face's dominant plane, scaled to metres/2
        n = np.cross(pts[1] - pts[0], pts[2] - pts[0])
        drop = int(np.argmax(np.abs(n)))
        axes = [a for a in range(3) if a != drop]
        uv = pts[:, axes] * 0.5
        uv = uv - uv.min(axis=0)
        base = part.add_verts(pts, uv)
        part.add_faces(material, [(base, base + 1, base + 2),
                                  (base, base + 2, base + 3)])


def lathe_x(part, material, profile, seg, centre=(0, 0, 0)):
    """Revolve a profile of (radius, x_offset) around the X axis."""
    prof = np.asarray(profile, dtype=float)
    ang = np.linspace(0, 2 * np.pi, seg + 1)
    grid = np.empty((len(prof), seg + 1, 3))
    for i, (r, xo) in enumerate(prof):
        grid[i, :, 0] = centre[0] + xo
        grid[i, :, 1] = centre[1] + r * np.cos(ang)
        grid[i, :, 2] = centre[2] + r * np.sin(ang)
    u = np.tile(ang / (2 * np.pi), len(prof))
    v = np.repeat(np.linspace(0, 1, len(prof)), seg + 1)
    base = part.add_verts(grid.reshape(-1, 3), np.stack([u, v], axis=1))
    tris = []
    for i in range(len(prof) - 1):
        for j in range(seg):
            a = base + i * (seg + 1) + j
            b, c, d = a + seg + 1, a + 1, a + seg + 2
            tris += [(a, c, b), (c, d, b)]
    part.add_faces(material, tris)


def arch_lip(part, material, wz, wr, side, seg):
    """Torus-segment fender lip around a wheel arch (upper ~200 degrees)."""
    arch_r, tube = wr + 0.085, 0.028
    angs = np.linspace(-0.18 * np.pi, 1.18 * np.pi, seg)
    ring = np.linspace(0, 2 * np.pi, 9)
    grid = np.empty((len(angs), len(ring), 3))
    for i, a in enumerate(angs):     # a measured from +Z toward +Y
        cy, cz = wr + arch_r * math.sin(a), wz + arch_r * math.cos(a)
        for j, t in enumerate(ring):
            grid[i, j] = (side * (0.90 + tube * math.cos(t)),
                          cy + tube * math.sin(t) * math.sin(a),
                          cz + tube * math.sin(t) * math.cos(a))
    u = np.tile(ring / (2 * np.pi), len(angs))
    v = np.repeat(np.linspace(0, 1, len(angs)), len(ring))
    base = part.add_verts(grid.reshape(-1, 3), np.stack([u, v], axis=1))
    tris = []
    for i in range(len(angs) - 1):
        for j in range(len(ring) - 1):
            a = base + i * len(ring) + j
            b, c, d = a + len(ring), a + 1, a + len(ring) + 1
            tris += [(a, b, c), (c, b, d)]
    part.add_faces(material, tris)


def light_bar(part, material, z, y, half_w, curve, seg, height=0.055):
    """Curved full-width light strip following the nose/tail curvature."""
    xs = np.linspace(-half_w, half_w, seg + 1)
    grid = np.empty((seg + 1, 4, 3))   # front-top, front-bot, back-bot, back-top
    for i, x in enumerate(xs):
        zz = z - curve * (x / half_w) ** 2 * np.sign(z)
        grid[i] = [(x, y + height / 2, zz), (x, y - height / 2, zz),
                   (x, y - height / 2, zz - 0.05 * np.sign(z)),
                   (x, y + height / 2, zz - 0.05 * np.sign(z))]
    base = part.add_verts(grid.reshape(-1, 3),
                          [( (i // 4) / seg, (i % 4) / 3) for i in range((seg + 1) * 4)])
    tris = []
    for i in range(seg):
        for j in range(4):
            a = base + i * 4 + j
            b = base + i * 4 + (j + 1) % 4
            c, d = a + 4, b + 4
            tris += [(a, c, b), (b, c, d)] if z > 0 else [(a, b, c), (b, d, c)]
    for end in (0, seg):   # cap both ends of the strip
        a = base + end * 4
        tris += [(a, a + 1, a + 2), (a, a + 2, a + 3)]
    part.add_faces(material, tris)


# ---------------------------------------------------------------- car parts
def build_body(q):
    # (z, half_width, y_bottom, y_top) rear -> nose; belt/hood/deck line
    stations = [
        (-2.30, 0.58, 0.30, 0.86), (-2.24, 0.78, 0.20, 0.92),
        (-2.05, 0.89, 0.15, 0.96), (-1.75, 0.96, 0.13, 0.97),
        (-1.45, 0.965, 0.12, 0.96), (-1.10, 0.94, 0.12, 0.94),
        (-0.70, 0.915, 0.12, 0.925), (-0.20, 0.90, 0.12, 0.92),
        (0.30, 0.90, 0.12, 0.925), (0.75, 0.915, 0.12, 0.915),
        (1.10, 0.94, 0.12, 0.90), (1.45, 0.955, 0.12, 0.875),
        (1.80, 0.91, 0.13, 0.83), (2.05, 0.84, 0.15, 0.77),
        (2.22, 0.74, 0.19, 0.70), (2.30, 0.58, 0.27, 0.63),
    ]
    return loft("Body", "M_Vehicle_Paint", stations, q["rings"], q["around"],
                body_shape, deform=body_deform)


def build_canopy(q):
    # (z, half_width, y_bottom sunk into body, y_top) rear -> windshield base
    stations = [
        (-1.42, 0.30, 0.86, 0.98), (-1.25, 0.55, 0.84, 1.10),
        (-0.95, 0.68, 0.83, 1.205), (-0.55, 0.725, 0.83, 1.27),
        (-0.10, 0.735, 0.83, 1.285), (0.30, 0.72, 0.83, 1.26),
        (0.62, 0.68, 0.83, 1.18), (0.88, 0.60, 0.84, 1.05),
        (1.04, 0.44, 0.86, 0.94),
    ]
    return loft("GlassCanopy", "M_Vehicle_Glass", stations,
                q["canopy_rings"], max(24, q["around"] * 2 // 3), canopy_shape)


def build_aero(q):
    p = Part("AeroCarbon")
    seg = max(16, q["wheel_seg"] // 2)
    # front splitter + intake panel, side skirts, rear diffuser + fins
    box(p, "M_Vehicle_Carbon", (0, 0.10, 2.12), (1.72, 0.07, 0.36), rot=(0.06, 0, 0))
    box(p, "M_Vehicle_Trim", (0, 0.34, 2.235), (1.30, 0.30, 0.10), rot=(-0.18, 0, 0))
    for s in (-1, 1):
        box(p, "M_Vehicle_Carbon", (s * 0.885, 0.155, -0.05), (0.08, 0.11, 1.95))
        box(p, "M_Vehicle_Accent", (s * 0.89, 0.22, -0.05), (0.085, 0.02, 1.95))
    box(p, "M_Vehicle_Carbon", (0, 0.20, -2.14), (1.62, 0.24, 0.30), rot=(-0.22, 0, 0))
    for i in range(5):
        box(p, "M_Vehicle_Carbon", (-0.56 + 0.28 * i, 0.18, -2.17),
            (0.03, 0.20, 0.26), rot=(-0.22, 0, 0))
    # rear wing: swept tapered blade, endplates, two uprights
    wing = Part("wing")
    xs = np.linspace(-0.82, 0.82, seg + 1)
    # airfoil-ish section (z, y) offsets, extruded with sweep + tip droop
    section = [(0.16, 0.0), (0.05, 0.035), (-0.10, 0.030), (-0.17, 0.005),
               (-0.10, -0.018), (0.05, -0.022)]
    grid = np.empty((seg + 1, len(section) + 1, 3))
    for i, x in enumerate(xs):
        t = abs(x) / 0.82
        sweep, droop, chord = -0.10 * t ** 2, -0.05 * t ** 2, 1 - 0.22 * t
        for j, (dz, dy) in enumerate(section + [section[0]]):
            grid[i, j] = (x, 1.22 + droop + dy, -2.02 + sweep + dz * chord)
    base = wing.add_verts(grid.reshape(-1, 3),
                          [((i // (len(section) + 1)) / seg,
                            (i % (len(section) + 1)) / len(section))
                           for i in range((seg + 1) * (len(section) + 1))])
    tris = []
    cols = len(section) + 1
    for i in range(seg):
        for j in range(len(section)):
            a = base + i * cols + j
            tris += [(a, a + cols, a + 1), (a + 1, a + cols, a + cols + 1)]
    wing.add_faces("M_Vehicle_Carbon", tris)
    p.merge(wing)
    for s in (-1, 1):
        box(p, "M_Vehicle_Carbon", (s * 0.82, 1.20, -2.10), (0.025, 0.17, 0.42),
            rot=(0.10, 0, 0))
        box(p, "M_Vehicle_Carbon", (s * 0.34, 1.06, -2.06), (0.05, 0.30, 0.16),
            rot=(0.35, 0, 0), taper_top=0.7)
    # fender lips + dark inner arch discs behind the wheels
    for wz, wr in ((WHEEL_Z, WHEEL_R_FRONT), (-WHEEL_Z, WHEEL_R_REAR)):
        for s in (-1, 1):
            arch_lip(p, "M_Vehicle_Carbon", wz, wr, s, seg)
            lathe_x(p, "M_Vehicle_Trim",
                    [(0.01, 0), (wr + 0.06, 0)], seg,
                    centre=(s * 0.60, wr + 0.06, wz))  # bottom rests at y=0
    return p


def build_details(q):
    p = Part("Details")
    seg = max(16, q["wheel_seg"] // 2)
    light_bar(p, "M_Vehicle_LightFront", z=2.285, y=0.62, half_w=0.72,
              curve=0.16, seg=seg)
    light_bar(p, "M_Vehicle_LightRear", z=-2.285, y=0.80, half_w=0.78,
              curve=0.13, seg=seg, height=0.065)
    for s in (-1, 1):   # mirrors: stalk + tapered head + glass face
        box(p, "M_Vehicle_Carbon", (s * 0.86, 0.97, 0.72), (0.16, 0.035, 0.05),
            rot=(0, 0, s * 0.25))
        box(p, "M_Vehicle_Paint", (s * 0.97, 1.02, 0.70), (0.07, 0.11, 0.20),
            taper_top=0.85)
        box(p, "M_Vehicle_Glass", (s * 0.97, 1.02, 0.595), (0.06, 0.09, 0.012))
        # flush door handle + charge-port style accent dot (original detail)
        box(p, "M_Vehicle_Trim", (s * 0.915, 0.84, -0.28), (0.02, 0.025, 0.16))
    # roof shark-fin antenna
    box(p, "M_Vehicle_Paint", (0, 1.225, -1.02), (0.025, 0.07, 0.20),
        rot=(-0.25, 0, 0), taper_top=0.35)
    return p


def build_wheel(name, radius, q):
    """Wheel in local space: origin at axle centre, axle +X, outboard +X."""
    p = Part(name)
    seg, w = q["wheel_seg"], WHEEL_W
    rim_r = radius * 0.62
    # tire lathe: bead -> sidewall bulge -> shoulder -> tread -> mirror
    prof = [(rim_r * 0.98, -w * 0.42), (radius * 0.86, -w * 0.50),
            (radius * 0.965, -w * 0.46), (radius, -w * 0.34),
            (radius, w * 0.34), (radius * 0.965, w * 0.46),
            (radius * 0.86, w * 0.50), (rim_r * 0.98, w * 0.42)]
    lathe_x(p, "M_Vehicle_Tire", prof, seg)
    # rim barrel + polished lip
    lathe_x(p, "M_Vehicle_Rim",
            [(rim_r, -w * 0.40), (rim_r, w * 0.30), (rim_r * 1.04, w * 0.42),
             (rim_r * 0.96, w * 0.46)], seg)
    # brake disc + hub
    lathe_x(p, "M_Vehicle_Brake",
            [(0.05, w * 0.02), (rim_r * 0.70, w * 0.02),
             (rim_r * 0.70, w * 0.10), (0.05, w * 0.10)], seg)
    lathe_x(p, "M_Vehicle_Rim",
            [(0.012, w * 0.30), (0.075, w * 0.30), (0.075, w * 0.44),
             (0.012, w * 0.46)], seg)
    # five twin spokes (boxes rotated about the axle), accent centre cap
    for k in range(5):
        for off in (-0.10, 0.10):
            a = 2 * math.pi * k / 5 + off
            cy, cz = math.cos(a) * rim_r * 0.52, math.sin(a) * rim_r * 0.52
            box(p, "M_Vehicle_Rim", (w * 0.36, cy, cz),
                (0.055, rim_r * 0.92, 0.045), rot=(a + math.pi / 2, 0, 0),
                taper_top=0.75)
    lathe_x(p, "M_Vehicle_Accent",
            [(0.012, w * 0.45), (0.038, w * 0.45), (0.038, w * 0.48),
             (0.012, w * 0.48)], max(12, seg // 3))
    return p


def build_car(quality, paint):
    q = QUALITY[quality]
    parts = [build_body(q), build_canopy(q), build_aero(q), build_details(q)]
    for name, sx, wz, r in (("Wheel_FL", -1, WHEEL_Z, WHEEL_R_FRONT),
                            ("Wheel_FR", 1, WHEEL_Z, WHEEL_R_FRONT),
                            ("Wheel_RL", -1, -WHEEL_Z, WHEEL_R_REAR),
                            ("Wheel_RR", 1, -WHEEL_Z, WHEEL_R_REAR)):
        wheel = build_wheel(name, r, q)
        wheel.translation = (sx * WHEEL_X, r, wz)
        wheel.rot_y_deg = 180.0 if sx < 0 else 0.0   # outboard face outward
        parts.append(wheel)
    return parts, materials(paint)


def placed(part):
    """Part verts transformed by its node placement (for combined export)."""
    pos, uv = part.arrays()
    if part.rot_y_deg:
        a = math.radians(part.rot_y_deg)
        rot = np.array([[math.cos(a), 0, math.sin(a)], [0, 1, 0],
                        [-math.sin(a), 0, math.cos(a)]])
        pos = pos @ rot.T
    return pos + np.asarray(part.translation), uv


# ---------------------------------------------------------------- exporters
def mtl_text(mats):
    out = [f"# 3Fareet hero car materials v{VERSION} - original, no brands"]
    for name in sorted(mats):
        m = mats[name]
        out += [f"newmtl {name}",
                "Kd %.4f %.4f %.4f" % m["base"],
                "Ke %.4f %.4f %.4f" % m["emissive"],
                "Ks %.4f %.4f %.4f" % tuple(min(1.0, m["metallic"]) for _ in range(3)),
                f"Ns {max(2.0, (1 - m['rough']) * 400):.1f}",
                f"d {m['alpha']:.3f}", "illum 2", ""]
    return "\n".join(out)


def obj_text(parts, mats, mtl_name, use_placement):
    out = [f"# 3Fareet hero car v{VERSION} - original procedural design",
           "# meters, +Y up, +Z forward, pivot at ground centre",
           f"mtllib {mtl_name}"]
    offset = 0
    for part in parts:
        pos, uv = placed(part) if use_placement else part.arrays()
        # normals must follow the same placement rotation
        nrm = part.normals()
        if use_placement and part.rot_y_deg:
            a = math.radians(part.rot_y_deg)
            rot = np.array([[math.cos(a), 0, math.sin(a)], [0, 1, 0],
                            [-math.sin(a), 0, math.cos(a)]])
            nrm = nrm @ rot.T
        out.append(f"o {part.name}")
        out += [f"v {x:.5f} {y:.5f} {z:.5f}" for x, y, z in pos]
        out += [f"vt {u:.5f} {v:.5f}" for u, v in uv]
        out += [f"vn {x:.5f} {y:.5f} {z:.5f}" for x, y, z in nrm]
        for mat in sorted(part.faces):
            out.append(f"usemtl {mat}")
            for a, b, c in part.faces[mat]:
                idx = [offset + i + 1 for i in (a, b, c)]
                out.append("f " + " ".join(f"{i}/{i}/{i}" for i in idx))
        offset += len(pos)
    return "\n".join(out) + "\n"


def glb_bytes(parts, mats):
    """Minimal glTF 2.0 binary writer (stdlib struct packing only)."""
    mat_names = sorted(mats)
    gltf_mats = []
    for name in mat_names:
        m = mats[name]
        gm = {"name": name,
              "pbrMetallicRoughness": {
                  "baseColorFactor": [*m["base"], m["alpha"]],
                  "metallicFactor": m["metallic"],
                  "roughnessFactor": m["rough"]}}
        if any(m["emissive"]):
            gm["emissiveFactor"] = list(m["emissive"])
        if m["alpha"] < 1.0:
            gm["alphaMode"] = "BLEND"
            gm["doubleSided"] = True
        gltf_mats.append(gm)

    blob = bytearray()
    views, accessors, meshes, nodes = [], [], [], []

    def add_accessor(data: bytes, comp_type, count, type_, minmax=None):
        while len(blob) % 4:
            blob.append(0)
        views.append({"buffer": 0, "byteOffset": len(blob),
                      "byteLength": len(data)})
        blob.extend(data)
        acc = {"bufferView": len(views) - 1, "componentType": comp_type,
               "count": count, "type": type_}
        if minmax is not None:
            acc["min"], acc["max"] = minmax
        accessors.append(acc)
        return len(accessors) - 1

    for part in parts:
        pos, uv = part.arrays()
        pos32 = pos.astype("<f4")
        a_pos = add_accessor(pos32.tobytes(), 5126, len(pos), "VEC3",
                             (pos.min(axis=0).tolist(), pos.max(axis=0).tolist()))
        a_nrm = add_accessor(part.normals().astype("<f4").tobytes(),
                             5126, len(pos), "VEC3")
        a_uv = add_accessor(uv.astype("<f4").tobytes(), 5126, len(pos), "VEC2")
        prims = []
        for mat in sorted(part.faces):
            idx = np.asarray(part.faces[mat], dtype="<u4").ravel()
            a_idx = add_accessor(idx.tobytes(), 5125, len(idx), "SCALAR")
            prims.append({"attributes": {"POSITION": a_pos, "NORMAL": a_nrm,
                                         "TEXCOORD_0": a_uv},
                          "indices": a_idx,
                          "material": mat_names.index(mat)})
        meshes.append({"name": part.name, "primitives": prims})
        node = {"name": part.name, "mesh": len(meshes) - 1}
        if any(part.translation):
            node["translation"] = list(part.translation)
        if part.rot_y_deg:
            half = math.radians(part.rot_y_deg) / 2
            node["rotation"] = [0.0, math.sin(half), 0.0, math.cos(half)]
        nodes.append(node)

    gltf = {"asset": {"version": "2.0",
                      "generator": f"3Fareet mesh_pipeline {VERSION}"},
            "scene": 0,
            "scenes": [{"name": "HeroCar", "nodes": list(range(len(nodes)))}],
            "nodes": nodes, "meshes": meshes, "materials": gltf_mats,
            "accessors": accessors, "bufferViews": views,
            "buffers": [{"byteLength": len(blob)}]}
    js = json.dumps(gltf, separators=(",", ":"), sort_keys=True).encode()
    js += b" " * (-len(js) % 4)
    blob += b"\x00" * (-len(blob) % 4)
    total = 12 + 8 + len(js) + 8 + len(blob)
    return (struct.pack("<III", 0x46546C67, 2, total)
            + struct.pack("<I4s", len(js), b"JSON") + js
            + struct.pack("<I4s", len(blob), b"BIN\x00") + bytes(blob))


# ---------------------------------------------------------------- validation
def validate(parts):
    report = {}
    all_pos = []
    for part in parts:
        pos, uv = placed(part)
        all_pos.append(pos)
        tris = part.all_tris()
        nrm = part.normals()
        # manifold check on the part's own (unplaced) topology
        # weld duplicated seam/box verts by position before the edge check
        raw = part.arrays()[0]
        _, welded = np.unique(np.round(raw, 5), axis=0, return_inverse=True)
        tris_w = welded[tris]
        edges = {}
        for a, b, c in tris_w:
            for e in ((a, b), (b, c), (c, a)):
                key = (min(e), max(e))
                edges[key] = edges.get(key, 0) + 1
        boundary = sum(1 for v in edges.values() if v == 1)
        nonmanifold = sum(1 for v in edges.values() if v > 2)
        a, b, c = (part.arrays()[0][tris[:, k]] for k in range(3))
        area2 = np.linalg.norm(np.cross(b - a, c - a), axis=1)
        report[part.name] = dict(
            verts=int(len(pos)), tris=int(len(tris)),
            materials=sorted(part.faces),
            finite=bool(np.isfinite(pos).all() and np.isfinite(nrm).all()),
            normal_len_range=[float(np.linalg.norm(nrm, axis=1).min()),
                              float(np.linalg.norm(nrm, axis=1).max())],
            uv_range=[[float(uv[:, 0].min()), float(uv[:, 0].max())],
                      [float(uv[:, 1].min()), float(uv[:, 1].max())]],
            degenerate_tris=int((area2 < 1e-10).sum()),
            boundary_edges=int(boundary), nonmanifold_edges=int(nonmanifold),
            bounds_min=pos.min(axis=0).round(4).tolist(),
            bounds_max=pos.max(axis=0).round(4).tolist())
    pos = np.vstack(all_pos)
    report["_car"] = dict(
        verts=int(sum(r["verts"] for r in report.values())),
        tris=int(sum(r["tris"] for r in report.values())),
        bounds_min=pos.min(axis=0).round(4).tolist(),
        bounds_max=pos.max(axis=0).round(4).tolist(),
        size_m=(pos.max(axis=0) - pos.min(axis=0)).round(4).tolist())
    return report


def main(argv=None):
    ap = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    ap.add_argument("--out", required=True, help="output directory")
    ap.add_argument("--quality", choices=sorted(QUALITY), default="high")
    ap.add_argument("--paint", nargs=3, type=float, metavar=("R", "G", "B"),
                    default=(0.62, 0.07, 0.05), help="paint base colour 0..1")
    args = ap.parse_args(argv)

    parts, mats = build_car(args.quality, tuple(args.paint))
    out = Path(args.out)
    (out / "parts").mkdir(parents=True, exist_ok=True)
    files = {}

    def emit(rel, data: bytes):
        (out / rel).write_bytes(data)
        files[rel] = dict(bytes=len(data),
                          sha256=hashlib.sha256(data).hexdigest())

    emit("hero_car.mtl", mtl_text(mats).encode())
    emit("hero_car.obj", obj_text(parts, mats, "hero_car.mtl", True).encode())
    emit("hero_car.glb", glb_bytes(parts, mats))
    for part in parts:
        emit(f"parts/{part.name}.mtl", mtl_text(mats).encode())
        emit(f"parts/{part.name}.obj",
             obj_text([part], mats, f"{part.name}.mtl", False).encode())

    manifest = dict(tool="generate_hero_car.py", version=VERSION,
                    quality=args.quality, paint=list(args.paint),
                    axes="meters, +Y up, +Z forward, pivot ground centre",
                    wheel_axles=dict(x=WHEEL_X, z=WHEEL_Z,
                                     r_front=WHEEL_R_FRONT, r_rear=WHEEL_R_REAR),
                    validation=validate(parts), files=files)
    emit("manifest.json",
         (json.dumps(manifest, indent=2, sort_keys=True) + "\n").encode())

    car = manifest["validation"]["_car"]
    print(f"quality={args.quality} verts={car['verts']} tris={car['tris']} "
          f"size_m={car['size_m']}")
    for rel in sorted(files):
        print(f"  {rel}: {files[rel]['bytes']} bytes")
    bad = [n for n, r in manifest["validation"].items()
           if n != "_car" and (not r["finite"] or r["degenerate_tris"])]
    if bad:
        print(f"WARNING: non-finite/degenerate geometry in {bad}", file=sys.stderr)
        return 1
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
