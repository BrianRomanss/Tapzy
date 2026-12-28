"""
Juice Slash's flat art, drawn in code (the fruit are 3D models: Tools/Blender/fruit.py).

  python ArtPrompts/draw_juice.py        writes straight into Assets/Tapzy/Resources/Art

- bg_juice_slash        night-purple wooden planks with a soft light in the middle, for behind the fruit
- juice_splat_1 .. 3    splashes of juice, white: the game tints them to the fruit
- juice_ring            a thin shock wave, white, sharp outside and soft inside
- juice_ray             one thick ray of light, white, its narrow end at the bottom: the bomb's explosion
"""

import math
from pathlib import Path

import numpy as np
from PIL import Image

ART = Path(__file__).resolve().parent.parent / "Assets" / "Tapzy" / "Resources" / "Art"


def rgb(h):
    return np.array([int(h[i:i + 2], 16) for i in (0, 2, 4)], np.float32) / 255


def noise(w, h, sx, sy, seed):
    """Smooth noise in 0..1 with cells of sx by sy pixels."""
    rng = np.random.default_rng(seed)
    gw, gh = int(w / sx) + 3, int(h / sy) + 3
    grid = rng.random((gh, gw)).astype(np.float32)
    x, y = np.arange(w, dtype=np.float32) / sx, np.arange(h, dtype=np.float32) / sy
    x0, y0 = x.astype(int), y.astype(int)
    fx, fy = x - x0, y - y0
    fx, fy = fx * fx * (3 - 2 * fx), (fy * fy * (3 - 2 * fy))[:, None]
    a, b = grid[np.ix_(y0, x0)], grid[np.ix_(y0, x0 + 1)]
    c, d = grid[np.ix_(y0 + 1, x0)], grid[np.ix_(y0 + 1, x0 + 1)]
    return (a * (1 - fx) + b * fx) * (1 - fy) + (c * (1 - fx) + d * fx) * fy


def mix(px, mask, colour):
    m = np.clip(mask, 0, 1)[..., None]
    return px * (1 - m) + colour * m


def background():
    W, H = 1080, 2400
    rng = np.random.default_rng(5)
    px = np.zeros((H, W, 3), np.float32)
    ys, xs = np.mgrid[0:H, 0:W].astype(np.float32)
    planks = 5
    pw = W / planks
    for i in range(planks):
        x0, x1 = int(i * pw), int((i + 1) * pw)
        w = x1 - x0
        tone = 0.94 + 0.12 * rng.random()
        base = np.broadcast_to(rgb("4F3A74") * tone, (H, w, 3)).copy()
        # long flowing grain, bent round a knot or two
        bend = (noise(w, H, 160, 420, 10 + i) - 0.5) * 90
        lx, ly = xs[:, x0:x1] - x0, ys[:, x0:x1]
        for _ in range(int(rng.integers(1, 3))):
            kx, ky = rng.uniform(0.25, 0.75) * w, rng.uniform(0.04, 0.96) * H
            dx, dy = (lx - kx), (ly - ky) / 3.2
            far = np.sqrt(dx * dx + dy * dy)
            bend += np.sign(dx) * 26 * np.exp(-(far / 60) ** 2)
            ring = 0.5 + 0.5 * np.cos(far / 3.6)
            base = mix(base, np.exp(-(far / 30) ** 2) * (0.35 + 0.45 * ring), rgb("2C1D4C"))
        grain = 0.5 + 0.5 * np.sin((lx + bend) / 9.5)
        fine = noise(w, H, 5, 260, 40 + i)
        base = mix(base, grain ** 3 * 0.34, rgb("35244F"))
        base = mix(base, np.clip(fine - 0.55, 0, 1) * 0.8, rgb("2F2150"))
        base = mix(base, np.clip(0.4 - fine, 0, 1) * 0.55, rgb("7A5FA6"))
        # rounded edges: light on the left, shade on the right, a dark gap between planks
        base = mix(base, np.clip(1 - np.abs(lx - 9) / 5, 0, 1) * 0.5, rgb("8B70BC"))
        base = mix(base, np.clip(1 - (w - lx) / 26, 0, 1) * 0.55, rgb("231640"))
        base = mix(base, np.clip(1 - lx / 5, 0, 1) + np.clip(1 - (w - 1 - lx) / 4, 0, 1), rgb("140C28"))
        # where two lengths of plank meet, with a nail either side
        cy = (0.2 + 0.27 * ((i * 2) % 5) / 2) * H + rng.uniform(-60, 60)
        base = mix(base, np.clip(1 - np.abs(ly - cy) / 4, 0, 1), rgb("140C28"))
        base = mix(base, np.clip(1 - np.abs(ly - cy - 8) / 4, 0, 1) * 0.45, rgb("8B70BC"))
        for ny in (cy - 46, cy + 46):
            for nx in (w * 0.2, w * 0.8):
                far = np.hypot(lx - nx, ly - ny)
                base = mix(base, np.clip(11 - far, 0, 1), rgb("140C28"))
                base = mix(base, np.clip(8 - far, 0, 1), rgb("6D5A92"))
                base = mix(base, np.clip(3.5 - np.hypot(lx - nx + 2, ly - ny + 2), 0, 1) * 0.8, rgb("C9B8EC"))
        px[:, x0:x1] = base
    # old cuts from earlier rounds: thin pale scratches with a dark lower lip
    for _ in range(15):
        cx, cy, a, half = rng.uniform(80, W - 80), rng.uniform(150, H - 150), rng.uniform(-0.9, 0.9), rng.uniform(60, 190)
        dx, dy = xs - cx, ys - cy
        along, across = dx * math.cos(a) + dy * math.sin(a), -dx * math.sin(a) + dy * math.cos(a)
        thin = np.clip(1 - np.abs(along) / half, 0, 1) ** 0.5 * 2.6
        px = mix(px, np.clip(thin - np.abs(across), 0, 1) * 0.6, rgb("1D1236"))
        px = mix(px, np.clip(thin * 0.6 - np.abs(across - 3), 0, 1) * 0.4, rgb("9A80C8"))
    # a pool of light in the middle, darker towards the edges
    far = np.hypot((xs - W / 2) / (W * 0.72), (ys - H * 0.47) / (H * 0.44))
    px *= (1.22 - 0.72 * np.clip(far, 0, 1.25) ** 1.6)[..., None]
    px = mix(px, np.clip(1 - far, 0, 1) ** 2 * 0.16, rgb("B79CFF"))
    Image.fromarray((np.clip(px, 0, 1) * 255 + 0.5).astype(np.uint8), "RGB").save(ART / "bg_juice_slash.png")
    print("bg_juice_slash", (W, H))


