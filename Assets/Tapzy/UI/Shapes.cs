using UnityEngine;

namespace Tapzy.UI
{
    /// <summary>
    /// Small sprites drawn in code (look pass, Dec 2026), white or grey so an Image's colour tints them:
    /// a glossy bevelled block, a crown, a star and a glossy ball. Made once, on first use.
    /// </summary>
    public static class Shapes
    {
        static Sprite bevel, crown, star, ball, sparkle, pointer, swoosh, band;

        /// <summary>
        /// A square block with a bright top edge, a darker right and bottom edge and a soft gloss, sliced so
        /// it scales to any size. Tint it with the block's colour.
        /// </summary>
        public static Sprite Bevel => bevel != null ? bevel : bevel = MakeBevel(64, 10, 7);

        /// <summary>A three-point crown, 64 x 52. Tint it gold.</summary>
        public static Sprite Crown => crown != null ? crown : crown = MakePolygon(64, 52, new[]
        {
            new Vector2(6, 4), new Vector2(58, 4), new Vector2(58, 14), new Vector2(62, 44), new Vector2(45, 26),
            new Vector2(32, 50), new Vector2(19, 26), new Vector2(2, 44), new Vector2(6, 14)
        });

        /// <summary>A five-point star, 64 x 64.</summary>
        public static Sprite Star => star != null ? star : star = MakePolygon(64, 64, StarPoints(32f, 32f, 31f, 13f));

        /// <summary>A thin four-point sparkle, 64 x 64, for backgrounds.</summary>
        public static Sprite Sparkle => sparkle != null ? sparkle : sparkle = MakePolygon(64, 64, new[]
        {
            new Vector2(32, 63), new Vector2(38, 38), new Vector2(63, 32), new Vector2(38, 26),
            new Vector2(32, 1), new Vector2(26, 26), new Vector2(1, 32), new Vector2(26, 38)
        });

        /// <summary>A pointer hanging from its top, 64 x 80: a wide head narrowing to a tip. For the prize wheel.</summary>
        public static Sprite Pointer => pointer != null ? pointer : pointer = MakePolygon(64, 80, new[]
        {
            new Vector2(14, 79), new Vector2(50, 79), new Vector2(60, 73), new Vector2(63, 60), new Vector2(59, 46),
            new Vector2(35, 3), new Vector2(32, 1), new Vector2(29, 3), new Vector2(5, 46), new Vector2(1, 60), new Vector2(4, 73)
        });

        /// <summary>A blade stroke, 128 x 128: a curved line, thin at both ends, from the bottom left to the top right.</summary>
        public static Sprite Swoosh => swoosh != null ? swoosh : swoosh = MakePolygon(128, 128, SwooshPoints());

        static Vector2[] SwooshPoints()
        {
            const int n = 18;
            var p = new Vector2[n * 2];
            for (var i = 0; i < n; i++)
            {
                var t = i / (n - 1f);
                var mid = new Vector2(Mathf.Lerp(6f, 122f, t), 10f + 108f * t + Mathf.Sin(t * Mathf.PI) * 20f);
                var half = Mathf.Sin(Mathf.Pow(t, 1.5f) * Mathf.PI) * 13f + 0.6f;
                var side = new Vector2(-0.68f, 0.73f) * half;
                p[i] = mid + side;
                p[n * 2 - 1 - i] = mid - side;
            }
            return p;
        }

        /// <summary>A thin ring, 128 x 128, for a rim round a ball.</summary>
        public static Sprite Band => band != null ? band : band = MakeBand(128, 9f);

        static Sprite MakeBand(int size, float width)
        {
            var tex = NewTexture(size, size);
            var px = new Color[size * size];
            var r = size * 0.5f;
            for (var y = 0; y < size; y++)
            for (var x = 0; x < size; x++)
            {
                var d = new Vector2(x + 0.5f - r, y + 0.5f - r).magnitude;
                px[y * size + x] = new Color(1f, 1f, 1f, Mathf.Min(Mathf.Clamp01(r - d), Mathf.Clamp01(d - (r - width))));
            }
            tex.SetPixels(px);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
        }

        /// <summary>A shiny ball: a shaded sphere with a bright highlight at the top left. Tint it with the ball's colour.</summary>
        public static Sprite Ball => ball != null ? ball : ball = MakeBall(128);

