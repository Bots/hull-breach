#!/usr/bin/env python3
"""Generate the ship interior kit's PBR textures and graphic decals.

Shapes, panel layouts and all graphics are procedural and original (numpy +
Pillow). The PBR sets also layer in surface detail from Poly Haven CC0
photoscans (Assets/Art/ThirdParty/PolyHaven/Textures, see CREDITS.md). Re-run to
regenerate; the output is deterministic (fixed seed).

Outputs to unity/HullBreach/Assets/Art/Generated/ShipKit/:
  <name>_Albedo.png, <name>_Normal.png, <name>_Mask.png   tileable PBR sets
      Mask follows HDRP/Lit: R=metallic, G=AO, B=detail mask, A=smoothness.
  decal_*.png                                             RGBA painted graphics

Usage: python3 tools/generate_textures.py
"""
import math
import os
import sys

import numpy as np
from PIL import Image, ImageDraw, ImageFont

OUT = os.path.join(os.path.dirname(__file__), "..", "unity", "HullBreach", "Assets", "Art", "Generated", "ShipKit")
FONT_BLACK = "/usr/share/fonts/noto/NotoSans-Black.ttf"
FONT_BOLD = "/usr/share/fonts/noto/NotoSans-Bold.ttf"
FONT_MONO = "/usr/share/fonts/TTF/DejaVuSansMono-Bold.ttf"

rng = np.random.default_rng(20261215)


# ---------------------------------------------------------------- helpers

def fft_blur(a, sigma):
    """Gaussian blur with wrap-around edges, so tileable input stays tileable."""
    if sigma <= 0:
        return a
    h, w = a.shape
    fy = np.fft.fftfreq(h)[:, None]
    fx = np.fft.fftfreq(w)[None, :]
    k = np.exp(-2 * (math.pi ** 2) * (sigma ** 2) * (fx ** 2 + fy ** 2))
    return np.real(np.fft.ifft2(np.fft.fft2(a) * k))


def noise(shape, scale, stretch=(1.0, 1.0)):
    """Tileable smooth noise in [0,1]. scale ~ feature size in pixels."""
    h, w = shape
    fy = np.fft.fftfreq(h)[:, None] * stretch[0]
    fx = np.fft.fftfreq(w)[None, :] * stretch[1]
    k = np.exp(-2 * (math.pi ** 2) * (scale ** 2) * (fx ** 2 + fy ** 2))
    n = np.real(np.fft.ifft2(np.fft.fft2(rng.standard_normal(shape)) * k))
    n -= n.min()
    return n / max(n.max(), 1e-9)


def fbm(shape, base, octaves=5, stretch=(1.0, 1.0)):
    total = np.zeros(shape)
    amp, s, norm = 1.0, base, 0.0
    for _ in range(octaves):
        total += amp * noise(shape, s, stretch)
        norm += amp
        amp *= 0.5
        s /= 2.0
    return total / norm


def normal_from_height(hmap, strength):
    dx = (np.roll(hmap, -1, 1) - np.roll(hmap, 1, 1)) * 0.5
    dy = (np.roll(hmap, -1, 0) - np.roll(hmap, 1, 0)) * 0.5
    nx, ny, nz = -dx * strength, dy * strength, np.ones_like(hmap)
    l = np.sqrt(nx ** 2 + ny ** 2 + nz ** 2)
    n = np.stack([nx / l, ny / l, nz / l], -1)
    return ((n * 0.5 + 0.5) * 255).clip(0, 255).astype(np.uint8)


def cavity(hmap, sigma):
    """Positive where a pixel is lower than its surroundings (grooves, recesses)."""
    return np.clip(fft_blur(hmap, sigma) - hmap, 0, None)


def edges(hmap, sigma):
    """Positive on raised convex edges -- where paint chips first."""
    return np.clip(hmap - fft_blur(hmap, sigma), 0, None)


def box_profile(size, x0, y0, x1, y1, bevel):
    """Height 1 inside a rectangle (pixels), ramping to 0 over `bevel` px. Wraps."""
    h, w = size
    yy, xx = np.mgrid[0:h, 0:w]
    def axis(c, a, b, n):
        # signed distance inside [a,b] on a wrapping axis
        a %= n
        b %= n
        if b < a:
            b += n
        c2 = np.where(c < a, c + n, c)
        d = np.minimum(c2 - a, b - c2)
        return d
    dx = axis(xx, x0, x1, w)
    dy = axis(yy, y0, y1, h)
    d = np.minimum(dx, dy)
    return np.clip(d / max(bevel, 1e-6), 0, 1)


def disc(size, cx, cy, r, soft=1.5):
    h, w = size
    yy, xx = np.mgrid[0:h, 0:w]
    ddx = np.minimum(abs(xx - cx), w - abs(xx - cx))
    ddy = np.minimum(abs(yy - cy), h - abs(yy - cy))
    d = np.sqrt(ddx ** 2 + ddy ** 2)
    return np.clip((r - d) / soft, 0, 1)


def save_rgb(name, arr):
    Image.fromarray(np.clip(arr, 0, 255).astype(np.uint8), "RGB").save(os.path.join(OUT, name), optimize=True)


def save_rgba(name, arr):
    Image.fromarray(np.clip(arr, 0, 255).astype(np.uint8), "RGBA").save(os.path.join(OUT, name), optimize=True)


def to8(a):
    return (np.clip(a, 0, 1) * 255).round()


SCAN_ROOT = os.path.join(os.path.dirname(__file__), "..", "unity", "HullBreach", "Assets", "Art", "ThirdParty", "PolyHaven", "Textures")


def load_scan(name, n, tiles):
    """A Poly Haven CC0 photoscanned material, resized so `tiles` repeats span n pixels."""
    t = int(math.ceil(n / tiles))

    def ld(suffix):
        img = Image.open(os.path.join(SCAN_ROOT, name, f"{name}_{suffix}_2k.jpg")).convert("RGB")
        a = np.asarray(img.resize((t, t), Image.LANCZOS)).astype(float) / 255.0
        return np.tile(a, (tiles, tiles, 1))[:n, :n]

    arm = ld("arm")
    return {"diff": ld("diff"), "nor": ld("nor_gl") * 2 - 1, "ao": arm[..., 0], "rough": arm[..., 1]}


def apply_scan(albedo, nrm, ao, smooth, scan, w, colour=0.0):
    """Layer real surface detail over a procedural set. Albedo picks up the scan's
    relative variation (stains, rust, wear; hue mostly removed so the set's tint
    still drives the colour, unless `colour` > 0); normals are whiteout-blended."""
    d = scan["diff"]
    ratio = d / np.maximum(d.mean((0, 1)), 1e-3)
    lum = ratio.mean(-1, keepdims=True)
    ratio = lum + (ratio - lum) * colour
    albedo = albedo * (1 - w + w * ratio)
    sn = scan["nor"]
    nx = nrm[..., 0] + sn[..., 0] * w
    ny = nrm[..., 1] + sn[..., 1] * w
    nz = nrm[..., 2] * (1 - w + w * sn[..., 2])
    l = np.sqrt(nx ** 2 + ny ** 2 + nz ** 2)
    nrm = np.stack([nx / l, ny / l, nz / l], -1)
    ao = ao * (1 - w + w * scan["ao"])
    gloss = 1 - scan["rough"]
    smooth = np.clip(smooth + w * 0.8 * (gloss - gloss.mean()), 0.04, 0.95)
    return albedo, nrm, ao, smooth


def save_set(name, albedo, hmap, nstrength, metallic, ao, smooth, scans=()):
    nrm = normal_from_height(hmap, nstrength).astype(float) / 127.5 - 1
    for scan, w, colour in scans:
        albedo, nrm, ao, smooth = apply_scan(albedo, nrm, ao, smooth, scan, w, colour)
    save_rgb(f"{name}_Albedo.png", to8(albedo))
    save_rgb(f"{name}_Normal.png", (nrm * 0.5 + 0.5) * 255)
    mask = np.stack([to8(metallic), to8(ao), np.zeros_like(ao), to8(smooth)], -1)
    save_rgba(f"{name}_Mask.png", mask)
    print("wrote", name)