def splat(name, seed, size=256, over=3):
    """A splash seen flat on a wall: a lumpy pool with thrown arms, each ending in a drop, and loose drops beyond."""
    n = size * over
    rng = np.random.default_rng(seed)
    ys, xs = np.mgrid[0:n, 0:n].astype(np.float32)
    x, y = xs / n - 0.5, ys / n - 0.5
    ang, far = np.arctan2(y, x), np.hypot(x, y)
    edge = np.full_like(far, 0.175)
    for k in range(2, 8):
        edge += 0.05 / k * np.sin(ang * k + rng.uniform(0, 6.28))
    d = far - edge
    arms = int(rng.integers(7, 10))
    turn = rng.uniform(0, 6.28)
    for i in range(arms):
        a = turn + 2 * math.pi * (i + rng.uniform(-0.42, 0.42)) / arms
        reach = rng.choice([rng.uniform(0.2, 0.28), rng.uniform(0.3, 0.42)])
        tip = rng.uniform(0.012, 0.024) if reach > 0.29 else rng.uniform(0.026, 0.044)
        along = np.clip(x * math.cos(a) + y * math.sin(a), 0.1, reach)
        across = np.hypot(x - along * math.cos(a), y - along * math.sin(a))
        t = np.clip((along - 0.1) / (reach - 0.1), 0, 1)
        d = np.minimum(d, across - (0.06 * (1 - t) ** 3 + 0.0045 + 0.003 * t))                        # a thin neck
        d = np.minimum(d, np.hypot(x - reach * math.cos(a), y - reach * math.sin(a)) - tip)         # a round drop
    for _ in range(22):  # loose drops, smaller the further they flew
        a, r2 = rng.uniform(0, 6.28), rng.uniform(0.27, 0.475)
        size2 = rng.uniform(0.35, 1.0) * (0.034 - 0.052 * (r2 - 0.27))
        lx, ly = x - r2 * math.cos(a), y - r2 * math.sin(a)
        run, side = lx * math.cos(a) + ly * math.sin(a), -lx * math.sin(a) + ly * math.cos(a)
        d = np.minimum(d, np.hypot(run / 1.5, side) - min(size2, (0.495 - r2) / 1.5))
    cover = np.clip(0.5 - d * n / 2, 0, 1)
    # thinner in the middle, thicker at the rim, with a wet shine
    body = 0.72 + 0.28 * np.clip(1 + d / 0.035, 0, 1)
    shine = np.clip(1 - np.hypot((x + 0.055) / 0.075, (y + 0.07) / 0.03), 0, 1) * 0.3
    alpha = (cover * np.clip(body + shine, 0, 1)).reshape(size, over, size, over).mean((1, 3))
    out = np.full((size, size, 4), 255, np.uint8)
    out[..., 3] = (alpha * 255 + 0.5).astype(np.uint8)
    Image.fromarray(out, "RGBA").save(ART / (name + ".png"))
    print(name, (size, size))


def ray():
    W, H = 128, 512
    ys, xs = np.mgrid[0:H, 0:W].astype(np.float32)
    t = 1 - (ys + 0.5) / H                       # 0 at the bottom, where the bomb is
    half = 4 + 56 * t
    inside = np.clip((half - np.abs(xs + 0.5 - W / 2)) / (2 + 10 * t), 0, 1)
    alpha = inside * np.clip(t / 0.04, 0, 1) * np.clip((1 - t) / 0.35, 0, 1) ** 0.8
    out = np.full((H, W, 4), 255, np.uint8)
    out[..., 3] = (alpha * 255 + 0.5).astype(np.uint8)
    Image.fromarray(out, "RGBA").save(ART / "juice_ray.png")
    print("juice_ray", (W, H))


def ring():
    N = 512
    ys, xs = np.mgrid[0:N, 0:N].astype(np.float32)
    far = np.hypot(xs + 0.5 - N / 2, ys + 0.5 - N / 2)
    edge = N / 2 - 6
    line = np.clip((edge - far) / 2 + 0.5, 0, 1) * np.clip((far - (edge - 14)) / 3 + 0.5, 0, 1)
    soft = np.clip((edge - far) / 2 + 0.5, 0, 1) * np.clip(1 - (edge - far) / 90, 0, 1) ** 2.2 * 0.55
    out = np.full((N, N, 4), 255, np.uint8)
    out[..., 3] = (np.maximum(line, soft) * 255 + 0.5).astype(np.uint8)
    Image.fromarray(out, "RGBA").save(ART / "juice_ring.png")
    print("juice_ring", (N, N))


if __name__ == "__main__":
    ring()
    background()
    for i, seed in enumerate((3, 11, 27)):
        splat("juice_splat_%d" % (i + 1), seed)
    ray()
