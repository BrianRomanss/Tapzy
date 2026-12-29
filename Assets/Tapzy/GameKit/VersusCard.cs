using Tapzy.UI;
using UnityEngine;
using UnityEngine.UI;

namespace Tapzy.GameKit
{
    /// <summary>
    /// One of the two players of a table seen from above (Carrom, Pool), in the look of the dice games' cards: their face at the
    /// outer edge with the turn clock round it, their name, and a row the game fills with their coins or balls. The right
    /// player's card is the mirror of the left one's. A gold rim lights up round whoever shoots.
    /// </summary>
    public sealed class VersusCard
    {
        public readonly RectTransform node;
        public readonly PlayerBadge badge;
        readonly Image gold, glow;
        readonly Text name;
        readonly float side;      // -1: the left card, 1: the right one
        readonly float from, to;  // the room beside the face, measured from the face outwards to the middle of the screen
        readonly float high;

        /// <param name="aside">Room kept free at the inner end of the name's line, for a number.</param>
        public VersusCard(Transform parent, Vector2 at, Vector2 size, bool right, string who, Color colour, float face, float aside = 0f)
        {
            side = right ? 1f : -1f;
            high = size.y;
            glow = Ui.Box(parent, Color.clear, at, new Vector2(size.x * 1.2f, size.y * 1.6f), null, false);
            glow.sprite = Plates.Glow;
            glow.transform.SetAsFirstSibling(); // light on the background only
            node = Ui.Node(parent, right ? "Card right" : "Card left", at, size);
            gold = Kit.Plate(node, Theme.Coin, new Vector2(0f, -1f), size + new Vector2(24f, 24f), 50f, null, 8f, false);
            Kit.OutlinedCard(node, Vector2.zero, size, colour, null, 7f);

            var faceAt = size.x * 0.5f - face * 0.68f - 10f;
            badge = new PlayerBadge(node, new Vector2(side * faceAt, 3f), face);
            from = faceAt - face * 0.68f - 9f;
            to = -size.x * 0.5f + 17f;
            var wide = from - to - aside;
            name = Ui.Label(node, who, 44, Theme.Text, new Vector2(side * (from - wide * 0.5f), high * 0.2f), new Vector2(wide, 62f),
                right ? TextAnchor.MiddleRight : TextAnchor.MiddleLeft, bold: true);
            Ui.FitLine(name, 24);
        }

        /// <summary>The place of number k of n in the row under the name, counted from the face.</summary>
        public Vector2 Spot(int k, int n)
        {
            var gap = Gap(n);
            return new Vector2(side * (from - gap * (k + 0.5f)), -high * 0.2f);
        }

        /// <summary>How far apart n things in the row stand.</summary>
        public float Gap(int n) => Mathf.Min((from - to) / n, 46f);

        /// <summary>The middle of the room kept free beside the name.</summary>
        public Vector2 Aside(float width) => new Vector2(side * (to + width * 0.5f), high * 0.2f);

        /// <summary>Call every frame. See <see cref="PlayerBadge.Tick"/>.</summary>
        public void Tick(bool active, float left, bool hurry, float dt, float time)
        {
            badge.Tick(active, left, hurry, dt, time);
            gold.Show(active);
            glow.color = Theme.Coin.Alpha(active ? 0.4f + 0.2f * (0.5f + 0.5f * Mathf.Sin(time * 5f)) : 0f);
            name.color = active ? Theme.Text : Theme.TextDim;
        }
    }
}
