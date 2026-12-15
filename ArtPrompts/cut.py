"""
Cuts a kept Gemini asset sheet into the individual sprites the game loads by name.

  py -3 ArtPrompts/cut.py <prompt|group|asset>      cut kept sheets (from ArtPrompts/assets/)
  py -3 ArtPrompts/cut.py <prompt> --from-out 2      cut candidate out/<prompt>_2.png without keeping it
  py -3 ArtPrompts/cut.py ... --no-install           only write ArtPrompts/sprites/, not the Unity folder

A prompt's "cut" block in prompts.json says what to make:
  "cut": {"names": ["ui_coin", "ui_gift"], "size": [256, 256], "sizes": {"ui_gift": [512, 512]},
          "fit": "contain" | "stretch" | "cover", "opaque": false, "holes": false,
          "pick": "largest" | "first", "grid": [cols, rows], "merge": 0.018}   (when the sheet has extra bits: keep the biggest / the first in reading order)

- opaque: the whole image is one picture (backgrounds); it is cropped to the size's aspect and resized.
- otherwise the flat background (sampled from the corners) is removed, objects are found and named in
  reading order (top row first, left to right). Bits close to an object (sparkles, drops) stay with it.
- holes: also clear background-coloured areas enclosed by an object (board holes, rings).
Sprites go to ArtPrompts/sprites/ and, unless --no-install, to Assets/Tapzy/Resources/Art/.
"""

import argparse
import json
import shutil
import sys
from collections import deque
from pathlib import Path

import numpy as np
from PIL import Image

ROOT = Path(__file__).resolve().parent
ASSETS = ROOT / "assets"
OUT = ROOT / "out"
SPRITES = ROOT / "sprites"
UNITY_ART = ROOT.parent / "Assets" / "Tapzy" / "Resources" / "Art"

BG_TOLERANCE = 38      # colour distance still counted as background
MERGE_FRACTION = 0.018  # gap (fraction of sheet width) below which pieces belong to one object
MIN_FRACTION = 0.0015   # pieces smaller than this fraction of the sheet are dropped as specks
PAD = 0.04              # empty margin around each sprite, as a fraction of its size


def background_mask(rgb, holes):
    h, w, _ = rgb.shape
    corners = np.concatenate([rgb[:8, :8].reshape(-1, 3), rgb[:8, -8:].reshape(-1, 3),
                              rgb[-8:, :8].reshape(-1, 3), rgb[-8:, -8:].reshape(-1, 3)])
    bg = np.median(corners, axis=0)
    c = rgb.astype(np.int32)
    near = np.sqrt(((c - bg) ** 2).sum(axis=2)) < BG_TOLERANCE
    # soft grey cast shadows: colourless and a bit darker than the background
    lum = c.mean(axis=2)
    sat = c.max(axis=2) - c.min(axis=2)
    near |= (sat < 14) & (lum > bg.mean() - 75) & (lum < bg.mean() + 10)
    if holes:
        return near
    # only background-coloured pixels connected to the border count as background
    seen = np.zeros_like(near)
    q = deque()
    for x in range(w):
        for y in (0, h - 1):
            if near[y, x] and not seen[y, x]:
                seen[y, x] = True; q.append((y, x))
    for y in range(h):
        for x in (0, w - 1):
            if near[y, x] and not seen[y, x]:
                seen[y, x] = True; q.append((y, x))
    while q:
        y, x = q.popleft()
        for ny, nx in ((y - 1, x), (y + 1, x), (y, x - 1), (y, x + 1)):
            if 0 <= ny < h and 0 <= nx < w and near[ny, nx] and not seen[ny, nx]:
                seen[ny, nx] = True; q.append((ny, nx))
    # enclosed gaps (trophy handles, rings) that are exactly the background colour
    exact = np.sqrt(((c - bg) ** 2).sum(axis=2)) < 14
    # Gemini's sparkle mark: light, colourless pixels in the bottom-right corner
    mark = np.zeros_like(near)
    cy, cx = int(h * 0.88), int(w * 0.88)
    mark[cy:, cx:] = (lum[cy:, cx:] > 170) & (sat[cy:, cx:] < 30)
    return seen | exact | mark


