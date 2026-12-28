using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Tapzy.UI
{
    /// <summary>
    /// A rounder, thicker text outline than Unity's own: eight copies instead of four, sitting slightly low so the
    /// lettering looks solid. effectDistance.x is its thickness.
    /// </summary>
    public class Rim : Outline
    {
        static readonly List<UIVertex> verts = new List<UIVertex>();

        public override void ModifyMesh(VertexHelper vh)
        {
            if (!IsActive()) return;
            verts.Clear();
            vh.GetUIVertexStream(verts);
            var count = verts.Count;
            if (count == 0) return;
            if (verts.Capacity < count * 9) verts.Capacity = count * 9;
            var d = Mathf.Abs(effectDistance.x);
            int start = 0, end = count;
            for (var i = 0; i < 8; i++)
            {
                var a = i * Mathf.PI * 0.25f;
                ApplyShadowZeroAlloc(verts, effectColor, start, end, Mathf.Cos(a) * d, Mathf.Sin(a) * d - d * 0.35f);
                start = end;
                end = verts.Count;
            }
            vh.Clear();
            vh.AddUIVertexTriangleStream(verts);
        }
    }
}
