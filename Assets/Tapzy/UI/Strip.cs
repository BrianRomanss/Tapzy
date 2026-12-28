using UnityEngine;
using UnityEngine.Sprites;
using UnityEngine.UI;

namespace Tapzy.UI
{
    /// <summary>A picture laid along a path, piece by piece: a snake's skin down its body, a ladder's rungs. Tinted by its colour.</summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class Strip : MaskableGraphic
    {
        Sprite art;
        Vector2[] path;     // from its own middle
        float[] half;       // half the width at every point
        Vector2[] slice;    // for every piece between two points: which part of the picture's height it shows (from, to)
        float bulge = -1f;
        Color bulgeColour;

        public override Texture mainTexture => art != null ? art.texture : s_WhiteTexture;

        public static Strip Lay(Transform parent, string name, string picture, Color colour, Vector2[] path, float[] half, Vector2[] slice)
        {
            // as large as what it draws, or a mask would think it is out of sight
            var reach = Vector2.one;
            for (var i = 0; i < path.Length; i++) reach = Vector2.Max(reach, new Vector2(Mathf.Abs(path[i].x), Mathf.Abs(path[i].y)) + Vector2.one * half[i]);
            var s = Ui.Node(parent, name, Vector2.zero, reach * 2f).gameObject.AddComponent<Strip>();
            s.art = Art.Get(picture);
            s.color = colour;
            s.raycastTarget = false;
            s.path = path;
            s.half = half;
            s.slice = slice;
            return s;
        }

        /// <summary>Something this colour is stuck inside, at this point of the path. -1 for nothing.</summary>
        public void Bulge(float at, Color colour)
        {
            bulge = at;
            bulgeColour = colour;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            if (path == null || path.Length < 2) return;
            var uv = art != null ? DataUtility.GetOuterUV(art) : new Vector4(0f, 0f, 1f, 1f);
            for (var i = 0; i + 1 < path.Length; i++)
            {
                End(vh, i, uv, slice[i].x);
                End(vh, i + 1, uv, slice[i].y);
                var v = i * 4;
                vh.AddTriangle(v, v + 2, v + 3);
                vh.AddTriangle(v, v + 3, v + 1);
            }
        }

        void End(VertexHelper vh, int i, Vector4 uv, float height)
        {
            var along = path[Mathf.Min(i + 1, path.Length - 1)] - path[Mathf.Max(i - 1, 0)];
            var swell = bulge < 0f ? 0f : Mathf.Max(0f, 1f - Mathf.Abs(i - bulge) / 3.5f);
            var side = new Vector2(-along.y, along.x).normalized * (half[i] + 13f * swell);
            Color32 c = Color.Lerp(color, bulgeColour, swell);
            var y = Mathf.Lerp(uv.y, uv.w, height);
            vh.AddVert(path[i] + side, c, new Vector2(uv.x, y));
            vh.AddVert(path[i] - side, c, new Vector2(uv.z, y));
        }
    }

    /// <summary>One snake as Snakes &amp; Ladders and the shop draw it: a patterned body that tapers off, and a head that looks away from it.</summary>
    public sealed class SnakeArt
    {
        const float Step = 11f;   // from one point of the body to the next
        const int Diamond = 4;    // steps to one diamond of the pattern

        /// <summary>Points from the head (0) to the tip of the tail.</summary>
        public Vector2[] path;
        public Strip body;
        /// <summary>Turned so that up is the way the snake looks.</summary>
        public RectTransform head;
        public Image mouth, tongue;
        float facing;

        public static SnakeArt Draw(Transform parent, Vector2 head, Vector2 tail, Color colour, float thick = 1f)
        {
            var along = tail - head;
            var length = along.magnitude;
            var side = new Vector2(-along.y, along.x) / length;
            var count = Mathf.Max(6, Mathf.CeilToInt(length / (Step * thick)));
            var waves = Mathf.Clamp(length / (230f * thick), 0.75f, 2f);
            var s = new SnakeArt { path = new Vector2[count + 1] };
            var half = new float[count + 1];
            var slice = new Vector2[count];
            for (var i = 0; i <= count; i++)
            {
                var t = i / (float)count;
                s.path[i] = head + along * t + side * (Mathf.Sin(t * Mathf.PI * 2f * waves) * 24f * thick * Mathf.Sin(t * Mathf.PI));
                half[i] = thick * (t < 0.4f ? Mathf.Lerp(18f, 22f, t / 0.4f) : Mathf.Lerp(22f, 3f, Mathf.Pow((t - 0.4f) / 0.6f, 1.4f)));
                if (i < count) slice[i] = new Vector2(i % Diamond, i % Diamond + 1) / Diamond;
            }
            s.body = Strip.Lay(parent, "Snake", "snake_body", colour, s.path, half, slice);

            var look = s.path[0] - s.path[Mathf.Min(4, count)];
            s.facing = Mathf.Atan2(look.y, look.x) * Mathf.Rad2Deg - 90f;
            s.head = Ui.Node(parent, "Head", head, Vector2.one * 92f * thick);
            s.tongue = Part(s.head, "snake_tongue", new Vector2(0f, 38f) * thick, new Vector2(22f, 33f) * thick, Color.white);
            s.tongue.rectTransform.pivot = new Vector2(0.5f, 0f);
            Part(s.head, "snake_head", Vector2.zero, Vector2.one * 92f * thick, colour);
            Part(s.head, "snake_face", Vector2.zero, Vector2.one * 92f * thick, Color.white);
            s.mouth = Part(s.head, "snake_mouth", new Vector2(0f, 24f) * thick, Vector2.one * 66f * thick, Color.white);
            s.mouth.SetScale(0f);
            s.Turn(0f);
            return s;
        }

        /// <summary>Turns the head this many degrees away from straight ahead.</summary>
        public void Turn(float degrees) => head.localEulerAngles = new Vector3(0f, 0f, facing + degrees);

        static Image Part(Transform parent, string art, Vector2 pos, Vector2 size, Color colour)
        {
            var img = Ui.Box(parent, colour, pos, size, null, false);
            img.sprite = Art.Get(art);
            img.raycastTarget = false;
            return img;
        }

        /// <summary>A ladder from the middle of one square to the middle of another. <paramref name="rungs"/>: how many it has.</summary>
        public static Strip Ladder(Transform parent, Vector2 foot, Vector2 top, Color colour, out int rungs, float width = 66f)
        {
            var dir = (top - foot).normalized;
            Vector2 a = foot - dir * width * 0.35f, b = top + dir * width * 0.35f;
            var end = width * 0.5f; // the picture's first and last quarter: the rails without a rung
            var length = (b - a).magnitude - end * 2f;
            rungs = Mathf.Max(1, Mathf.RoundToInt(length / (width * 0.62f)));
            var path = new Vector2[rungs + 3];
            var half = new float[rungs + 3];
            var slice = new Vector2[rungs + 2];
            path[0] = a;
            for (var i = 0; i <= rungs; i++) path[i + 1] = a + dir * (end + length * i / rungs);
            path[rungs + 2] = b;
            for (var i = 0; i < half.Length; i++) half[i] = width * 0.5f;
            for (var i = 0; i < slice.Length; i++) slice[i] = i == 0 ? new Vector2(0f, 0.25f) : i == rungs + 1 ? new Vector2(0.75f, 1f) : new Vector2(0.25f, 0.75f);
            return Strip.Lay(parent, "Ladder", "snakes_ladder", colour, path, half, slice);
        }
    }
}
