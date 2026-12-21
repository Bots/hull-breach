#!/usr/bin/env python3
"""Botsone Industries branding: the company that built (and abandoned) the ship.

Logo, ownership stencils, a hull registry plate and two morale posters, all as
RGBA decals in the same weathered house style as the kit's wayfinding (reuses
the helpers in generate_textures.py). Original art, deterministic output.

Outputs to unity/HullBreach/Assets/Art/Generated/ShipKit/decal_botsone_*.png

Usage: python3 tools/generate_branding.py
"""
import math
import os
import sys

import numpy as np
from PIL import Image, ImageDraw

sys.path.insert(0, os.path.dirname(__file__))
import generate_textures as gt  # noqa: E402

OUT = gt.OUT
RED = (196, 48, 40, 255)
INK = (16, 16, 18, 255)
WHITE = (232, 234, 236, 255)
ENAMEL = (22, 24, 27, 255)
SLOGAN = "BUILT TO HOLD"


def hexagon(cx, cy, r):
    return [(cx + r * math.cos(math.radians(60 * i - 90)), cy + r * math.sin(math.radians(60 * i - 90))) for i in range(6)]


def badge(img, cx, cy, r, field, mark):
    """The B1 mark: a hex nut (the company started out making fasteners) with B1 knocked out."""
    d = ImageDraw.Draw(img)
    d.polygon(hexagon(cx, cy, r), fill=field)
    d.polygon(hexagon(cx, cy, r * 0.86), fill=mark)
    d.polygon(hexagon(cx, cy, r * 0.78), fill=field)
    size = int(r * 1.05)
    f = gt.font(gt.FONT_BLACK, size)
    layer = Image.new("RGBA", img.size, (0, 0, 0, 0))
    w = gt.condensed_text(layer, (0, 0), "B1", f, mark, squeeze=0.82, max_w=r * 1.15, max_h=r * 0.9)
    tmp = Image.new("RGBA", img.size, (0, 0, 0, 0))
    gt.condensed_text(tmp, (cx - w[0] / 2, cy - w[1] / 2), "B1", f, mark, squeeze=0.82, max_w=r * 1.15, max_h=r * 0.9)
    img.alpha_composite(tmp)