# ------------------------------------------------------------ PBR sets

def hull_panel():
    """Painted wall panelling, 2m x 2m per tile. Neutral off-white so one set
    can be tinted per surface through the material's base colour."""
    N = 2048
    ppm = N / 2.0  # pixels per metre
    S = (N, N)
    h = np.zeros(S)
    # Panel grid: 1m columns; rows split at 0.0 / 0.62 / 1.38 m (uneven reads as engineered, not a checkerboard).
    cols = [0, 1.0]
    rows = [0.0, 0.62, 1.38]
    seam = 0.006 * ppm
    for ci, cx in enumerate(cols):
        for ri, ry in enumerate(rows):
            x0, x1 = cx * ppm + seam, (cx + 1.0) * ppm - seam
            ry1 = rows[ri + 1] if ri + 1 < len(rows) else 2.0
            y0, y1 = ry * ppm + seam, ry1 * ppm - seam
            plate = box_profile(S, x0, y0, x1, y1, bevel=0.012 * ppm)
            h = np.maximum(h, plate)
            # Some plates get a recessed inner field, some a raised stiffener.
            kind = (ci * 3 + ri) % 4
            inset = 0.07 * ppm
            if kind == 0:
                inner = box_profile(S, x0 + inset, y0 + inset, x1 - inset, y1 - inset, bevel=0.008 * ppm)
                h -= inner * 0.35
            elif kind == 2:
                inner = box_profile(S, x0 + inset, y0 + inset, x1 - inset, y1 - inset, bevel=0.01 * ppm)
                h += inner * 0.18
            elif kind == 3 and (y1 - y0) > 0.5 * ppm:
                # horizontal ribbing band across the middle of a tall plate
                mid = (y0 + y1) / 2
                for k in range(-3, 4):
                    yc = mid + k * 0.035 * ppm
                    h += box_profile(S, x0 + inset, yc - 0.008 * ppm, x1 - inset, yc + 0.008 * ppm, bevel=0.006 * ppm) * 0.25
            # Fasteners in each corner
            for fx, fy in ((x0 + 0.03 * ppm, y0 + 0.03 * ppm), (x1 - 0.03 * ppm, y0 + 0.03 * ppm),
                           (x0 + 0.03 * ppm, y1 - 0.03 * ppm), (x1 - 0.03 * ppm, y1 - 0.03 * ppm)):
                h += disc(S, fx, fy, 0.0075 * ppm, soft=2.5) * 0.12

    # Fine paint orange-peel + dents
    h += (fbm(S, 3, 3) - 0.5) * 0.015
    h += (noise(S, 60) - 0.5) * 0.05

    cav = cavity(h, 6)
    cav = cav / max(cav.max(), 1e-6)
    edge = edges(h, 3)
    edge = edge / max(np.percentile(edge, 99.7), 1e-6)

    grime = fbm(S, 160, 6)
    streak = fbm(S, 40, 4, stretch=(1.0, 0.08))  # stretched vertically: runs of dirt down the wall
    chips = (fbm(S, 10, 4) > 0.62) & (edge > 0.25)
    scratches = (fbm(S, 2, 2, stretch=(0.03, 1.0)) > 0.78) & (noise(S, 120) > 0.6)
    wear = np.clip(chips.astype(float) + scratches * 0.6, 0, 1)

    paint = 0.80 - 0.10 * grime - 0.08 * np.clip(streak - 0.45, 0, 1) * 3 - 0.35 * np.clip(cav * 2.0, 0, 1)
    metal = 0.45 + 0.1 * noise(S, 4)
    base = paint * (1 - wear) + metal * wear
    albedo = np.stack([base * 0.99, base * 1.0, base * 1.02], -1)

    ao = np.clip(1 - cav * 2.2, 0.25, 1)
    metallic = wear * 0.9
    smooth = np.clip(0.52 - 0.18 * grime - 0.1 * streak + 0.2 * wear, 0.1, 0.9)
    save_set("HullPanel", albedo, h, 18.0, metallic, ao, smooth,
             scans=[(load_scan("blue_metal_plate", N, 2), 0.9, 0.0),
                    (load_scan("rusty_metal_sheet", N, 1), 0.45, 0.35)])


