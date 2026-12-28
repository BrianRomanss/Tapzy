using System.Collections.Generic;
using UnityEngine;

namespace Tapzy.UI
{
    /// <summary>
    /// The stretchable pictures behind every card and button (new look, Dec 2026): a thick black rim that is
    /// heavier at the bottom, a flat face and a darker lower edge. White, so an Image's colour tints it; the light
    /// inner line and the glint are a second picture laid on top. Each is made once per corner size and kept.
    /// </summary>
    public static class Plates
    {
        /// <summary>Black rim at the top and sides, and at the bottom, in canvas units.</summary>
        public const float Rim = 6f, RimBottom = 9f;

        const float Scale = 1.5f; // texture pixels per canvas unit, so plates stay sharp on 1440-wide phones
        static readonly Dictionary<int, Sprite> plates = new Dictionary<int, Sprite>();
        static readonly Dictionary<int, Sprite> shines = new Dictionary<int, Sprite>();
        static Sprite backdrop, burst, glow;

        public static Sprite Plate(int radius, int edge) => Get(plates, radius, edge, false);
        public static Sprite Shine(int radius, int edge) => Get(shines, radius, edge, true);

        static Sprite Get(Dictionary<int, Sprite> cache, int radius, int edge, bool shine)
        {
            var key = radius * 100 + edge;
            if (cache.TryGetValue(key, out var s) && s != null) return s;
            float side = radius + 2f, bottom = radius + edge + RimBottom - Rim + 2f;
            float w = side * 2f + 2f, h = side + bottom + 2f;
            int pw = Mathf.CeilToInt(w * Scale), ph = Mathf.CeilToInt(h * Scale);
            w = pw / Scale;
            h = ph / Scale;
            var tex = new Texture2D(pw, ph, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave
            };
            var px = new Color32[pw * ph];
            var inner = Mathf.Max(1f, radius - Rim);
            for (var j = 0; j < ph; j++)
            for (var i = 0; i < pw; i++)
            {
                float x = (i + 0.5f) / Scale, y = (j + 0.5f) / Scale;
                var face = Distance(x, y, Rim, RimBottom + edge, w - Rim, h - Rim, inner);
                if (shine)
                {
                    // a light line just inside the face, brighter along the top, and a short glint at the top left;
                    // the glint must stay inside its corner, or stretching the middle would smear it
                    var line = Cover(Mathf.Abs(face + 5f) - 1.8f) * Mathf.Lerp(0.1f, 0.26f, Mathf.InverseLerp(bottom, h - Rim, y));
                    var glint = radius >= 28 ? Cover(Capsule(x, y, new Vector2(radius * 0.42f + 4f, h - radius * 0.66f - 4f), new Vector2(radius * 0.66f + 4f, h - radius * 0.44f - 4f)) - 3.2f) * 0.6f : 0f;
                    px[j * pw + i] = new Color(1f, 1f, 1f, Mathf.Max(line, glint));
                    continue;
                }
                var all = Cover(Distance(x, y, 0f, 0f, w, h, radius));
                var body = Cover(Distance(x, y, Rim, RimBottom, w - Rim, h - Rim, inner));
                var v = Mathf.Lerp(0f, Mathf.Lerp(0.7f, 1f, Cover(face)), body);
                px[j * pw + i] = new Color(v, v, v, all);
            }
            tex.SetPixels32(px);
            tex.Apply();
            s = Sprite.Create(tex, new Rect(0, 0, pw, ph), new Vector2(0.5f, 0.5f), 100f * Scale, 0, SpriteMeshType.FullRect,
                new Vector4(side, bottom, side, side) * Scale);
            s.hideFlags = HideFlags.HideAndDontSave;
            cache[key] = s;
            return s;
        }