def logo():
    """Wall logo, 2:1 (3m x 1.5m): badge, wordmark, slogan on dark enamel."""
    W, H = 2048, 1024
    img = Image.new("RGBA", (W, H), ENAMEL)
    d = ImageDraw.Draw(img)
    badge(img, 420, H // 2, 330, RED, WHITE)
    x = 840
    gt.condensed_text(img, (x, 210), "BOTSONE", gt.font(gt.FONT_BLACK, 330), WHITE, 0.74, max_w=W - x - 70)
    d.rectangle([x, 560, W - 70, 576], fill=RED)
    gt.condensed_text(img, (x, 610), "INDUSTRIES", gt.font(gt.FONT_BLACK, 150), RED, 0.8, max_w=W - x - 70)
    gt.condensed_text(img, (x, 800), f"{SLOGAN}  //  EST. 2091", gt.font(gt.FONT_MONO, 64), WHITE, 0.9)
    return gt.weather(img, 0.4)


def stencil():
    """Spray-stencilled ownership notice, 5:1 (2.5m x 0.5m), no backing plate."""
    W, H = 2048, 410
    img = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    d = ImageDraw.Draw(img)
    badge(img, 200, H // 2, 170, (0, 0, 0, 0), WHITE)
    gt.condensed_text(img, (420, 50), "PROPERTY OF BOTSONE INDUSTRIES", gt.font(gt.FONT_BLACK, 170), WHITE, 0.72, max_w=W - 460)
    gt.condensed_text(img, (424, 270), "UNAUTHORISED SALVAGE WILL BE PROSECUTED", gt.font(gt.FONT_MONO, 80), WHITE, 0.9, max_w=W - 460)
    # stencil bridges: thin gaps cut through every glyph, the way a real stencil holds its islands
    a = np.asarray(img).copy()
    for x in range(420, W, 97):
        a[:, x:x + 6, 3] = 0
    return gt.weather(Image.fromarray(a, "RGBA"), 0.55, 18)


def plate():
    """Builder's registry plate by a door, 8:5 (0.48m x 0.3m), riveted."""
    W, H = 1024, 640
    img = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    d = ImageDraw.Draw(img)
    d.rounded_rectangle([0, 0, W - 1, H - 1], 28, fill=(168, 160, 140, 255))
    d.rounded_rectangle([22, 22, W - 23, H - 23], 18, outline=INK, width=6)
    for (x, y) in [(50, 50), (W - 50, 50), (50, H - 50), (W - 50, H - 50)]:
        d.ellipse([x - 16, y - 16, x + 16, y + 16], fill=(120, 112, 96, 255), outline=INK, width=3)
    badge(img, 170, 170, 95, INK, (168, 160, 140, 255))
    gt.condensed_text(img, (300, 90), "BOTSONE INDUSTRIES", gt.font(gt.FONT_BLACK, 120), INK, 0.7, max_w=W - 360)
    gt.condensed_text(img, (304, 215), "ORBITAL YARD 4  //  " + SLOGAN, gt.font(gt.FONT_MONO, 44), INK, 0.9, max_w=W - 360)
    d.rectangle([80, 300, W - 80, 306], fill=INK)
    y = 335
    for line in ["HULL NO.  BN-0471", "CLASS     DEEP SALVAGE TENDER", "LAID DOWN 2094.11  //  CREW 6", "PRESSURE RATED TO 1.4 ATM"]:
        gt.condensed_text(img, (90, y), line, gt.font(gt.FONT_MONO, 58), INK, 0.9, max_w=W - 180)
        y += 66
    return gt.weather(img, 0.2, 14)


def poster(title, lines, footer, accent):
    """Company morale poster, 2:3 (0.6m x 0.9m)."""
    W, H = 1024, 1536
    img = Image.new("RGBA", (W, H), (226, 222, 210, 255))
    d = ImageDraw.Draw(img)
    d.rectangle([0, 0, W, 420], fill=accent)
    badge(img, W // 2, 210, 150, (226, 222, 210, 255), accent)
    y = 480
    for part in title.split("|"):
        sz = gt.condensed_text(img, (60, y), part, gt.font(gt.FONT_BLACK, 200), INK, 0.7, max_w=W - 120)
        y += sz[1] + 20
    d.rectangle([60, y + 10, W - 60, y + 22], fill=accent)
    y += 60
    for part in lines.split("|"):
        gt.condensed_text(img, (64, y), part, gt.font(gt.FONT_MONO, 56), INK, 0.88, max_w=W - 128)
        y += 74
    d.rectangle([0, H - 150, W, H], fill=INK)
    gt.condensed_text(img, (60, H - 118), footer, gt.font(gt.FONT_BOLD, 64), (226, 222, 210, 255), 0.85, max_w=W - 120)
    return gt.weather(img, 0.45, 22)


def main():
    os.makedirs(OUT, exist_ok=True)
    gt.rng = np.random.default_rng(1101)  # weather() draws from the shared rng; fix it so output is stable
    jobs = {
        "decal_botsone_logo": logo(),
        "decal_botsone_stencil": stencil(),
        "decal_botsone_plate": plate(),
        "decal_botsone_poster_safety": poster("SAFETY IS|EVERYONE'S|JOB", "DAYS WITHOUT A|PRESSURE INCIDENT:|  0 0 0", "BOTSONE INDUSTRIES", RED),
        "decal_botsone_poster_hull": poster("A BOTSONE|HULL NEVER|BREAKS", "REPORT ALL HAIRLINE|CRACKS TO YOUR|SHIFT SUPERVISOR", SLOGAN, (52, 58, 66, 255)),
    }
    for name, img in jobs.items():
        img.save(os.path.join(OUT, f"{name}.png"), optimize=True)
    print("wrote", len(jobs), "Botsone decals")


AMBER = (214, 128, 30, 255)
STEEL = (52, 58, 66, 255)
TEAL = (34, 96, 104, 255)
POSTERS = os.path.normpath(os.path.join(OUT, "..", "..", "..", "Resources", "Posters"))


def posters():
    """The pool the dive picks its morale posters from at runtime (PosterShuffle.cs), the two
    originals plus the ones where Botsone's comms team clearly gave up."""
    os.makedirs(POSTERS, exist_ok=True)
    gt.rng = np.random.default_rng(2112)
    jobs = {
        "poster_safety": poster("SAFETY IS|EVERYONE'S|JOB", "DAYS WITHOUT A|PRESSURE INCIDENT:|  0 0 0", "BOTSONE INDUSTRIES", RED),
        "poster_hull": poster("A BOTSONE|HULL NEVER|BREAKS", "REPORT ALL HAIRLINE|CRACKS TO YOUR|SHIFT SUPERVISOR", SLOGAN, STEEL),
        "poster_employee": poster("EMPLOYEE|OF THE|MONTH", "PHOTO PENDING.|POSITION VACANT|SINCE 2094", "BOTSONE INDUSTRIES", AMBER),
        "poster_lift": poster("LIFT WITH|YOUR|LEGS", "NOT YOUR ELBOWS.|WE HAVE SEEN|YOUR ELBOWS.", SLOGAN, STEEL),
        "poster_hardhat": poster("HARD HATS|ARE|MANDATORY", "YES, IN SPACE.|NO, WE WON'T|EXPLAIN.", "BOTSONE INDUSTRIES", AMBER),
        "poster_morale": poster("MORALE|IS|MANDATORY", "SMILING IS NOW|PART OF YOUR|SHIFT.", SLOGAN, TEAL),
        "poster_laser": poster("THINK|BEFORE YOU|LASER", "ONE IN FOUR|BOLTS HITS A|COWORKER.", "BOTSONE INDUSTRIES", RED),
        "poster_family": poster("WE'RE|A|FAMILY", "AND FAMILY|DOESN'T ASK|ABOUT BACK PAY.", SLOGAN, TEAL),
        "poster_hands": poster("KEEP YOUR|HANDS|ATTACHED", "LOST HANDS ARE|BILLED TO YOUR|NEXT OF KIN.", "BOTSONE INDUSTRIES", RED),
        "poster_drones": poster("REPO|DRONES ARE|FRIENDS", "THEY JUST WANT|THEIR STUFF|BACK.", SLOGAN, STEEL),
    }
    for name, img in jobs.items():
        img.save(os.path.join(POSTERS, f"{name}.png"), optimize=True)
    print("wrote", len(jobs), "posters to", POSTERS)


if __name__ == "__main__":
    if "--posters" in sys.argv:
        posters()
    else:
        main()