def deck_plate():
    """Dark tread-plate decking, 2m x 2m per tile, 1m plates."""
    N = 2048
    ppm = N / 2.0
    S = (N, N)
    yy, xx = np.mgrid[0:N, 0:N]
    h = np.zeros(S)
    seam = 0.005 * ppm
    for cx in (0, 1):
        for cy in (0, 1):
            h = np.maximum(h, box_profile(S, cx * ppm + seam, cy * ppm + seam, (cx + 1) * ppm - seam, (cy + 1) * ppm - seam, 0.006 * ppm))
    # Raised tread: short bars alternating orientation on a 4cm lattice.
    cell = 0.04 * ppm
    u = (xx % cell) / cell - 0.5
    v = (yy % cell) / cell - 0.5
    alt = ((xx // cell + yy // cell) % 2).astype(bool)
    a, b = np.where(alt, u, v), np.where(alt, v, u)
    bar = np.clip((0.33 - np.sqrt((a * 0.55) ** 2 + (b * 2.6) ** 2 * 0.25 + (np.abs(b) * 1.8) ** 2)) * 12, 0, 1)
    h += bar * 0.0 * (h > 0.5)  # tread now comes from the photoscan
    for cx in (0, 1):
        for cy in (0, 1):
            for fx in (0.04, 0.5, 0.96):
                for fy in (0.04, 0.96):
                    h += disc(S, (cx + fx) * ppm, (cy + fy) * ppm, 0.007 * ppm, 2) * 0.1
    h += (noise(S, 80) - 0.5) * 0.04

    cav = cavity(h, 5)
    cav /= max(cav.max(), 1e-6)
    top = np.clip(bar * (h > 0.5), 0, 1)
    grime = fbm(S, 200, 6)
    scuff = fbm(S, 25, 4)
    traffic = np.clip(1 - np.abs((xx / N) * 2 - 1) * 1.3, 0, 1)  # middle of each tile walked on more

    base = 0.20 + 0.05 * scuff - 0.07 * grime + 0.18 * top * (0.4 + 0.6 * traffic) - 0.12 * np.clip(cav * 2, 0, 1)
    albedo = np.stack([base, base * 1.01, base * 1.04], -1)
    metallic = np.full(S, 0.85)
    ao = np.clip(1 - cav * 2.5, 0.2, 1)
    smooth = np.clip(0.35 + 0.3 * top * traffic - 0.15 * grime, 0.08, 0.85)
    save_set("DeckPlate", albedo, h, 14.0, metallic, ao, smooth,
             scans=[(load_scan("metal_plate", N, 3), 1.0, 0.25)])


def structural():
    """Dark gunmetal for ribs, beams, frames. 1m tile, brushed along U."""
    N = 1024
    S = (N, N)
    brushed = fbm(S, 2, 3, stretch=(1.0, 0.02))
    scratches = (fbm(S, 1.5, 2, stretch=(0.15, 1.0)) > 0.8).astype(float)
    grime = fbm(S, 120, 5)
    h = brushed * 0.1 + (noise(S, 50) - 0.5) * 0.1 - scratches * 0.05
    base = 0.16 + 0.05 * brushed - 0.06 * grime + 0.12 * scratches
    albedo = np.stack([base, base * 1.02, base * 1.05], -1)
    metallic = np.full(S, 0.9)
    ao = np.ones(S)
    smooth = np.clip(0.58 - 0.25 * grime + 0.1 * brushed, 0.1, 0.9)
    save_set("Structural", albedo, h, 6.0, metallic, ao, smooth,
             scans=[(load_scan("metal_plate_02", N, 1), 0.9, 0.3)])


def grate():
    """Bar grating over a dark void, 1m tile."""
    N = 1024
    ppm = N
    S = (N, N)
    yy, xx = np.mgrid[0:N, 0:N]
    pitch_x = ppm / 30.0  # bearing bars every ~3.3cm
    pitch_y = ppm / 10.0  # cross bars every 10cm
    bx = np.abs(((xx + pitch_x / 2) % pitch_x) - pitch_x / 2)
    by = np.abs(((yy + pitch_y / 2) % pitch_y) - pitch_y / 2)
    bars = np.clip((pitch_x * 0.16 - bx) / 1.5, 0, 1)
    cross = np.clip((pitch_y * 0.05 - by) / 1.5, 0, 1)
    solid = np.maximum(bars, cross * 0.9)
    h = solid * 1.0 + cross * 0.1
    grime = fbm(S, 100, 5)
    base = np.where(solid > 0.5, 0.30 - 0.1 * grime, 0.045)
    albedo = np.stack([base, base, base * 1.05], -1)
    metallic = solid * 0.9
    ao = 0.15 + 0.85 * solid
    smooth = np.clip(solid * (0.5 - 0.2 * grime), 0.05, 0.9)
    save_set("Grate", albedo, h, 10.0, metallic, ao, smooth,
             scans=[(load_scan("green_metal_rust", N, 2), 0.6, 0.2)])


def light_panel():
    """Ceiling light diffuser: emissive map (white cells, dark louvre grid)."""
    W, H = 512, 128
    yy, xx = np.mgrid[0:H, 0:W]
    lx = ((xx % 32) < 3) | ((yy % 32) < 3)
    rim = (xx < 6) | (xx > W - 7) | (yy < 6) | (yy > H - 7)
    v = np.where(lx | rim, 0.08, 1.0) * (0.92 + 0.08 * noise((H, W), 20))
    save_rgb("LightPanel_Emissive.png", to8(np.stack([v, v, v], -1)))
    print("wrote LightPanel")


def space_backdrop():
    """What you see through a viewport: deep starfield, faint nebula, and the
    lit limb of a planet below. Not tileable (one big backdrop plane)."""
    W, H = 4096, 2048
    S = (H, W)
    yy, xx = np.mgrid[0:H, 0:W].astype(float)
    neb1 = fbm(S, 260, 6)
    neb2 = fbm(S, 140, 6)
    band = np.exp(-((yy / H - 0.38 - 0.08 * np.sin(xx / W * 6.28)) ** 2) / 0.02)
    neb = np.clip((neb1 - 0.45) * 2.2, 0, 1) * band
    img = np.zeros((H, W, 3))
    img += np.stack([0.010, 0.012, 0.022], 0)[None, None, :]
    img += neb[..., None] * np.array([0.10, 0.05, 0.16]) * (0.6 + 0.8 * neb2[..., None])
    img += (np.clip((neb2 - 0.55) * 3, 0, 1) * band)[..., None] * np.array([0.02, 0.09, 0.11])
    # Stars: power-law brightness, a few with soft halos.
    n = 9000
    sx = rng.integers(0, W, n)
    sy = rng.integers(0, H, n)
    b = rng.pareto(2.0, n) * 0.16 + 0.05
    tint = rng.choice([[1, 0.85, 0.7], [0.8, 0.9, 1.0], [1, 1, 1], [0.7, 0.8, 1.0]], n)
    for x, y, br, t in zip(sx, sy, b, tint):
        img[y, x] += np.array(t) * min(br, 3.0)
    bright = b > 0.5
    halo = np.zeros(S)
    halo[sy[bright], sx[bright]] = b[bright]
    halo = fft_blur(halo, 2.5) * 30
    img += np.clip(halo, 0, 2)[..., None] * np.array([0.9, 0.95, 1.0])
    # Planet: big disc low on the right, lit from the upper left; thin bright atmosphere rim.
    cx, cy, r = W * 0.5, H * 1.3, H * 0.8
    d = np.sqrt((xx - cx) ** 2 + (yy - cy) ** 2)
    inside = d < r
    nx, ny = (xx - cx) / r, (yy - cy) / r
    nz = np.sqrt(np.clip(1 - nx ** 2 - ny ** 2, 0, 1))
    L = np.array([-0.45, -0.8, 0.4])
    L /= np.linalg.norm(L)
    lam = np.clip(nx * L[0] + ny * L[1] + nz * L[2], 0, 1)
    surf = fbm(S, 40, 6, stretch=(0.3, 1.0))
    clouds = np.clip((fbm(S, 70, 6, stretch=(0.3, 1.0)) - 0.52) * 2.2, 0, 0.85)
    ground = np.stack([0.03 + 0.10 * surf, 0.08 + 0.12 * surf, 0.16 + 0.12 * surf], -1)
    planet = ground * (1 - clouds[..., None]) + clouds[..., None] * 0.75
    planet *= (lam ** 1.2)[..., None]
    img = np.where(inside[..., None], planet * 1.1, img)
    rim = np.exp(-((d - r) / (H * 0.012)) ** 2) * np.clip(lam * 1.5 + 0.15 + (np.clip(-(nx * L[0] + ny * L[1]), 0, 1)) * 0.6, 0, 1.5)
    img += rim[..., None] * np.array([0.35, 0.6, 1.0])
    img = 1 - np.exp(-img * 1.6)  # gentle tone curve so stars don't hard-clip
    save_rgb("Space_Backdrop.png", to8(img))
    print("wrote Space_Backdrop")


def screens():
    """Emissive UI for consoles and displays: 1m tiles of readouts (greyscale,
    tinted by the material). Abstract data, not real text, so tiling seams don't read."""
    W = H = 1024
    for name, kind in (("Screen_Readout", 0), ("Screen_Glyphs", 1)):
        img = Image.new("RGB", (W, H), (6, 6, 6))
        d = ImageDraw.Draw(img)
        for x in range(0, W, 64):
            d.line([(x, 0), (x, H)], fill=(28, 28, 28))
        for y in range(0, H, 64):
            d.line([(0, y), (W, y)], fill=(28, 28, 28))
        f = font(FONT_MONO, 34)
        if kind == 0:
            # bar graphs, a trace, and rows of numbers
            for i in range(14):
                hgt = int(rng.integers(40, 300))
                d.rectangle([40 + i * 34, 360 - hgt, 40 + i * 34 + 22, 360], fill=(190, 190, 190) if i % 4 else (255, 255, 255))
            pts = [(540 + i * 8, 200 + int(90 * math.sin(i * 0.25) * math.exp(-i / 60.0))) for i in range(56)]
            d.line(pts, fill=(255, 255, 255), width=4)
            for r in range(12):
                txt = "  ".join(f"{int(v):04X}" for v in rng.integers(0, 65535, 5))
                d.text((40, 430 + r * 46), txt, font=f, fill=(150, 150, 150) if r % 3 else (240, 240, 240))
        else:
            # a 6x5 grid of block glyphs with one highlighted row
            for gy in range(5):
                for gx in range(6):
                    x0, y0 = 70 + gx * 150, 80 + gy * 180
                    bright = 255 if gy == 2 else 130
                    d.rectangle([x0, y0, x0 + 110, y0 + 140], outline=(bright,) * 3, width=5)
                    cells = rng.integers(0, 2, (4, 3))
                    for cy in range(4):
                        for cx in range(3):
                            if cells[cy, cx]:
                                d.rectangle([x0 + 14 + cx * 30, y0 + 14 + cy * 30, x0 + 38 + cx * 30, y0 + 38 + cy * 30], fill=(bright,) * 3)
        a = np.asarray(img).astype(float)
        a *= (0.85 + 0.15 * (np.arange(H)[:, None, None] % 4 < 2))  # scanlines
        save_rgb(f"{name}.png", a)
    print("wrote screens")


# ------------------------------------------------------------ decals

def font(path, size):
    return ImageFont.truetype(path, size)


def condensed_text(img, xy, text, fnt, fill, squeeze=0.78, max_w=None, max_h=None):
    """Draw text horizontally squeezed -- a condensed industrial face from a normal one.
    xy is the top-left of the ink (not the font's line box). Shrinks to fit max_w/max_h."""
    bbox = fnt.getbbox(text)
    tw, th = bbox[2] - bbox[0] + 4, bbox[3] - bbox[1] + 4
    layer = Image.new("RGBA", (tw, th), (0, 0, 0, 0))
    ImageDraw.Draw(layer).text((-bbox[0] + 2, -bbox[1] + 2), text, font=fnt, fill=fill)
    w2, h2 = tw * squeeze, th
    k = 1.0
    if max_w:
        k = min(k, max_w / w2)
    if max_h:
        k = min(k, max_h / h2)
    layer = layer.resize((max(1, int(w2 * k)), max(1, int(h2 * k))), Image.LANCZOS)
    img.alpha_composite(layer, (int(xy[0]), int(xy[1])))
    return layer.size


def weather(img, amount=0.5, seed_scale=30):
    """Chip and fade painted graphics so they read as paint on metal, not stickers."""
    a = np.asarray(img).astype(float)
    h, w = a.shape[:2]
    n = fbm((h, w), seed_scale, 5)
    chips = fbm((h, w), 4, 3)
    keep = np.clip((n - amount * 0.45) * 3 + 0.4, 0, 1) * np.where(chips > 0.72, 0.15, 1.0)
    a[..., 3] *= np.clip(keep * 0.92 + 0.08, 0, 1)
    return Image.fromarray(a.clip(0, 255).astype(np.uint8), "RGBA")


SECTIONS = {
    "A": ("CREW STAGING", "01", (255, 132, 24)),
    "B": ("COOLANT PLANT", "02", (24, 220, 200)),
    "C": ("DATA CORE", "03", (70, 130, 255)),
    "D": ("SAFETY INTERLOCK", "04", (255, 48, 36)),
    "E": ("EVAC / EXTRACTION", "05", (90, 255, 110)),
}


def section_wall_graphic(letter, label, num, colour):
    """Big painted wayfinding block: a solid colour field with an oversized
    sector letter knocked out, plus a ruled info column. 2:1, 4m x 2m on the wall."""
    W, H = 2048, 1024
    img = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    d = ImageDraw.Draw(img)
    col = colour + (255,)
    ink = (14, 15, 17, 255)
    white = (232, 234, 236, 255)
    # Dark enamel backing so the white type reads on light hull panels, colour field on the left 40%.
    d.rectangle([0, 0, W, H], fill=(22, 24, 27, 255))
    d.rectangle([0, 0, int(W * 0.40), H], fill=col)
    # Oversized letter in ink inside the field.
    f = font(FONT_BLACK, 980)
    condensed_text(img, (int(W * 0.045), int(H * 0.08)), letter, f, ink, squeeze=0.9, max_w=W * 0.31, max_h=H * 0.84)
    # Info column.
    x = int(W * 0.44)
    d.rectangle([x, 60, W - 40, 76], fill=white)
    condensed_text(img, (x, 110), "SECTOR", font(FONT_BOLD, 90), white, 0.8)
    condensed_text(img, (x, 200), f"{letter}-{num}", font(FONT_BLACK, 330), white, 0.78)
    d.rectangle([x, 560, W - 40, 568], fill=white)
    condensed_text(img, (x, 590), label, font(FONT_BLACK, 120), col, 0.74, max_w=W - x - 40)
    condensed_text(img, (x, 740), f"DECK 3  //  FRAME {int(num) * 24:03d}-{int(num) * 24 + 23:03d}", font(FONT_MONO, 52), white, 0.9)
    condensed_text(img, (x, 810), "PRESSURE CLASS II  /  CREW ACCESS", font(FONT_MONO, 52), white, 0.9)
    # Tick ruler at the bottom.
    for i in range(0, W - x - 40, 24):
        d.rectangle([x + i, 930 - (30 if i % 120 == 0 else 12), x + i + 4, 930], fill=white)
    d.rectangle([x, 930, W - 40, 938], fill=white)
    return weather(img, 0.35)


def hazard_band():
    """Yellow/black diagonal band, 8:1 (4m x 0.5m)."""
    W, H = 2048, 256
    img = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    d = ImageDraw.Draw(img)
    yellow = (238, 178, 18, 255)
    black = (16, 16, 16, 255)
    d.rectangle([0, 0, W, H], fill=yellow)
    step = 128
    for x in range(-H, W + H, step * 2):
        d.polygon([(x, H), (x + step, H), (x + step + H, 0), (x + H, 0)], fill=black)
    return weather(img, 0.55, 20)


def floor_arrow(text, colour):
    """Painted floor wayfinding: a chevron arrow and a destination, 1:2 (1m x 2m), pointing +V."""
    W, H = 512, 1024
    img = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    d = ImageDraw.Draw(img)
    col = colour + (255,)
    for k in range(3):
        y = 120 + k * 110
        d.polygon([(W / 2, y), (W - 60, y + 140), (W - 130, y + 140), (W / 2, y + 60), (130, y + 140), (60, y + 140)], fill=col)
    # Text runs along the arrow, read from behind (rotated so it reads walking +V).
    condensed_text(img, (40, 660), text, font(FONT_BLACK, 150), col, 0.75, max_w=W - 80)
    return weather(img, 0.6, 15)


def door_label(top, bottom, colour):
    """Stencil label above a doorway, 4:1 (2.4m x 0.6m)."""
    W, H = 2048, 512
    img = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    d = ImageDraw.Draw(img)
    col = colour + (255,)
    white = (232, 234, 236, 255)
    ink = (14, 15, 17, 235)
    d.rectangle([0, 0, W, H], fill=ink)
    d.rectangle([0, 0, 40, H], fill=col)
    d.rectangle([W - 40, 0, W, H], fill=col)
    condensed_text(img, (90, 40), top, font(FONT_BLACK, 250), white, 0.72, max_w=W - 180)
    condensed_text(img, (95, 350), bottom, font(FONT_MONO, 100), col, 0.85, max_w=W - 190)
    return weather(img, 0.3, 25)


def frame_number(n):
    """Small stencilled frame ID for corridor ribs, 2:1."""
    W, H = 512, 256
    img = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    d = ImageDraw.Draw(img)
    white = (230, 232, 235, 255)
    d.rectangle([0, 0, W, 18], fill=white)
    condensed_text(img, (10, 40), f"FR {n:03d}", font(FONT_BLACK, 150), white, 0.75)
    return weather(img, 0.4, 10)


def warning_plate(title, line, colour):
    """Small square warning placard, 1:1 (0.6m)."""
    W = H = 1024
    img = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    d = ImageDraw.Draw(img)
    col = colour + (255,)
    ink = (16, 16, 18, 255)
    d.rectangle([0, 0, W, H], fill=(225, 226, 228, 255))
    d.rectangle([0, 0, W, 300], fill=col)
    d.polygon([(W / 2, 40), (W / 2 + 140, 260), (W / 2 - 140, 260)], fill=ink)
    d.polygon([(W / 2, 95), (W / 2 + 95, 235), (W / 2 - 95, 235)], fill=col)
    d.rectangle([W / 2 - 10, 130, W / 2 + 10, 200], fill=ink)
    d.rectangle([W / 2 - 10, 210, W / 2 + 10, 228], fill=ink)
    condensed_text(img, (60, 340), title, font(FONT_BLACK, 190), ink, 0.7)
    y = 590
    for part in line.split("|"):
        condensed_text(img, (64, y), part, font(FONT_MONO, 70), ink, 0.85)
        y += 95
    return weather(img, 0.25, 20)


def decals():
    for letter, (label, num, colour) in SECTIONS.items():
        section_wall_graphic(letter, label, num, colour).save(os.path.join(OUT, f"decal_sector_{letter}.png"), optimize=True)
        nxt = chr(ord(letter) + 1)
        if nxt in SECTIONS:
            floor_arrow(f"SECTOR {nxt}", SECTIONS[nxt][2]).save(os.path.join(OUT, f"decal_floor_to_{nxt}.png"), optimize=True)
            door_label(f"TO SECTOR {nxt}", f"PRESSURE DOOR {num}  //  CYCLE BEFORE ENTRY", colour).save(
                os.path.join(OUT, f"decal_door_{letter}{nxt}.png"), optimize=True)
    hazard_band().save(os.path.join(OUT, "decal_hazard_band.png"), optimize=True)
    for n in range(1, 9):
        frame_number(n * 12).save(os.path.join(OUT, f"decal_frame_{n:02d}.png"), optimize=True)
    warning_plate("CAUTION", "HIGH VOLTAGE|AUTHORISED CREW ONLY|ISOLATE BEFORE SERVICE", (238, 178, 18)).save(os.path.join(OUT, "decal_warn_voltage.png"), optimize=True)
    warning_plate("DANGER", "VACUUM HAZARD|SEAL SUIT BEFORE|OPENING OUTER DOOR", (220, 40, 30)).save(os.path.join(OUT, "decal_warn_vacuum.png"), optimize=True)
    print("wrote decals")


# ---------------------------------------------------------------- grime
# Dirt, leaks and wear projected over the clean kit so no two bays look stamped
# from the same mould. Not tileable: each is a one-off blot with soft edges.

def _smooth(e0, e1, x):
    if np.isscalar(e0) and np.isscalar(e1) and e1 == e0:
        return np.where(x >= e0, 1.0, 0.0) + np.zeros_like(x, dtype=float)
    t = np.clip((x - e0) / (e1 - e0), 0, 1)
    return t * t * (3 - 2 * t)


def _rgba(colour, alpha, jitter=None):
    h, w = alpha.shape
    c = np.ones((h, w, 3)) * np.array(colour, float)
    if jitter is not None:
        c *= (0.75 + 0.5 * jitter)[..., None]
    a = np.dstack([c, np.clip(alpha, 0, 1) * 255])
    return Image.fromarray(a.clip(0, 255).astype(np.uint8), "RGBA")


def _edge_fade(h, w, mx, my):
    y = np.linspace(0, 1, h)[:, None]
    x = np.linspace(0, 1, w)[None, :]
    return _smooth(0, mx, x) * _smooth(0, mx, 1 - x) * _smooth(0, my, y) * _smooth(0, my, 1 - y)


def wall_base_grime(seed):
    """Kicked-up dirt and damp along the foot of a wall, 4m x 1m. Row 0 is the top."""
    global rng
    rng = np.random.default_rng(seed)
    h, w = 256, 1024
    up = 1 - np.linspace(0, 1, h)[:, None]           # 0 at the floor, 1 at the top edge
    reach = 0.25 + 0.55 * noise((1, w), 60)[0] ** 1.5  # how high the dirt climbs along the run
    body = 1 - _smooth(reach * 0.4, reach, up)
    blot = fbm((h, w), 40, 5)
    # drips running down from the tide line
    drips = noise((1, w), 14)[0]
    drips = _smooth(0.7, 0.95, drips)[None, :] * _smooth(reach + 0.25, reach - 0.05, up) * (1 - up * 0.5)
    alpha = (body * (0.35 + 0.75 * blot) + drips * 0.3 * blot) * _edge_fade(h, w, 0.12, 0.0)
    return _rgba((78, 64, 46), np.clip(alpha * 1.1, 0, 0.95), fbm((h, w), 20, 4))


def leak_streak(seed, colour):
    """A stain running down a wall from a seam or bolt, 0.5m x 2m."""
    global rng
    rng = np.random.default_rng(seed)
    h, w = 1024, 256
    y = np.linspace(0, 1, h)[:, None]
    x = np.linspace(-1, 1, w)[None, :]
    # a few rivulets, each wandering a little and fading at its own length
    alpha = np.zeros((h, w))
    for _ in range(rng.integers(3, 7)):
        x0 = rng.normal(0, 0.18)
        wander = (noise((h, 1), 90)[:, 0][:, None] - 0.5) * 0.25
        width = rng.uniform(0.08, 0.3) * (1 - 0.5 * y)
        length = rng.uniform(0.35, 1.0)
        r = np.exp(-((x - x0 - wander * y) / width) ** 2)
        alpha = np.maximum(alpha, r * (1 - _smooth(length * 0.5, length, y)) * rng.uniform(0.5, 1.0))
    source = np.exp(-((x / 0.35) ** 2) - ((y - 0.02) / 0.05) ** 2)  # the crust where it comes out
    alpha = np.maximum(alpha, source) * (0.55 + 0.6 * fbm((h, w), 30, 4))
    return _rgba(colour, alpha * _edge_fade(h, w, 0.05, 0.02) * 0.9, fbm((h, w), 25, 4))


def floor_stain(seed, colour, strength=0.85):
    """An irregular blot: spilled oil, coolant residue, ground-in dirt."""
    global rng
    rng = np.random.default_rng(seed)
    n = 512
    y, x = np.mgrid[-1:1:n * 1j, -1:1:n * 1j]
    rad = np.sqrt(x * x + y * y) + (fbm((n, n), 60, 5) - 0.5) * 0.9
    alpha = 1 - _smooth(0.25, 0.85, rad)
    alpha *= 0.4 + 0.8 * fbm((n, n), 18, 5)
    # a darker rim where a spill dried
    alpha += np.exp(-((rad - 0.55) / 0.08) ** 2) * 0.12 * fbm((n, n), 25, 3)
    return _rgba(colour, alpha * _edge_fade(n, n, 0.1, 0.1) * strength, fbm((n, n), 30, 4))


def puddle(seed):
    """Standing water. Mostly carried by the high-smoothness decal material."""
    global rng
    rng = np.random.default_rng(seed)
    n = 512
    y, x = np.mgrid[-1:1:n * 1j, -1:1:n * 1j]
    rad = np.sqrt((x * 1.0) ** 2 + (y * 1.6) ** 2) + (fbm((n, n), 50, 5) - 0.5) * 0.7
    alpha = 1 - _smooth(0.45, 0.6, rad)
    return _rgba((22, 24, 24), alpha * 0.7 * _edge_fade(n, n, 0.08, 0.08))


def scorch(seed):
    global rng
    rng = np.random.default_rng(seed)
    n = 512
    y, x = np.mgrid[-1:1:n * 1j, -1:1:n * 1j]
    ang = np.arctan2(y, x)
    rays = 0.85 + 0.15 * np.sin(ang * 5 + 6 * fbm((n, n), 60, 3)) * fbm((n, n), 40, 3)
    rad = np.sqrt(x * x + y * y) / rays + (fbm((n, n), 30, 5) - 0.5) * 0.6
    alpha = 1 - _smooth(0.15, 0.8, rad)
    soot = _smooth(0.6, 0.0, rad)
    img = np.dstack([np.full((n, n), 50.0) * (1 - soot) + 8 * soot,
                     np.full((n, n), 38.0) * (1 - soot) + 7 * soot,
                     np.full((n, n), 26.0) * (1 - soot) + 6 * soot,
                     np.clip(alpha * _edge_fade(n, n, 0.08, 0.08), 0, 1) * 235])
    return Image.fromarray(img.clip(0, 255).astype(np.uint8), "RGBA")


def wear_path(seed):
    """Boots wearing the paint off the deck between doors: lighter, streaky along the path. 2m x 8m."""
    global rng
    rng = np.random.default_rng(seed)
    h, w = 1024, 256
    x = np.linspace(-1, 1, w)[None, :]
    wander = (noise((h, 1), 120)[:, 0][:, None] - 0.5) * 0.5
    core = np.exp(-((x - wander) / 0.45) ** 2)
    streaks = fbm((h, w), 12, 4, stretch=(0.15, 1.0))
    alpha = core * (0.3 + 0.9 * streaks) * _edge_fade(h, w, 0.2, 0.08)
    return _rgba((150, 148, 140), alpha * 0.6, streaks)


def wall_wash(seed):
    """Big soft discolouration for upper wall panels: smoke, damp, years of handling. 3m x 1.5m."""
    global rng
    rng = np.random.default_rng(seed)
    h, w = 512, 1024
    big = fbm((h, w), 110, 4)
    fine = fbm((h, w), 14, 4)
    alpha = _smooth(0.34, 0.68, big) * (0.45 + 0.7 * fine)
    # damp collects low and drains in faint vertical runs
    runs = fbm((h, w), 10, 3, stretch=(0.08, 1.0))
    alpha = alpha * (0.7 + 0.5 * runs)
    return _rgba((46, 40, 32), np.clip(alpha, 0, 1) * 0.85 * _edge_fade(h, w, 0.25, 0.25), fine)


def grime():
    jobs = []
    for i in range(3):
        jobs.append((f"grime_wash_{i}", wall_wash(980 + i)))
    for i in range(3):
        jobs.append((f"grime_wallbase_{i}", wall_base_grime(900 + i)))
    for i in range(4):
        jobs.append((f"grime_rust_{i}", leak_streak(910 + i, (112, 58, 26))))
        jobs.append((f"grime_damp_{i}", leak_streak(920 + i, (34, 34, 30))))
    for i in range(4):
        jobs.append((f"grime_stain_{i}", floor_stain(930 + i, (26, 22, 17))))
    jobs.append(("grime_oil_0", floor_stain(940, (8, 8, 9), 0.95)))
    jobs.append(("grime_coolant_0", floor_stain(941, (40, 70, 62), 0.6)))
    for i in range(2):
        jobs.append((f"grime_puddle_{i}", puddle(950 + i)))
    jobs.append(("grime_scorch_0", scorch(960)))
    jobs.append(("grime_wear_0", wear_path(970)))
    for name, img in jobs:
        img.save(os.path.join(OUT, f"decal_{name}.png"), optimize=True)
    print("wrote", len(jobs), "grime decals")


# ---------------------------------------------------------------- damage
# Replacement panels in mismatched paint, dents and scratches (normal-map decals).

def patch_panel(seed, colour, bare=False):
    """A panel swapped out at some point and painted whatever was in the locker. 1m x 0.62m."""
    global rng
    rng = np.random.default_rng(seed)
    h, w = 160, 256
    y = np.linspace(0, 1, h)[:, None]
    x = np.linspace(0, 1, w)[None, :]
    tone = fbm((h, w), 30, 5)
    c = np.ones((h, w, 3)) * np.array(colour, float) * (0.82 + 0.3 * tone)[..., None]
    if bare:
        brushed = fbm((h, w), 8, 3, stretch=(1.0, 0.05))
        c *= (0.85 + 0.3 * brushed)[..., None]
    # darker overspray at the edges, where the roller didn't reach
    edge = 1 - _smooth(0, 0.06, x) * _smooth(0, 0.06, 1 - x) * _smooth(0, 0.08, y) * _smooth(0, 0.08, 1 - y)
    c *= (1 - 0.35 * edge)[..., None]
    alpha = np.full((h, w), 0.9)
    img = Image.fromarray(np.dstack([c, alpha * 255]).clip(0, 255).astype(np.uint8), "RGBA")
    return weather(img, 0.25 if not bare else 0.1, 25)


def _height_decal(height, mask, strength, name):
    n = normal_from_height(height, strength)
    Image.fromarray(n, "RGB").save(os.path.join(OUT, f"decal_{name}_Normal.png"), optimize=True)
    # albedo carries only the opacity; colour is a faint darkening in case albedo is ever enabled
    a = np.dstack([np.full(mask.shape + (3,), 40.0), np.clip(mask, 0, 1) * 255])
    Image.fromarray(a.clip(0, 255).astype(np.uint8), "RGBA").save(os.path.join(OUT, f"decal_{name}.png"), optimize=True)


def dent(seed):
    global rng
    rng = np.random.default_rng(seed)
    n = 512
    yy, xx = np.mgrid[-1:1:n * 1j, -1:1:n * 1j]
    h = np.zeros((n, n))
    for _ in range(rng.integers(2, 5)):
        cx, cy = rng.normal(0, 0.25, 2)
        rx, ry = rng.uniform(0.15, 0.4, 2)
        h -= np.exp(-(((xx - cx) / rx) ** 2 + ((yy - cy) / ry) ** 2)) * rng.uniform(0.6, 1.0)
    # a crease where the plate folded
    ang = rng.uniform(0, np.pi)
    d = xx * np.cos(ang) + yy * np.sin(ang)
    h -= np.exp(-(d / 0.03) ** 2) * np.exp(-((xx * np.sin(ang) - yy * np.cos(ang)) / 0.45) ** 2) * 0.5
    h += (fbm((n, n), 6, 3) - 0.5) * 0.05
    mask = (1 - _smooth(0.55, 0.95, np.sqrt(xx * xx + yy * yy))) * 0.9
    _height_decal(h * 6, mask, 6.0, f"dent_{seed % 10}")


def scratches(seed):
    global rng
    rng = np.random.default_rng(seed)
    n = 512
    yy, xx = np.mgrid[0:1:n * 1j, 0:1:n * 1j]
    h = np.zeros((n, n))
    bright = np.zeros((n, n))
    for _ in range(rng.integers(12, 30)):
        x0, y0 = rng.uniform(0.1, 0.9, 2)
        ang = rng.normal(0.15, 0.35)  # mostly horizontal: carts and boots along the wall
        L = rng.uniform(0.08, 0.5)
        dx, dy = np.cos(ang), np.sin(ang)
        t = np.clip((xx - x0) * dx + (yy - y0) * dy, 0, L)
        dist = np.hypot(xx - (x0 + t * dx), yy - (y0 + t * dy))
        line = np.exp(-(dist / rng.uniform(0.0015, 0.004)) ** 2)
        h -= line
        bright = np.maximum(bright, line)
    mask = np.clip(bright * 1.2, 0, 1) * _edge_fade(n, n, 0.1, 0.1)
    _height_decal(h * 2, mask, 3.0, f"scratch_{seed % 10}")


def damage():
    for i, (col, bare) in enumerate([((118, 64, 48), False), ((92, 100, 86), False), ((62, 64, 68), False),
                                      ((156, 156, 152), True), ((150, 128, 70), False)]):
        patch_panel(990 + i, col, bare).save(os.path.join(OUT, f"decal_patch_{i}.png"), optimize=True)
    for i in range(3):
        dent(1000 + i)
    for i in range(2):
        scratches(1010 + i)
    # the void behind a ceiling panel that dropped: near-black with a soft lip
    global rng
    rng = np.random.default_rng(1020)
    h, w = 160, 256
    lip = _smooth(0, 0.08, np.linspace(0, 1, w))[None, :] * _smooth(0, 0.08, np.linspace(1, 0, w))[None, :]
    lip = lip * _smooth(0, 0.12, np.linspace(0, 1, h))[:, None] * _smooth(0, 0.12, np.linspace(1, 0, h))[:, None]
    c = 6 + 14 * fbm((h, w), 20, 3)
    Image.fromarray(np.dstack([c, c, c * 1.05, (0.75 + 0.25 * lip) * 255]).clip(0, 255).astype(np.uint8), "RGBA").save(
        os.path.join(OUT, "decal_hole_0.png"), optimize=True)
    print("wrote damage decals")


# ---------------------------------------------------------------- crashed-planet variant
# Moss and mud decals cut from the Poly Haven scans, a planet backdrop for the viewports,
# and a ripple normal for standing water.

PH_TEX = os.path.join(os.path.dirname(__file__), "..", "unity", "HullBreach", "Assets", "Art", "ThirdParty", "PolyHaven", "Textures")


def _scan_rgb(name, n):
    im = Image.open(os.path.join(PH_TEX, name, f"{name}_diff_1k.jpg")).convert("RGB").resize((n, n), Image.LANCZOS)
    return np.asarray(im).astype(float)


def moss_decal(seed, scan, n=512, stretch=(1.0, 1.0), wall=False):
    """Moss colonising a surface: the scan's green, masked by a ragged growth front."""
    global rng
    rng = np.random.default_rng(seed)
    rgb = _scan_rgb(scan, n)
    r, g, b = rgb[..., 0], rgb[..., 1], rgb[..., 2]
    green = np.clip((g - np.maximum(r, b) * 0.9) / 40.0 + 0.35, 0, 1)
    y, x = np.mgrid[-1:1:n * 1j, -1:1:n * 1j]
    if wall:
        # climbs from the bottom edge and thins out going up
        up = (y + 1) / 2  # 0 top, 1 bottom
        front = up + (fbm((n, n), 50, 5) - 0.5) * 0.9
        side = np.abs(x) + (fbm((n, n), 40, 4) - 0.5) * 0.5
        body = _smooth(0.35, 0.75, front) * (1 - _smooth(0.55, 0.95, side))
    else:
        rad = np.sqrt((x / stretch[1]) ** 2 + (y / stretch[0]) ** 2) + (fbm((n, n), 55, 5) - 0.5) * 0.8
        body = 1 - _smooth(0.3, 0.8, rad)
    clumps = _smooth(0.35, 0.6, fbm((n, n), 14, 4))
    alpha = np.clip(body * (0.6 + 0.6 * clumps) * (0.65 + 0.5 * green) * 1.2, 0, 1) * _edge_fade(n, n, 0.06, 0.06)
    col = rgb * np.array([0.8, 1.04, 0.68])  # damp living green, not grey lichen and not neon
    return Image.fromarray(np.dstack([col, np.clip(alpha, 0, 1) * 255]).clip(0, 255).astype(np.uint8), "RGBA")


def mud_decal(seed, n=512):
    global rng
    rng = np.random.default_rng(seed)
    rgb = _scan_rgb("mud_forest", n) * 0.8
    y, x = np.mgrid[-1:1:n * 1j, -1:1:n * 1j]
    rad = np.sqrt(x * x + (y * 1.3) ** 2) + (fbm((n, n), 45, 5) - 0.5) * 0.9
    alpha = (1 - _smooth(0.3, 0.85, rad)) * (0.6 + 0.4 * fbm((n, n), 12, 3))
    return Image.fromarray(np.dstack([rgb, np.clip(alpha, 0, 1) * 245 * _edge_fade(n, n, 0.06, 0.06)]).clip(0, 255).astype(np.uint8), "RGBA")


def planet_backdrop():
    """The view out of a viewport after the crash: hazy alien dusk over broken ground,
    horizon tilted because the ship came down at an angle."""
    global rng
    rng = np.random.default_rng(1100)
    W, H = 2048, 1024
    y, x = np.mgrid[0:1:H * 1j, 0:1:W * 1j]
    tilt = (x - 0.5) * 0.11  # ~6 degrees
    yy = y - tilt
    sky_top, sky_low = np.array([22, 38, 44.0]), np.array([196, 150, 98.0])
    t = np.clip(yy / 0.55, 0, 1) ** 1.6
    img = sky_top * (1 - t[..., None]) + sky_low * t[..., None]
    # banded haze and a big pale moon
    img += (fbm((H, W), 40, 4, stretch=(0.4, 4.0)) - 0.5)[..., None] * 22
    mx, my = 0.72, 0.2
    d = np.sqrt(((x - mx) * 2) ** 2 + (y - my) ** 2)
    img = img * (1 - _smooth(0.055, 0.05, d)[..., None]) + np.array([228, 222, 200.0]) * _smooth(0.055, 0.05, d)[..., None]
    img += np.array([90, 70, 40.0]) * np.exp(-(d / 0.16) ** 2)[..., None] * 0.5
    # three ridgelines, fading into the haze with distance
    for i, (base, amp, col, fade) in enumerate([(0.5, 0.05, (110, 92, 72), 0.55), (0.58, 0.08, (62, 58, 48), 0.3), (0.7, 0.1, (24, 28, 22), 0.0)]):
        ridge = base + (noise((1, W), 90 - i * 25)[0] - 0.5) * amp * 2 + (noise((1, W), 12)[0] - 0.5) * amp * 0.4
        mask = _smooth(-0.004, 0.004, yy - ridge[None, :])
        layer = np.array(col, float) * (1 - fade) + sky_low * fade
        tex = (0.85 + 0.3 * fbm((H, W), 18 - i * 4, 4))[..., None]
        img = img * (1 - mask[..., None]) + layer * tex * mask[..., None]
    # dark spiky growth along the nearest ground
    growth = _smooth(0.78, 0.82, yy + (noise((1, W), 2.5)[0][None, :] - 0.3) * 0.12)
    img = img * (1 - growth[..., None] * 0.7)
    Image.fromarray(img.clip(0, 255).astype(np.uint8), "RGB").save(os.path.join(OUT, "Planet_Backdrop.png"), optimize=True)


def water_normal():
    """Tileable ripple normal for standing water (512, ~1m tile)."""
    global rng
    rng = np.random.default_rng(1110)
    h = fbm((512, 512), 18, 4) * 0.7 + fbm((512, 512), 5, 3) * 0.3
    Image.fromarray(normal_from_height(h * 8, 4.0), "RGB").save(os.path.join(OUT, "Water_Normal.png"), optimize=True)


def crash():
    for i, scan in enumerate(["mossy_rock", "lichen_rock", "rock_pitted_mossy"]):
        moss_decal(1200 + i, scan, wall=True).save(os.path.join(OUT, f"decal_moss_wall_{i}.png"), optimize=True)
        moss_decal(1210 + i, scan, stretch=(1.0, 1.4)).save(os.path.join(OUT, f"decal_moss_floor_{i}.png"), optimize=True)
    for i in range(2):
        mud_decal(1220 + i).save(os.path.join(OUT, f"decal_mud_{i}.png"), optimize=True)
    planet_backdrop()
    water_normal()
    print("wrote crash-variant textures")


# ---------------------------------------------------------------- paint wear
# Paint chipped back to bare metal (rust rims) for stripes, corners and frames, and big
# soft tonal patches so no two stretches of deck are the same colour.

def chips(seed, w=512, h=256, density=1.0):
    global rng
    rng = np.random.default_rng(seed)
    y, x = np.mgrid[-1:1:h * 1j, -1:1:w * 1j]
    env = 1 - _smooth(0.35, 0.95, np.sqrt(x * x + y * y) + (fbm((h, w), 60, 4) - 0.5) * 0.7)
    grain = fbm((h, w), 3.2, 3) * 0.75 + fbm((h, w), 14, 3) * 0.25
    t = 0.64 - 0.17 * env * density
    mask = _smooth(t, t + 0.02, grain)
    rim = np.clip(fft_blur(mask, 1.4) * 1.9 - mask, 0, 1)
    metal = np.array([112, 110, 106.0]) * (0.75 + 0.45 * fbm((h, w), 20, 3))[..., None]
    rust = np.array([96, 50, 24.0]) * (0.6 + 0.6 * fbm((h, w), 9, 3))[..., None]
    # older chips have rusted right through
    old = _smooth(0.55, 0.7, fbm((h, w), 30, 3))[..., None]
    metal = metal * (1 - old * 0.7) + rust * old * 0.7
    col = metal * mask[..., None] + rust * (1 - mask[..., None])
    alpha = np.clip(mask + rim * 0.85, 0, 1) * _edge_fade(h, w, 0.04, 0.04)
    return Image.fromarray(np.dstack([col, alpha * 255]).clip(0, 255).astype(np.uint8), "RGBA")


def floor_tone(seed, colour, strength):
    global rng
    rng = np.random.default_rng(seed)
    n = 512
    y, x = np.mgrid[-1:1:n * 1j, -1:1:n * 1j]
    blot = _smooth(0.38, 0.72, fbm((n, n), 70, 4)) * (1 - _smooth(0.5, 1.0, np.sqrt(x * x + y * y)))
    alpha = blot * strength * (0.7 + 0.3 * fbm((n, n), 10, 3))
    return _rgba(colour, alpha, jitter=fbm((n, n), 25, 3))


def paint_wear():
    jobs = []
    for i in range(3):
        jobs.append((f"chips_band_{i}", chips(1300 + i, 512, 128)))
        jobs.append((f"chips_edge_{i}", chips(1310 + i, 128, 512, density=1.2)))
        jobs.append((f"chips_patch_{i}", chips(1320 + i, 256, 256, density=0.8)))
    jobs.append(("tone_rust_0", floor_tone(1330, (74, 50, 30), 0.5)))
    jobs.append(("tone_rust_1", floor_tone(1331, (60, 44, 30), 0.45)))
    jobs.append(("tone_worn_0", floor_tone(1332, (120, 122, 120), 0.32)))
    jobs.append(("tone_worn_1", floor_tone(1333, (104, 104, 98), 0.3)))
    jobs.append(("tone_dark_0", floor_tone(1334, (14, 14, 13), 0.5)))
    for name, img in jobs:
        img.save(os.path.join(OUT, f"decal_{name}.png"), optimize=True)
    print("wrote", len(jobs), "paint wear decals")


# ---------------------------------------------------------------- traces
# Signs that people were here and time passed: boot prints through settled dust, dust on
# top of things, soot above the lamps, and paper on the deck.

def _boot(h, w, cx, cy, ang, length, left):
    """Mask of one boot print (sole + heel with tread bars), centre cx,cy in px, angle in rad."""
    y, x = np.mgrid[0:h, 0:w].astype(float)
    dx, dy = x - cx, y - cy
    c, s = math.cos(ang), math.sin(ang)
    u = dx * c + dy * s      # along the foot (toe is +)
    v = -dx * s + dy * c     # across
    v = -v if left else v
    L = length
    sole = ((u - 0.18 * L) / (0.32 * L)) ** 2 + ((v - 0.03 * L) / (0.17 * L)) ** 2 < 1
    heel = ((u + 0.3 * L) / (0.17 * L)) ** 2 + (v / 0.14 / L) ** 2 < 1
    tread = (np.sin(u / L * 40) > -0.3)
    return ((sole | heel) & tread).astype(float)


def footprints(seed):
    """4m x 1m strip of settled dust with a walked trail through it. Row 0 is the far end."""
    global rng
    rng = np.random.default_rng(seed)
    h, w = 1024, 256   # 256 px per metre
    dust = _smooth(0.25, 0.7, fbm((h, w), 40, 4)) * 0.4 + 0.42
    y, x = np.mgrid[0:1:h * 1j, 0:1:w * 1j]
    side = np.abs(x - 0.5) * 2 + (fbm((h, w), 30, 3) - 0.5) * 0.5
    dust *= 1 - _smooth(0.35, 0.95, side)  # thins out either side of the path, raggedly
    dust *= _smooth(0.0, 0.06, y) * _smooth(0.0, 0.06, 1 - y)
    prints = np.zeros((h, w))
    stride = 0.72 * 256
    py = 40.0
    left = True
    drift = rng.uniform(-0.05, 0.05)
    while py < h - 40:
        cx = w / 2 + (-0.09 if left else 0.09) * 256 + rng.normal(0, 4) + drift * py
        ang = -math.pi / 2 + rng.normal(0, 0.08) + (0.1 if left else -0.1)
        prints = np.maximum(prints, _boot(h, w, cx, py, ang, 0.29 * 256, left) * rng.uniform(0.6, 1.0))
        py += stride / 2 + rng.normal(0, 6)
        left = not left
    prints = fft_blur(prints, 1.0)
    # a second, older set half buried
    scuff = _smooth(0.55, 0.8, fbm((h, w), 18, 3)) * _smooth(0.3, 0.5, 1 - np.abs(x - 0.5) * 2)
    alpha = np.clip(dust * (1 - prints * 0.95) * (1 - scuff * 0.5), 0, 1)
    return _rgba((150, 145, 134), alpha, jitter=fbm((h, w), 8, 3))


def dust_top(seed):
    global rng
    rng = np.random.default_rng(seed)
    n = 256
    a = (0.45 + 0.4 * fbm((n, n), 20, 4)) * _edge_fade(n, n, 0.18, 0.18)
    # finger swipes and a cleared patch where something was lifted off
    a *= 1 - _smooth(0.72, 0.78, fbm((n, n), 30, 2)) * 0.8
    return _rgba((150, 146, 136), a * 0.9, jitter=fbm((n, n), 6, 2))


def soot_up(seed):
    global rng
    rng = np.random.default_rng(seed)
    n = 512
    y, x = np.mgrid[-1:1:n * 1j, -1:1:n * 1j]
    r = np.sqrt((x / 1.0) ** 2 + (y / 0.55) ** 2) + (fbm((n, n), 50, 4) - 0.5) * 0.5
    a = (1 - _smooth(0.15, 0.95, r)) * (0.55 + 0.45 * fbm((n, n), 12, 3))
    return _rgba((22, 19, 16), a * 0.85)


def papers(seed):
    """A few sheets of paper lying on the deck, some folded, with faint print."""
    global rng
    rng = np.random.default_rng(seed)
    n = 512
    img = np.zeros((n, n, 4))
    for _ in range(rng.integers(2, 5)):
        cx, cy = rng.uniform(140, 372, 2)
        ang = rng.uniform(0, math.pi)
        pw, ph = rng.uniform(70, 95), rng.uniform(95, 125)  # ~A4 at 512px per metre... scaled by decal size
        y, x = np.mgrid[0:n, 0:n].astype(float)
        c, s = math.cos(ang), math.sin(ang)
        u = (x - cx) * c + (y - cy) * s
        v = -(x - cx) * s + (y - cy) * c
        sheet = (np.abs(u) < pw / 2) & (np.abs(v) < ph / 2)
        base = np.array([196, 190, 172.0]) * rng.uniform(0.75, 1.0)
        shade = 1 - 0.12 * (u > rng.uniform(-pw / 4, pw / 4))  # a fold
        lines = ((np.mod(v + ph / 2, 7) < 1.4) & (np.abs(u) < pw / 2 - 9) & (v > -ph / 2 + 14) & (v < ph / 2 - 10)
                 & (fbm((n, n), 3, 2) > 0.35)).astype(float)
        col = base[None, None, :] * shade[..., None] * (1 - 0.45 * lines[..., None])
        dirt = fbm((n, n), 14, 3)
        col *= (0.7 + 0.3 * dirt)[..., None]
        m = sheet[..., None]
        img[..., :3] = img[..., :3] * (1 - m) + col * m
        img[..., 3] = np.maximum(img[..., 3], sheet * 235)
    return Image.fromarray(img.clip(0, 255).astype(np.uint8), "RGBA")


def traces():
    jobs = []
    for i in range(3):
        jobs.append((f"trace_prints_{i}", footprints(1400 + i)))
    for i in range(2):
        jobs.append((f"trace_dust_{i}", dust_top(1410 + i)))
    for i in range(2):
        jobs.append((f"trace_soot_{i}", soot_up(1420 + i)))
    for i in range(3):
        jobs.append((f"trace_papers_{i}", papers(1430 + i)))
    for name, img in jobs:
        img.save(os.path.join(OUT, f"decal_{name}.png"), optimize=True)
    print("wrote", len(jobs), "trace decals")


def main():
    os.makedirs(OUT, exist_ok=True)
    only = sys.argv[1:] or ["hull", "deck", "struct", "grate", "light", "space", "screens", "decals", "grime", "damage", "crash", "paint", "traces"]
    jobs = {"hull": hull_panel, "deck": deck_plate, "struct": structural, "grate": grate, "light": light_panel,
            "space": space_backdrop, "screens": screens, "decals": decals, "grime": grime, "damage": damage, "crash": crash, "paint": paint_wear, "traces": traces}
    for j in only:
        jobs[j]()


if __name__ == "__main__":
    main()
