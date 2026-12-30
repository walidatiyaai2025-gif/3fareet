#!/usr/bin/env python3
"""Procedural, original store assets for 3Fareet — عفاريت الأسفلت.

Draws everything from primitives (night gradient, skyline + pyramid
silhouettes, asphalt road with neon edges, spirit flame, title). No
third-party art, logos, cars, or fonts are bundled: text uses a system
font found at runtime (DejaVu/Noto), and Arabic is only drawn when
Pillow has libraqm shaping, otherwise the Latin title stands alone.

Outputs (default docs/store/assets/):
  icon_512.png            Play Store icon, 512x512
  icon_1024.png           source / iOS-size icon, 1024x1024, no alpha
  feature_graphic_1024x500.png
  adaptive_foreground_432.png / adaptive_background_432.png
                          Android adaptive-icon layers (safe-zone aware)

Deterministic: fixed seed, re-runs are byte-identical on the same
Pillow version. Requires Pillow:  pip install pillow
Screenshots are NOT generated here — store screenshots must be real
device captures (see docs/store/STORE_ASSETS.md).
"""
import argparse
import math
import os
import random
import sys

try:
    from PIL import Image, ImageDraw, ImageFilter, ImageFont, features
except ImportError:
    raise SystemExit("Pillow required: pip install pillow")

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
DEFAULT_OUT = os.path.join(ROOT, "docs", "store", "assets")

# Palette: Cairo night — deep indigo sky, neon cyan + magenta spirit glow.
SKY_TOP = (8, 10, 38)
SKY_HORIZON = (58, 22, 84)
SILHOUETTE = (10, 12, 30)
ASPHALT = (16, 17, 26)
NEON_CYAN = (0, 229, 255)
NEON_MAGENTA = (255, 45, 149)
FLAME_CORE = (190, 250, 255)
MOON = (240, 244, 255)
TITLE = (245, 248, 255)


def find_font(size, bold=True):
    candidates = [
        "/usr/share/fonts/truetype/dejavu/DejaVuSans-Bold.ttf" if bold
        else "/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf",
        "/usr/share/fonts/truetype/noto/NotoSans-Bold.ttf" if bold
        else "/usr/share/fonts/truetype/noto/NotoSans-Regular.ttf",
        "C:\\Windows\\Fonts\\arialbd.ttf" if bold
        else "C:\\Windows\\Fonts\\arial.ttf",
        "/System/Library/Fonts/Helvetica.ttc",
    ]
    for path in candidates:
        if os.path.exists(path):
            return ImageFont.truetype(path, size)
    return ImageFont.load_default()


def find_arabic_font(size):
    for path in ("/usr/share/fonts/truetype/noto/NotoSansArabic-Bold.ttf",
                 "/usr/share/fonts/truetype/noto/NotoKufiArabic-Bold.ttf"):
        if os.path.exists(path):
            return ImageFont.truetype(path, size)
    return None


def lerp(a, b, t):
    return tuple(int(a[i] + (b[i] - a[i]) * t) for i in range(3))


def sky(size, horizon_frac=0.62):
    w, h = size
    img = Image.new("RGB", size)
    draw = ImageDraw.Draw(img)
    horizon = int(h * horizon_frac)
    for y in range(h):
        t = min(1.0, y / max(1, horizon))
        draw.line([(0, y), (w, y)], fill=lerp(SKY_TOP, SKY_HORIZON, t))
    # deterministic stars in the upper sky
    rng = random.Random(3)
    for _ in range(int(w * h / 9000)):
        x, y = rng.uniform(0, w), rng.uniform(0, horizon * 0.85)
        r = rng.choice([1, 1, 1, 2])
        bright = rng.randint(120, 255)
        draw.ellipse([x - r, y - r, x + r, y + r],
                     fill=(bright, bright, min(255, bright + 20)))
    return img


def moon(draw, cx, cy, r, sky_height):
    draw.ellipse([cx - r, cy - r, cx + r, cy + r], fill=MOON)
    # crescent bite in the local sky colour so no disc edge shows
    bite = lerp(SKY_TOP, SKY_HORIZON, min(1.0, cy / max(1, sky_height)))
    draw.ellipse([cx - r * 0.10, cy - r * 1.02,
                  cx + r * 1.45, cy + r * 0.72], fill=bite)