        static Vector2[] StarPoints(float cx, float cy, float outer, float inner)
        {
            var p = new Vector2[10];
            for (var i = 0; i < 10; i++)
            {
                var a = Mathf.PI * 0.5f + i * Mathf.PI / 5f;
                var r = i % 2 == 0 ? outer : inner;
                p[i] = new Vector2(cx + Mathf.Cos(a) * r, cy + Mathf.Sin(a) * r);
            }
            return p;
        }

        static Sprite MakeBevel(int size, int edge, int radius)
        {
            var tex = NewTexture(size, size);
            var px = new Color[size * size];
            for (var y = 0; y < size; y++)
            for (var x = 0; x < size; x++)
            {
                float l = x, r = size - 1 - x, b = y, t = size - 1 - y;
                var alpha = RoundedAlpha(x, y, size, size, radius);
                float v;
                var m = Mathf.Min(Mathf.Min(l, r), Mathf.Min(b, t));
                if (m >= edge)
                {
                    // the face: a little lighter towards the top, with a soft gloss band
                    var k = (float)y / size;
                    v = 0.84f + 0.08f * k;
                    if (k > 0.55f && k < 0.78f) v += 0.05f;
                }
                else if (m == t) v = 1f;
                else if (m == l) v = 0.95f;
                else if (m == r) v = 0.7f;
                else v = 0.58f;
                px[y * size + x] = new Color(v, v, v, alpha);
            }
            tex.SetPixels(px);
            tex.Apply();
            var border = edge + 1;
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect,
                new Vector4(border, border, border, border));
        }

        static Sprite MakeBall(int size)
        {
            var tex = NewTexture(size, size);
            var px = new Color[size * size];
            var c = (size - 1) * 0.5f;
            var light = new Vector2(c - size * 0.18f, c + size * 0.2f);
            for (var y = 0; y < size; y++)
            for (var x = 0; x < size; x++)
            {
                var d = new Vector2(x - c, y - c).magnitude / (size * 0.5f);
                var alpha = Mathf.Clamp01((1f - d) * size * 0.5f);
                // shaded body: bright near the light, darker towards the lower rim
                var toLight = new Vector2(x, y) - light;
                var shade = Mathf.Lerp(1f, 0.62f, Mathf.Clamp01(toLight.magnitude / (size * 0.85f)));
                // a white highlight spot and a faint rim light at the bottom
                var spot = Mathf.Clamp01(1f - (new Vector2(x, y) - new Vector2(c - size * 0.15f, c + size * 0.2f)).magnitude / (size * 0.22f));
                var rim = Mathf.Clamp01((d - 0.78f) / 0.2f) * Mathf.Clamp01((c - y) / c) * 0.25f;
                var v = Mathf.Clamp01(shade + rim);
                var colour = Color.Lerp(new Color(v, v, v), Color.white, Mathf.Pow(spot, 1.6f) * 0.85f);
                colour.a = alpha;
                px[y * size + x] = colour;
            }
            tex.SetPixels(px);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
        }

        /// <summary>A white filled polygon, smoothed by sampling each pixel 4 x 4 times.</summary>
        static Sprite MakePolygon(int w, int h, Vector2[] poly)
        {
            var tex = NewTexture(w, h);
            var px = new Color[w * h];
            const int S = 4;
            for (var y = 0; y < h; y++)
            for (var x = 0; x < w; x++)
            {
                var hits = 0;
                for (var sy = 0; sy < S; sy++)
                for (var sx = 0; sx < S; sx++)
                    if (Inside(poly, new Vector2(x + (sx + 0.5f) / S, y + (sy + 0.5f) / S))) hits++;
                px[y * w + x] = new Color(1f, 1f, 1f, hits / (float)(S * S));
            }
            tex.SetPixels(px);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100f);
        }

        static bool Inside(Vector2[] poly, Vector2 p)
        {
            var inside = false;
            for (int i = 0, j = poly.Length - 1; i < poly.Length; j = i++)
            {
                var a = poly[i];
                var b = poly[j];
                if ((a.y > p.y) != (b.y > p.y) && p.x < (b.x - a.x) * (p.y - a.y) / (b.y - a.y) + a.x) inside = !inside;
            }
            return inside;
        }

        static float RoundedAlpha(int x, int y, int w, int h, int radius)
        {
            var cx = Mathf.Clamp(x + 0.5f, radius, w - radius);
            var cy = Mathf.Clamp(y + 0.5f, radius, h - radius);
            var d = new Vector2(x + 0.5f - cx, y + 0.5f - cy).magnitude;
            return Mathf.Clamp01(radius - d + 0.5f);
        }

        static Texture2D NewTexture(int w, int h) =>
            new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
    }
}
