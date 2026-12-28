using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Tapzy.Games.JuiceSlash
{
    /// <summary>
    /// The blade's path as one smooth ribbon: thin where it began, full behind the finger, a sharp point at the finger itself.
    /// A soft glow in the trail skin's colour lies under a solid core. Old parts thin out and vanish.
    /// </summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class BladeRibbon : MaskableGraphic
    {
        struct Point { public Vector2 pos; public float width, age; public bool start; }

        const int Smooth = 4; // pieces per finger step, so a fast swipe is a curve and not a row of corners
        readonly List<Point> points = new List<Point>();
        readonly List<Vector3> path = new List<Vector3>(); // x, y, half width

        public Color glow = Color.white, core = Color.white;
        public float life = 0.2f;

        public bool Empty => points.Count == 0;

        /// <summary>A new stroke starts here; one still fading keeps fading.</summary>
        public void Begin(Vector2 at) => points.Add(new Point { pos = at, start = true });

        public void Add(Vector2 to, float width)
        {
            if (points.Count > 0 && points[points.Count - 1].start)
            {
                // the stroke's first point takes the width of its first step
                var first = points[points.Count - 1];
                first.width = width;
                points[points.Count - 1] = first;
            }
            points.Add(new Point { pos = to, width = width });
            SetVerticesDirty();
        }

        public void Tick(float dt)
        {
            if (points.Count == 0) return;
            for (var i = 0; i < points.Count; i++)
            {
                var p = points[i];
                p.age += dt;
                points[i] = p;
            }
            var gone = 0;
            while (gone < points.Count && points[gone].age >= life) gone++;
            if (gone > 0)
            {
                // what is left of a stroke whose beginning has faded is still a stroke
                if (gone < points.Count && !points[gone].start)
                {
                    var p = points[gone];
                    p.start = true;
                    points[gone] = p;
                }
                points.RemoveRange(0, gone);
            }
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            for (var a = 0; a < points.Count;)
            {
                var b = a + 1;
                while (b < points.Count && !points[b].start) b++;
                if (b - a >= 2) Stroke(vh, a, b);
                a = b;
            }
        }

        void Stroke(VertexHelper vh, int a, int b)
        {
            path.Clear();
            for (var i = a; i < b - 1; i++)
            {
                Vector2 p0 = points[Mathf.Max(a, i - 1)].pos, p1 = points[i].pos, p2 = points[i + 1].pos, p3 = points[Mathf.Min(b - 1, i + 2)].pos;
                for (var k = 0; k < Smooth; k++)
                {
                    var t = k / (float)Smooth;
                    var at = 0.5f * (2f * p1 + (p2 - p0) * t + (2f * p0 - 5f * p1 + 4f * p2 - p3) * (t * t) + (3f * p1 - p0 - 3f * p2 + p3) * (t * t * t));
                    var width = Mathf.Lerp(Half(points[i]), Half(points[i + 1]), t);
                    path.Add(new Vector3(at.x, at.y, width));
                }
            }
            var last = points[b - 1];
            path.Add(new Vector3(last.pos.x, last.pos.y, Half(last)));
            for (var i = 0; i < path.Count; i++)
            {
                var u = i / (float)(path.Count - 1);
                var p = path[i];
                p.z *= Mathf.Min(Mathf.Pow(u / 0.8f, 0.7f), Mathf.Lerp(0.12f, 1f, (1f - u) / 0.2f));
                path[i] = p;
            }
            // the glow is bright along its middle and gone at its edges
            Band(vh, 2.6f, glow, 0f);
            Band(vh, 1f, core, 1f);
        }

        float Half(Point p) => p.width * 0.5f * Mathf.Clamp01(1f - p.age / life);

        void Band(VertexHelper vh, float scale, Color middle, float edgeAlpha)
        {
            var from = vh.currentVertCount;
            Color32 mid = middle * color, edge = new Color(middle.r, middle.g, middle.b, middle.a * edgeAlpha) * color;
            for (var i = 0; i < path.Count; i++)
            {
                Vector2 p = path[i], along = (Vector2)path[Mathf.Min(i + 1, path.Count - 1)] - (Vector2)path[Mathf.Max(i - 1, 0)];
                var side = along.sqrMagnitude > 0.001f ? new Vector2(-along.y, along.x).normalized * (path[i].z * scale) : Vector2.zero;
                vh.AddVert(p + side, edge, Vector2.zero);
                vh.AddVert(p, mid, Vector2.zero);
                vh.AddVert(p - side, edge, Vector2.zero);
                if (i == 0) continue;
                var v = from + i * 3;
                vh.AddTriangle(v - 3, v, v + 1);
                vh.AddTriangle(v - 3, v + 1, v - 2);
                vh.AddTriangle(v - 2, v + 1, v + 2);
                vh.AddTriangle(v - 2, v + 2, v - 1);
            }
        }
    }
}
