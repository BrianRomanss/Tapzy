"""
Pattern backgrounds drawn in code (Gemini cannot draw even stripes).

  py -3 ArtPrompts/draw_bg.py        writes sprites/ui_bg_hub.png and installs it in Resources/Art
"""

import random
import shutil
from pathlib import Path

from PIL import Image, ImageDraw

ROOT = Path(__file__).resolve().parent
SPRITES = ROOT / "sprites"
UNITY_ART = ROOT.parent / "Assets" / "Tapzy" / "Resources" / "Art"

W, H = 1080, 1920


def sparkle(d, x, y, r, colour):
    k = r * 0.28  # waist of the four-point star
    d.polygon([(x, y - r), (x + k, y - k), (x + r, y), (x + k, y + k),
               (x, y + r), (x - k, y + k), (x - r, y), (x - k, y - k)], fill=colour)


def striped(name, base, stripe, dots, seed, stripe_w=90, gap=110):
    s = 2  # draw at 2x and scale down for smooth edges
    im = Image.new("RGB", (W * s, H * s), base)
    d = ImageDraw.Draw(im)
    step = (stripe_w + gap) * s
    for x0 in range(-H * s, W * s + step, step):  # stripes from bottom left to top right
        d.polygon([(x0, H * s), (x0 + stripe_w * s, H * s),
                   (x0 + stripe_w * s + H * s, 0), (x0 + H * s, 0)], fill=stripe)
    rnd = random.Random(seed)
    for _ in range(26):
        x, y = rnd.uniform(40, W - 40) * s, rnd.uniform(40, H - 40) * s
        if rnd.random() < 0.55:
            sparkle(d, x, y, rnd.uniform(14, 34) * s, dots)
        else:
            r = rnd.uniform(5, 11) * s
            d.ellipse((x - r, y - r, x + r, y + r), fill=dots)
    im = im.resize((W, H), Image.LANCZOS)
    SPRITES.mkdir(exist_ok=True)
    im.save(SPRITES / f"{name}.png")
    UNITY_ART.mkdir(parents=True, exist_ok=True)
    shutil.copyfile(SPRITES / f"{name}.png", UNITY_ART / f"{name}.png")
    print("drew", name)


if __name__ == "__main__":
    striped("ui_bg_hub", base=(0x1F, 0x5B, 0xFF), stripe=(0x2A, 0x66, 0xFF), dots=(0x4A, 0x80, 0xFF), seed=7)