def skyline(draw, w, horizon, seed=7, scale=1.0):
    """Generic city silhouette: blocks, a tower, lit windows."""
    rng = random.Random(seed)
    x = -int(w * 0.02)
    while x < w:
        bw = rng.uniform(0.035, 0.085) * w
        bh = rng.uniform(0.10, 0.30) * horizon * scale
        draw.rectangle([x, horizon - bh, x + bw, horizon],
                       fill=SILHOUETTE)
        # lit windows
        cols = max(1, int(bw // (w * 0.012)))
        rows = max(1, int(bh // (horizon * 0.045)))
        for c in range(cols):
            for r in range(rows):
                if rng.random() < 0.32:
                    wx = x + (c + 0.5) * bw / cols
                    wy = horizon - bh + (r + 0.5) * bh / rows
                    s = max(1.5, w * 0.0022)
                    warm = rng.choice([(255, 205, 110), (170, 235, 255)])
                    draw.rectangle([wx - s, wy - s, wx + s, wy + s],
                                   fill=warm)
        x += bw + rng.uniform(0.004, 0.014) * w
    # slender tower with a lit crown (generic, not a landmark copy)
    tx, tw, th = w * 0.80, w * 0.016, horizon * 0.52 * scale
    draw.polygon([(tx - tw, horizon), (tx + tw, horizon),
                  (tx + tw * 0.35, horizon - th),
                  (tx - tw * 0.35, horizon - th)], fill=SILHOUETTE)
    draw.ellipse([tx - tw * 0.9, horizon - th - tw * 1.6,
                  tx + tw * 0.9, horizon - th + tw * 0.2],
                 fill=SILHOUETTE)
    draw.ellipse([tx - 3, horizon - th - tw * 2.1,
                  tx + 3, horizon - th - tw * 2.1 + 6], fill=NEON_CYAN)


def pyramids(draw, w, horizon):
    """Two distant pyramid silhouettes on the left horizon."""
    base = horizon
    draw.polygon([(w * 0.02, base), (w * 0.20, base),
                  (w * 0.11, base - horizon * 0.30)], fill=(14, 14, 34))
    draw.polygon([(w * 0.15, base), (w * 0.28, base),
                  (w * 0.215, base - horizon * 0.20)], fill=(12, 12, 30))


def road(img, horizon_frac=0.62, vanish_x=0.5):
    """Asphalt wedge from the horizon to the viewer, neon edges,
    dashed centre line, and a soft glow under the edges."""
    w, h = img.size
    horizon = int(h * horizon_frac)
    vx = w * vanish_x
    half_bottom = w * 0.46
    half_top = w * 0.035
    glow = Image.new("RGB", img.size, (0, 0, 0))
    gd = ImageDraw.Draw(glow)
    for side, colour in ((-1, NEON_CYAN), (1, NEON_MAGENTA)):
        gd.line([(vx + side * half_top, horizon),
                 (vx + side * half_bottom, h)],
                fill=colour, width=max(6, w // 90))
    glow = glow.filter(ImageFilter.GaussianBlur(max(4, w // 160)))
    img = Image.blend(img, Image.blend(img, glow, 0.85), 0.55)
    draw = ImageDraw.Draw(img)
    draw.polygon([(vx - half_top, horizon), (vx + half_top, horizon),
                  (vx + half_bottom, h), (vx - half_bottom, h)],
                 fill=ASPHALT)
    for side, colour in ((-1, NEON_CYAN), (1, NEON_MAGENTA)):
        draw.line([(vx + side * half_top, horizon),
                   (vx + side * half_bottom, h)],
                  fill=colour, width=max(3, w // 220))
    # centre dashes, growing toward the viewer
    t = 0.0
    while t < 1.0:
        t2 = min(1.0, t + 0.045 + 0.10 * t)
        y1 = horizon + (h - horizon) * (t ** 1.6)
        y2 = horizon + (h - horizon) * (t2 ** 1.6)
        draw.line([(vx, y1), (vx, y2)], fill=(235, 240, 255),
                  width=max(2, int(w * 0.004 * (0.3 + t))))
        t = t2 + 0.05 + 0.08 * t
    return img


def spirit_flame(img, cx, cy, size):
    """The afareet spirit: layered teardrop flame with glow + eyes."""
    layer = Image.new("RGBA", img.size, (0, 0, 0, 0))
    draw = ImageDraw.Draw(layer)

    def teardrop(scale, colour):
        # Flame profile: pointed leaning tip at top, round belly at
        # the bottom. u runs 0 (tip) -> 1 (base); half-width grows
        # fast then eases, and the tip leans like a djinn wisp.
        right, left = [], []
        steps = 48
        for i in range(steps + 1):
            u = i / steps
            y = cy - scale + 2 * scale * u
            half = scale * 0.80 * math.sin(
                (math.pi / 2) * (u ** 0.55)) * (1 - 0.34 * u ** 3)
            lean = scale * 0.30 * (1 - u) ** 2
            right.append((cx + lean + half, y))
            left.append((cx + lean - half, y))
        # close the base with a shallow arc
        base = [(cx + scale * 0.62 * math.cos(a),
                 cy + scale + scale * 0.16 * math.sin(a))
                for a in [i / 12 * math.pi for i in range(13)]]
        draw.polygon(right + base + left[::-1], fill=colour)

    teardrop(size, NEON_MAGENTA + (110,))
    teardrop(size * 0.78, NEON_CYAN + (170,))
    teardrop(size * 0.52, FLAME_CORE + (235,))
    glow = layer.filter(ImageFilter.GaussianBlur(size * 0.16))
    img.paste(Image.alpha_composite(
        Image.new("RGBA", img.size, (0, 0, 0, 0)), glow),
        (0, 0), glow)
    img.paste(layer, (0, 0), layer)
    draw = ImageDraw.Draw(img)
    # mischievous eyes
    for side in (-1, 1):
        ex, ey = cx + side * size * 0.22, cy + size * 0.18
        r = size * 0.075
        draw.ellipse([ex - r, ey - r * 1.25, ex + r, ey + r * 1.25],
                     fill=(10, 14, 40))
    return img


def draw_title(draw, cx, y, size, arabic_size=None):
    font = find_font(size)
    text = "3FAREET"
    draw.text((cx, y), text, font=font, fill=TITLE, anchor="ma",
              stroke_width=max(2, size // 22), stroke_fill=(20, 8, 48))
    bbox = draw.textbbox((cx, y), text, font=font, anchor="ma")
    bottom = bbox[3]
    if arabic_size and features.check("raqm"):
        afont = find_arabic_font(arabic_size)
        if afont:
            draw.text((cx, bottom + arabic_size * 0.12),
                      "عفاريت الأسفلت", font=afont, fill=NEON_CYAN,
                      anchor="ma", direction="rtl", language="ar")
            bottom += int(arabic_size * 1.5)
    return bottom


def compose_icon(size):
    img = sky((size, size), horizon_frac=0.66)
    draw = ImageDraw.Draw(img)
    moon(draw, size * 0.82, size * 0.16, size * 0.075, size * 0.66)
    pyramids(draw, size, int(size * 0.66))
    skyline(draw, size, int(size * 0.66))
    img = road(img, horizon_frac=0.66)
    img = spirit_flame(img, size * 0.5, size * 0.47, size * 0.235)
    draw = ImageDraw.Draw(img)
    draw_title(draw, size * 0.5, size * 0.035, int(size * 0.135),
               arabic_size=int(size * 0.062))
    return img


def compose_feature(w=1024, h=500):
    img = sky((w, h), horizon_frac=0.68)
    draw = ImageDraw.Draw(img)
    moon(draw, w * 0.90, h * 0.18, h * 0.10, h * 0.68)
    pyramids(draw, w, int(h * 0.68))
    skyline(draw, w, int(h * 0.68))
    img = road(img, horizon_frac=0.68, vanish_x=0.72)
    img = spirit_flame(img, w * 0.72, h * 0.48, h * 0.27)
    draw = ImageDraw.Draw(img)
    # title block left, kept inside the safe margins
    font = find_font(int(h * 0.20))
    draw.text((w * 0.06, h * 0.16), "3FAREET", font=font, fill=TITLE,
              anchor="la", stroke_width=4, stroke_fill=(20, 8, 48))
    sub = find_font(int(h * 0.062), bold=False)
    draw.text((w * 0.065, h * 0.42), "CAIRO NIGHT RACING", font=sub,
              fill=NEON_CYAN, anchor="la")
    if features.check("raqm"):
        afont = find_arabic_font(int(h * 0.085))
        if afont:
            draw.text((w * 0.065, h * 0.52), "عفاريت الأسفلت",
                      font=afont, fill=TITLE, anchor="la",
                      direction="rtl", language="ar")
    return img


def compose_adaptive(size=432):
    """Foreground: flame + road wedge inside the 66% safe zone.
    Background: full-bleed night gradient + skyline."""
    bg = sky((size, size), horizon_frac=0.72)
    draw = ImageDraw.Draw(bg)
    skyline(draw, size, int(size * 0.72), scale=0.8)
    fg = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    fg = spirit_flame(fg.convert("RGB"), size * 0.5, size * 0.46,
                      size * 0.26).convert("RGBA")
    # spirit_flame composites on RGB; rebuild alpha by luminance key is
    # fragile, so instead draw the flame on transparent directly:
    fg = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    tmp = Image.new("RGB", (size, size), (0, 0, 0))
    tmp = spirit_flame(tmp, size * 0.5, size * 0.46, size * 0.26)
    mask = tmp.convert("L").point(lambda v: min(255, v * 3))
    fg.paste(tmp, (0, 0), mask)
    return fg, bg


def main():
    ap = argparse.ArgumentParser(description=__doc__)
    ap.add_argument("--out", default=DEFAULT_OUT)
    args = ap.parse_args()
    os.makedirs(args.out, exist_ok=True)

    icon1024 = compose_icon(1024)
    outputs = {
        "icon_1024.png": icon1024,
        "icon_512.png": icon1024.resize((512, 512), Image.LANCZOS),
        "feature_graphic_1024x500.png": compose_feature(),
    }
    fg, bg = compose_adaptive()
    outputs["adaptive_foreground_432.png"] = fg
    outputs["adaptive_background_432.png"] = bg

    for name, img in outputs.items():
        path = os.path.join(args.out, name)
        img.save(path, "PNG", optimize=True)
        print(f"{name}: {img.size[0]}x{img.size[1]} {img.mode} "
              f"{os.path.getsize(path)} bytes")
    if not features.check("raqm"):
        print("note: libraqm unavailable; Arabic title not drawn",
              file=sys.stderr)
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