        /// <summary>Hub background: night purple with soft light rays from the upper middle.</summary>
        public static Sprite Backdrop
        {
            get
            {
                if (backdrop != null) return backdrop;
                const int w = 270, h = 480;
                var tex = new Texture2D(w, h, TextureFormat.RGB24, false)
                {
                    filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave
                };
                var px = new Color32[w * h];
                var random = new System.Random(7);
                for (var y = 0; y < h; y++)
                for (var x = 0; x < w; x++)
                {
                    var c = Color.Lerp(Theme.BgBottom, Theme.Bg, (float)y / h);
                    float dx = x - w * 0.5f, dy = y - h * 0.72f;
                    var ray = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-0.25f, 0.25f, Mathf.Sin(Mathf.Atan2(dy, dx) * 9f)));
                    var far = Mathf.Sqrt(dx * dx + dy * dy) / h;
                    // rays fade out with distance, and melt into one glow where they meet
                    var fade = Mathf.Clamp01(1f - far / 0.6f);
                    ray = Mathf.Lerp(0.6f, ray, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.04f, 0.3f, far)));
                    c = Color.Lerp(c, Theme.Ray, ray * fade * 0.32f);
                    var noise = ((float)random.NextDouble() - 0.5f) / 255f; // hides the steps in a slow gradient
                    px[y * w + x] = new Color(c.r + noise, c.g + noise, c.b + noise, 1f);
                }
                tex.SetPixels32(px);
                tex.Apply();
                backdrop = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100f);
                backdrop.hideFlags = HideFlags.HideAndDontSave;
                return backdrop;
            }
        }

        /// <summary>Twelve soft white rays round a bright middle, fading to nothing at the rim. For behind a game's picture.</summary>
        public static Sprite Burst
        {
            get
            {
                if (burst != null) return burst;
                const int size = 256;
                var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
                {
                    filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave
                };
                var px = new Color32[size * size];
                for (var y = 0; y < size; y++)
                for (var x = 0; x < size; x++)
                {
                    float dx = x + 0.5f - size * 0.5f, dy = y + 0.5f - size * 0.5f;
                    var far = Mathf.Sqrt(dx * dx + dy * dy) / (size * 0.5f);
                    var ray = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-0.15f, 0.15f, Mathf.Sin(Mathf.Atan2(dy, dx) * 12f + 0.6f)));
                    ray = Mathf.Lerp(1f, ray, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.05f, 0.4f, far))); // one glow in the middle
                    px[y * size + x] = new Color(1f, 1f, 1f, ray * Mathf.SmoothStep(0f, 1f, 1f - far));
                }
                tex.SetPixels32(px);
                tex.Apply();
                burst = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
                burst.hideFlags = HideFlags.HideAndDontSave;
                return burst;
            }
        }

        /// <summary>A soft white light: bright in the middle, gone at the rim. For flashes.</summary>
        public static Sprite Glow
        {
            get
            {
                if (glow != null) return glow;
                const int size = 128;
                var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
                {
                    filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave
                };
                var px = new Color32[size * size];
                for (var y = 0; y < size; y++)
                for (var x = 0; x < size; x++)
                {
                    var far = new Vector2(x + 0.5f - size * 0.5f, y + 0.5f - size * 0.5f).magnitude / (size * 0.5f);
                    px[y * size + x] = new Color(1f, 1f, 1f, Mathf.SmoothStep(0f, 1f, 1f - far));
                }
                tex.SetPixels32(px);
                tex.Apply();
                glow = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
                glow.hideFlags = HideFlags.HideAndDontSave;
                return glow;
            }
        }

        /// <summary>Signed distance to a rounded rectangle's edge, negative inside.</summary>
        static float Distance(float x, float y, float x0, float y0, float x1, float y1, float r)
        {
            r = Mathf.Min(r, Mathf.Min(x1 - x0, y1 - y0) * 0.5f);
            var qx = Mathf.Abs(x - (x0 + x1) * 0.5f) - ((x1 - x0) * 0.5f - r);
            var qy = Mathf.Abs(y - (y0 + y1) * 0.5f) - ((y1 - y0) * 0.5f - r);
            float ox = Mathf.Max(qx, 0f), oy = Mathf.Max(qy, 0f);
            return Mathf.Sqrt(ox * ox + oy * oy) + Mathf.Min(Mathf.Max(qx, qy), 0f) - r;
        }

        static float Capsule(float x, float y, Vector2 a, Vector2 b)
        {
            var p = new Vector2(x, y) - a;
            var ab = b - a;
            return (p - ab * Mathf.Clamp01(Vector2.Dot(p, ab) / ab.sqrMagnitude)).magnitude;
        }

        /// <summary>How much of a pixel lies inside, from its distance to the edge.</summary>
        static float Cover(float distance) => Mathf.Clamp01(0.5f - distance * Scale);
    }
}
