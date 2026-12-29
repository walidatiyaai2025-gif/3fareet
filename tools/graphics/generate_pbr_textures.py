#!/usr/bin/env python3
"""Offline twin of ProceduralPbrTextures.cs: deterministic procedural PBR
sets (albedo/normal/mask[/emission]) as PNGs for inspection or authored
import. Original synthesis only. Usage:
    python3 tools/graphics/generate_pbr_textures.py [out_dir] [size]
Runtime generation in C# is the shipping path; this script proves the
recipe is reproducible outside Unity. Requires Pillow + numpy if present,
otherwise falls back to PPM output with pure python.
"""
import math
import os
import sys

# water/glass appended so existing surfaces keep their seeds. Albedo
# sets are near-neutral luminance; material _Color owns the tint.
SURFACES = ["asphalt", "wet_road", "concrete", "building_facade",
            "car_paint", "desert_sand", "water", "glass"]


def hash1(n):
    n = ((n << 13) ^ n) & 0xFFFFFFFF
    v = (n * (n * n * 15731 + 789221) + 1376312589) & 0x7FFFFFFF
    return 1.0 - v / 1073741824.0


def noise(x, y, seed):
    xi, yi = math.floor(x), math.floor(y)
    xf, yf = x - xi, y - yi
    u, v = xf * xf * (3 - 2 * xf), yf * yf * (3 - 2 * yf)
    def h(dx, dy):
        return hash1((xi + dx) * 374761393 + (yi + dy) * 668265263 + seed)
    a, b, c, d = h(0, 0), h(1, 0), h(0, 1), h(1, 1)
    return (a + (b - a) * u + (c - a) * v + (a - b - c + d) * u * v) * 0.5 + 0.5


def fbm(x, y, seed):
    total, amp, freq = 0.0, 0.55, 1.0
    for o in range(4):
        total += noise(x * freq, y * freq, seed + o * 101) * amp
        freq *= 2.03
        amp *= 0.5
    return max(0.0, min(1.0, total))


def lerp3(a, b, t):
    return tuple(a[i] + (b[i] - a[i]) * t for i in range(3))


def generate(surface, size):
    seed = 1234 + SURFACES.index(surface) * 7919
    albedo, mask, emission, height = [], [], [], []
    for y in range(size):
        for x in range(size):
            u, v = x / size, y / size
            grain = fbm(u * 24, v * 24, seed)
            patch = fbm(u * 4, v * 4, seed + 17)
            detail = fbm(u * 96, v * 96, seed + 31)
            emi = (0.0, 0.0, 0.0)
            if surface == "asphalt":
                h = grain * .7 + detail * .3
                lum = (.62 + .36 * patch) * (.85 + detail * .3)
                alb = (lum, lum, lum * 1.04)
                rough, metal, ao = .82 + grain * .15, 0.0, .75 + patch * .25
            elif surface == "wet_road":
                h = grain * .5 + detail * .2
                puddle = max(0.0, min(1.0, (patch - .55) / .2))
                lum = (.5 + .35 * patch) * (.85 + detail * .3) * (1 - .28 * puddle)
                alb = (lum, lum, lum * 1.06)
                rough, metal, ao = .55 + (.08 - .55) * puddle, 0.0, .8 + patch * .2
            elif surface == "concrete":
                h = grain * .6 + detail * .4
                lum = (.78 + .22 * patch) * (.88 + detail * .24)
                alb = (lum, lum * .99, lum * .96)
                rough, metal, ao = .9, 0.0, .7 + patch * .3
            elif surface == "building_facade":
                h = detail * .25
                alb = lerp3((.36, .30, .24), (.5, .43, .35), patch)
                rough, metal, ao = .85, 0.0, .8
                cx, cy = u * 6, v * 8
                fx, fy = cx - math.floor(cx), cy - math.floor(cy)
                if .22 < fx < .78 and .25 < fy < .8:
                    lit = hash1(int(cx) * 31 + int(cy) * 57 + seed) > .55
                    alb = (.45, .32, .16) if lit else (.05, .07, .10)
                    rough, metal, h = .15, .1, h - .3
                    if lit:
                        emi = (1.0, .6, .28)
            elif surface == "car_paint":
                h = detail * .08
                flake = .25 if detail > .92 else 0.0
                alb = tuple(c * (0.95 + flake) for c in (.9, .9, .92))
                rough, metal, ao = .18 + grain * .08, .35, 1.0
            elif surface == "water":
                swell = math.sin((u * 2 + patch * 1.5) * math.pi * 6) * .5 + .5
                h = swell * .55 + detail * .45
                lum = (.55 + .35 * patch) * (.9 + detail * .2)
                alb = (lum * .92, lum, lum * 1.05)
                rough, metal, ao = .06 + grain * .08, 0.0, .9 + patch * .1
            elif surface == "glass":
                h = detail * .06
                streak = fbm(u * 48, v * 3, seed + 47)
                lum = .7 + .25 * streak
                alb = (lum * .94, lum, lum * 1.05)
                rough, metal, ao = .07 + streak * .06, .1, 1.0
            else:  # desert_sand
                ripple = math.sin((u * 3 + patch * 2) * math.pi * 14) * .5 + .5
                h = ripple * .6 + detail * .4
                lum = (.82 + .18 * patch) * (.88 + ripple * .22)
                alb = (lum, lum * .96, lum * .88)
                rough, metal, ao = .95, 0.0, .8 + ripple * .2
            height.append(h)
            albedo.append(alb)
            mask.append((metal, ao, rough))
            emission.append(emi)
    normal = []
    strength = 0.6 if surface == "car_paint" else 2.2
    for y in range(size):
        for x in range(size):
            hl = height[y * size + (x - 1) % size]
            hr = height[y * size + (x + 1) % size]
            hd = height[((y - 1) % size) * size + x]
            hu = height[((y + 1) % size) * size + x]
            nx, ny, nz = (hl - hr) * strength, (hd - hu) * strength, 1.0
            inv = 1.0 / math.sqrt(nx * nx + ny * ny + nz * nz)
            normal.append((nx * inv * .5 + .5, ny * inv * .5 + .5, nz * inv * .5 + .5))
    return {"albedo": albedo, "normal": normal, "mask": mask, "emission": emission}


def write_image(path, pixels, size):
    try:
        from PIL import Image
        img = Image.new("RGB", (size, size))
        img.putdata([tuple(int(max(0, min(1, c)) * 255) for c in p) for p in pixels])
        img.save(path)
    except ImportError:
        with open(path.replace(".png", ".ppm"), "wb") as f:
            f.write(f"P6\n{size} {size}\n255\n".encode())
            for p in pixels:
                f.write(bytes(int(max(0, min(1, c)) * 255) for c in p))


def main():
    out = sys.argv[1] if len(sys.argv) > 1 else "pbr_out"
    size = int(sys.argv[2]) if len(sys.argv) > 2 else 512
    os.makedirs(out, exist_ok=True)
    for surface in SURFACES:
        maps = generate(surface, size)
        for kind, pixels in maps.items():
            if kind == "emission" and surface != "building_facade":
                continue
            write_image(os.path.join(out, f"{surface}_{kind}.png"), pixels, size)
        print("generated", surface, size)


if __name__ == "__main__":
    main()