def objects(solid, merge=MERGE_FRACTION):
    """Bounding boxes of the objects in a boolean mask, merged across small gaps."""
    h, w = solid.shape
    step = 4
    small = solid[: h - h % step, : w - w % step].reshape(h // step, step, w // step, step).any(axis=(1, 3))
    r = max(1, int(merge * w / step / 2))  # both sides grow, so gaps below 2r merge
    grown = small.copy()  # dilate by r cells (square), cheap with shifted ORs
    for dy in range(-r, r + 1):
        for dx in range(-r, r + 1):
            grown |= np.roll(np.roll(small, dy, axis=0), dx, axis=1)
    sh, sw = grown.shape
    label = np.zeros(grown.shape, dtype=np.int32)
    boxes = []
    for sy in range(sh):
        for sx in range(sw):
            if grown[sy, sx] and not label[sy, sx]:
                n = len(boxes) + 1
                label[sy, sx] = n
                q = deque([(sy, sx)])
                y0 = y1 = sy; x0 = x1 = sx; count = 0
                while q:
                    y, x = q.popleft()
                    count += small[y, x]
                    y0, y1, x0, x1 = min(y0, y), max(y1, y), min(x0, x), max(x1, x)
                    for ny, nx in ((y - 1, x), (y + 1, x), (y, x - 1), (y, x + 1)):
                        if 0 <= ny < sh and 0 <= nx < sw and grown[ny, nx] and not label[ny, nx]:
                            label[ny, nx] = n; q.append((ny, nx))
                boxes.append((count, (y0 * step, (y1 + 1) * step, x0 * step, (x1 + 1) * step)))
    keep = [b for c, b in boxes if c * step * step >= MIN_FRACTION * h * w
            and not (b[0] > 0.9 * h and b[2] > 0.9 * w)]  # Gemini's sparkle mark in the corner
    # tighten each box to the real solid pixels inside it
    tight = []
    for y0, y1, x0, x1 in keep:
        ys, xs = np.nonzero(solid[y0:y1, x0:x1])
        tight.append((y0 + ys.min(), y0 + ys.max() + 1, x0 + xs.min(), x0 + xs.max() + 1))
    return reading_order(tight)


def grid_boxes(solid, cols, rows):
    """One object per grid cell: the bounding box of everything solid inside that cell."""
    h, w = solid.shape
    out = []
    for r in range(rows):
        for c in range(cols):
            y0, y1, x0, x1 = r * h // rows, (r + 1) * h // rows, c * w // cols, (c + 1) * w // cols
            cell = solid[y0:y1, x0:x1].copy()
            if r == rows - 1 and c == cols - 1:  # Gemini's sparkle mark
                cell[int(0.72 * cell.shape[0]):, int(0.72 * cell.shape[1]):] = False
            ys, xs = np.nonzero(cell)
            if len(ys):
                out.append((y0 + ys.min(), y0 + ys.max() + 1, x0 + xs.min(), x0 + xs.max() + 1))
    return out


def reading_order(boxes):
    rows = []
    for b in sorted(boxes, key=lambda b: (b[0] + b[1]) / 2):
        cy = (b[0] + b[1]) / 2
        for row in rows:
            ry0, ry1 = min(r[0] for r in row), max(r[1] for r in row)
            if ry0 <= cy <= ry1:
                row.append(b); break
        else:
            rows.append([b])
    rows.sort(key=lambda row: min(r[0] for r in row))
    return [b for row in rows for b in sorted(row, key=lambda b: b[2])]


def place(img, size, fit, opaque):
    tw, th = size
    if fit == "stretch":
        return img.resize((tw, th), Image.LANCZOS)
    if fit == "cover" or opaque:
        scale = max(tw / img.width, th / img.height)
        im = img.resize((max(tw, round(img.width * scale)), max(th, round(img.height * scale))), Image.LANCZOS)
        left, top = (im.width - tw) // 2, (im.height - th) // 2
        return im.crop((left, top, left + tw, top + th))
    pad = 1 - 2 * PAD
    scale = min(tw * pad / img.width, th * pad / img.height)
    im = img.resize((max(1, round(img.width * scale)), max(1, round(img.height * scale))), Image.LANCZOS)
    canvas = Image.new("RGBA", (tw, th), (0, 0, 0, 0))
    canvas.paste(im, ((tw - im.width) // 2, (th - im.height) // 2), im)
    return canvas


def cut(p, src, install):
    spec = p["cut"]
    names = spec["names"]
    sizes = spec.get("sizes", {})
    fit = spec.get("fit", "contain")
    opaque = spec.get("opaque", False)
    sheet = Image.open(src).convert("RGB")
    SPRITES.mkdir(exist_ok=True)
    made = []
    if opaque:
        # trim 5% off the right and bottom, where Gemini puts its sparkle mark
        sheet = sheet.crop((0, 0, round(sheet.width * 0.95), round(sheet.height * 0.95)))
        out = place(sheet, sizes.get(names[0], spec["size"]), fit, True)
        made.append((names[0], out.convert("RGB")))
    else:
        rgb = np.asarray(sheet)
        bg = background_mask(rgb, spec.get("holes", False))
        alpha = np.where(bg, 0, 255).astype(np.uint8)
        rgba = Image.fromarray(np.dstack([rgb, alpha]), "RGBA")
        if spec.get("grid"):
            boxes = grid_boxes(~bg, *spec["grid"])
        else:
            boxes = objects(~bg, spec.get("merge", MERGE_FRACTION))
        pick = spec.get("pick")
        if pick == "largest":
            boxes = sorted(boxes, key=lambda b: (b[1] - b[0]) * (b[3] - b[2]), reverse=True)[:len(names)]
        elif pick == "first" and len(boxes) > len(names):
            boxes = boxes[:len(names)]
        if len(boxes) != len(names):
            dump = SPRITES / "_check"
            dump.mkdir(exist_ok=True)
            for i, (y0, y1, x0, x1) in enumerate(boxes, 1):
                rgba.crop((x0, y0, x1, y1)).save(dump / f"{p['name']}_{i}.png")
            print(f"  {p['name']}: found {len(boxes)} objects but expected {len(names)}; "
                  f"pieces saved to sprites/_check for a look. Nothing installed.")
            return []
        for name, (y0, y1, x0, x1) in zip(names, boxes):
            made.append((name, place(rgba.crop((x0, y0, x1, y1)), sizes.get(name, spec["size"]), fit, False)))
    for name, im in made:
        im.save(SPRITES / f"{name}.png")
        if install:
            UNITY_ART.mkdir(parents=True, exist_ok=True)
            shutil.copyfile(SPRITES / f"{name}.png", UNITY_ART / f"{name}.png")
    print(f"  {p['name']}: " + ", ".join(f"{n} {im.width}x{im.height}" for n, im in made))
    return [n for n, _ in made]


def main():
    sys.stdout.reconfigure(line_buffering=True)
    ap = argparse.ArgumentParser()
    ap.add_argument("key")
    ap.add_argument("--from-out", type=int)
    ap.add_argument("--no-install", action="store_true")
    a = ap.parse_args()
    data = json.loads((ROOT / "prompts.json").read_text(encoding="utf-8"))
    todo = [p for p in data["prompts"] if "cut" in p and a.key in (p["name"], p.get("group"), p["phase"])]
    if not todo:
        sys.exit(f"No asset prompt, group or phase called {a.key}.")
    for p in todo:
        src = OUT / f"{p['name']}_{a.from_out}.png" if a.from_out else ASSETS / f"{p['name']}.png"
        if not src.exists():
            print(f"  {p['name']}: {src.relative_to(ROOT)} not found (keep a candidate first)")
            continue
        cut(p, src, not a.no_install)


if __name__ == "__main__":
    main()
