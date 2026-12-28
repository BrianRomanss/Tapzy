using Tapzy.UI;
using UnityEngine;
using UnityEngine.UI;

namespace Tapzy.GameKit
{
    /// <summary>
    /// A player at the top of a two-player table (Carrom, Pool): their face inside a ring that drains with the turn clock, and
    /// a green glow while it is their turn.
    /// </summary>
    public sealed class PlayerBadge
    {
        readonly Image glow, ring, back;
        readonly RectTransform face;
        float beat;

        public PlayerBadge(Transform parent, Vector2 at, float size)
        {
            glow = Ui.Disc(parent, Color.clear, at, size * 1.62f);
            glow.sprite = Plates.Glow;
            Kit.Dot(parent, Theme.Outline, at, size * 1.36f);
            back = Kit.Dot(parent, Theme.Inset, at, size * 1.29f);
            ring = Kit.Dot(parent, Theme.Good, at, size * 1.29f);
            ring.type = Image.Type.Filled;
            ring.fillMethod = Image.FillMethod.Radial360;
            ring.fillOrigin = (int)Image.Origin360.Top;
            ring.fillClockwise = false;
            face = Ui.Node(parent, "Badge", at, new Vector2(size, size));
            Kit.Dot(face, Theme.Outline, Vector2.zero, size + 10f);
            foreach (var g in new Graphic[] { glow, ring, back }) g.raycastTarget = false;
        }

        /// <summary>Where the face (and a small sign for the player's colour) goes.</summary>
        public RectTransform Face => face;

        /// <summary>A second gone in the last few: the ring thumps.</summary>
        public void Beat() => beat = 1f;

        /// <param name="active">It is this player's turn.</param>
        /// <param name="left">How much of the turn clock is left, 0 to 1; 1 while a shot plays out.</param>
        /// <param name="hurry">The clock is nearly out.</param>
        public void Tick(bool active, float left, bool hurry, float dt, float time)
        {
            beat = Mathf.Max(0f, beat - dt * 3f);
            var punch = active && hurry ? beat * 0.12f : 0f;
            ring.fillAmount = active ? left : 0f;
            ring.color = hurry ? Theme.Bad : Theme.Good;
            ring.SetScale(1f + punch);
            face.SetScale(active ? 1f + punch : 0.9f);
            glow.color = Theme.Good.Alpha(active ? 0.65f + 0.2f * Mathf.Sin(time * 5f) : 0f);
        }
    }
}
