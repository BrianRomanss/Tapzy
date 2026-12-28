"""
The Shop's small pictures of the 3D games' skins, made from the very textures the games use.

  python ArtPrompts/draw_skins.py        writes skin_*.png into Assets/Tapzy/Resources/Art

- skin_carrom_board_<skin>       the playing surface, small (the shop draws the frame, the pockets and the pieces)
- skin_carrom_striker, _month_gold   the striker's face, cut out
- skin_pool_cue_<skin>           the thick half of the cue, where the skins differ, standing upright

Run it again after Tools/Blender/carrom.py or pool.py paints a new skin.
"""

from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw, ImageFilter

ROOT = Path(__file__).resolve().parent.parent
MODELS = ROOT / "Assets" / "Tapzy" / "Models"
ART = ROOT / "Assets" / "Tapzy" / "Resources" / "Art"
INK = (22, 16, 30, 255)


def save(im, name):
    im.save(ART / (name + ".png"))
    print(name, im.size)


def boards():
    for f in sorted((MODELS / "Carrom" / "Textures").glob("carrom_surface_*.png")):
        im = Image.open(f).convert("RGB")
        # the thin lines would vanish when made this small: thicken the dark or light ones first
        px = np.asarray(im.convert("L")).astype(np.int16)
        dark_lines = np.median(px) > 110
        im = im.filter(ImageFilter.MinFilter(5) if dark_lines else ImageFilter.MaxFilter(5))
        save(im.resize((320, 320), Image.LANCZOS), "skin_carrom_board_" + f.stem.replace("carrom_surface_", ""))


def striker(name, out):
    # the cap is a disc in the texture (see CAP_CENTRE and CAP_RADIUS in Tools/Blender/common.py)
    im = Image.open(MODELS / "Carrom" / "Textures" / name).convert("RGBA")
    n = im.width
    cx, cy, r = 0.5 * n, (1 - 0.55) * n, 0.42 * n
    face = im.crop((int(cx - r), int(cy - r), int(cx + r), int(cy + r))).resize((960, 960), Image.LANCZOS)
    big = Image.new("RGBA", (1024, 1024), (0, 0, 0, 0))
    ImageDraw.Draw(big).ellipse((4, 4, 1020, 1020), fill=INK)
    mask = Image.new("L", (960, 960), 0)
    ImageDraw.Draw(mask).ellipse((0, 0, 959, 959), fill=255)
    big.paste(face, (32, 32), mask)
    save(big.resize((256, 256), Image.LANCZOS), out)


def cues():
    for f in sorted((MODELS / "Pool" / "Textures").glob("pool_cue_*.png")):
        px = np.asarray(Image.open(f).convert("RGB")).astype(np.float32) / 255
        # the texture's top is the butt; the shaft below the joint is plain, so a third of it is enough
        rows = px[: int(px.shape[0] * 0.64)]
        h, w, pad = 1920, 192, 32
        out = np.zeros((h + pad * 2, w + pad * 2, 4), np.float32)
        for y in range(h):
            t = y / h                                        # 0 at the butt
            half = w * 0.5 * (1.0 - 0.36 * t)                # it tapers towards the tip
            row = rows[int(t * rows.shape[0])]
            x = np.arange(w + pad * 2) - (w * 0.5 + pad) + 0.5
            k = x / half
            on = np.abs(k) <= 1
            # half a turn of the texture round the visible side, darker towards the edges, with a gloss line
            u = (np.arcsin(np.clip(k, -1, 1)) / np.pi + 0.5) * 0.5
            colour = row[(u * (row.shape[0] - 1)).astype(int)]
            shade = 0.62 + 0.38 * np.sqrt(np.clip(1 - k * k, 0, 1))
            gloss = np.exp(-((k + 0.38) / 0.13) ** 2) * 0.35
            colour = colour * shade[:, None] * (1 - gloss[:, None]) + gloss[:, None]
            out[y + pad, on, :3] = colour[on]
            out[y + pad, on, 3] = 1
        im = Image.fromarray((np.clip(out, 0, 1) * 255).astype(np.uint8), "RGBA")
        rim = im.getchannel("A").filter(ImageFilter.MaxFilter(25))
        full = Image.new("RGBA", im.size, INK)
        full.putalpha(rim)
        full.alpha_composite(im)
        save(full.resize((full.width // 4, full.height // 4), Image.LANCZOS), "skin_pool_cue_" + f.stem.replace("pool_cue_", ""))


if __name__ == "__main__":
    boards()
    striker("carrom_coin_striker.png", "skin_carrom_striker")
    striker("carrom_coin_striker_month_gold.png", "skin_carrom_striker_month_gold")
    cues()
