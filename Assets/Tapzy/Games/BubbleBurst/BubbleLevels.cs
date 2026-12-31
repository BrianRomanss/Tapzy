using System.Collections.Generic;
using UnityEngine;

namespace Tapzy.Games.BubbleBurst
{
    /// <summary>
    /// A random level on paper: its bubbles, how many shots it gives and the scores that light its stars. Each one mixes a
    /// shape (15), a colour pattern (4) and a difficulty. Harder levels have more rows, more colours, more stone edges,
    /// tighter pars and colours that keep to their pattern less.
    /// </summary>
    public sealed class LevelPlan
    {
        public const int Cols = 10;
        public const int Empty = -1, Stone = -5;
        public const int ClearBonus = 500, ShotBonus = 100;
        public const int Layouts = 15, Patterns = 4;
        /// <summary>The difficulties a random level is drawn from. In simulation a player who aims well clears about 9 in 10 of the easiest and 7 in 10 of the hardest.</summary>
        public const int Easiest = 1, Hardest = 30;
        const int Palette = 6;

        /// <summary>From the ceiling down. Odd rows sit half a bubble to the right and hold one less. A palette index, Stone or Empty.</summary>
        public readonly List<int[]> rows = new List<int[]>();
        /// <summary>The palette indices this level uses.</summary>
        public readonly List<int> colours = new List<int>();
        /// <summary>Scores for 1, 2 and 3 stars: a plain clear, then a clear with shots to spare.</summary>
        public readonly int[] marks = new int[3];
        public readonly int par, shotLimit;

        public LevelPlan(System.Random rng) : this(rng, rng.Next(Easiest, Hardest + 1), rng.Next(Layouts), rng.Next(Patterns)) { }

        /// <summary>A random level of this difficulty (n), shape and colour pattern.</summary>
        public LevelPlan(System.Random rng, int n, int layout, int pattern)
        {
            Pick(colours, Mathf.Min(6, 3 + n / 12), Palette, rng);
            var rowCount = Mathf.Max(LayoutRows[layout], Mathf.Min(layout == 4 ? 8 : 10, 4 + n / 6));
            var tidy = 0.94 - n * 0.0065;
            var stoneOdds = n < 3 ? 0.0 : Mathf.Min(0.7f, 0.35f + n * 0.01f);
            for (var r = 0; r < rowCount; r++)
            {
                var row = new int[Cols];
                for (var c = 0; c < Cols; c++) row[c] = Empty;
                rows.Add(row);
                for (var c = 0; c < ColsIn(r); c++)
                {
                    var u = Across(r, c);
                    if (!InLayout(layout, r, c, u, rowCount)) continue;
                    // stones line the side edges below the top row (the top row never holds one, so a level can always be cleared)
                    var edge = c == 0 || c == ColsIn(r) - 1;
                    if (edge && r > 0 && rng.NextDouble() < stoneOdds)
                    {
                        row[c] = Stone;
                        continue;
                    }
                    // bands of colour or short runs, so a level reads as designed rather than noise
                    row[c] = pattern > 0 && rng.NextDouble() < tidy ? colours[Band(pattern, r, u) % colours.Count]
                        : c > 0 && row[c - 1] >= 0 && rng.NextDouble() < 0.45 ? row[c - 1] : colours[rng.Next(colours.Count)];
                }
            }
            DropLoose();
            var count = 0;
            foreach (var row in rows)
                foreach (var cell in row)
                    if (cell != Empty) count++;
            // thin layouts (pillars, chevrons) leave less to match against, so they take more shots per bubble
            var thin = layout == 4 || layout == 12 ? 1.3f : 1f;
            par = Mathf.Max(8, Mathf.RoundToInt(count / (2.6f + n * 0.01f) * thin));
            shotLimit = Mathf.CeilToInt(par * 1.5f) + 6;
            var plain = count * 10 + ClearBonus;
            marks[0] = plain;
            marks[1] = plain + ShotBonus * (shotLimit - Mathf.CeilToInt(par * 1.5f));
            marks[2] = plain + ShotBonus * (shotLimit - par);
        }

        public static int ColsIn(int r) => (r & 1) == 1 ? Cols - 1 : Cols;

        /// <summary>How many bubbles right of the middle a place is.</summary>
        public static float Across(int r, int c) => ((r & 1) == 1 ? -4f : -4.5f) + c;

        /// <summary>Picks this many of the palette's colours.</summary>
        public static void Pick(List<int> into, int count, int palette, System.Random rng)
        {
            into.Clear();
            var all = new List<int>();
            for (var i = 0; i < palette; i++) all.Add(i);
            while (into.Count < count && all.Count > 0)
            {
                var k = rng.Next(all.Count);
                into.Add(all[k]);
                all.RemoveAt(k);
            }
        }

        /// <summary>Anything that does not reach the ceiling would fall at once: drop it from the design.</summary>
        void DropLoose()
        {
            var held = new HashSet<Vector2Int>();
            var list = new List<Vector2Int>();
            void Hold(int r, int c)
            {
                if (r >= 0 && r < rows.Count && c >= 0 && c < ColsIn(r) && rows[r][c] != Empty && held.Add(new Vector2Int(r, c))) list.Add(new Vector2Int(r, c));
            }
            for (var c = 0; c < Cols; c++) Hold(0, c);
            for (var i = 0; i < list.Count; i++)
            {
                int r = list[i].x, c = list[i].y, a = (r & 1) == 1 ? 0 : -1; // an odd row sits between columns c and c + 1 of its neighbours
                Hold(r, c - 1);
                Hold(r, c + 1);
                for (var side = 0; side < 2; side++)
                {
                    Hold(r - 1, c + a + side);
                    Hold(r + 1, c + a + side);
                }
            }
            for (var r = 0; r < rows.Count; r++)
            for (var c = 0; c < Cols; c++)
                if (!held.Contains(new Vector2Int(r, c))) rows[r][c] = Empty;
            while (rows.Count > 0 && System.Array.TrueForAll(rows[rows.Count - 1], cell => cell == Empty)) rows.RemoveAt(rows.Count - 1);
        }

        /// <summary>The fewest rows each layout needs to be recognisable.</summary>
        static readonly int[] LayoutRows = { 4, 4, 5, 4, 4, 6, 5, 5, 6, 4, 5, 7, 6, 5, 8 };

        /// <summary>Whether a layout has a bubble here: row r of rows, column c, u bubbles right of the middle.</summary>
        static bool InLayout(int layout, int r, int c, float u, int rows)
        {
            var a = Mathf.Abs(u);
            var mid = (rows - 1) * 0.5f;
            switch (layout)
            {
                case 1: return a <= (rows < 6 ? rows - r + 0.5f : (rows - r) * 4.8f / rows + 0.4f);  // hanging triangle
                case 2: return r % 3 != 2 || c % 2 == 0;                                             // shelves
                case 3: return a > 1.2f || r < 2;                                                    // split curtains
                case 4: return r == 0 || (int)(u + 5f) % 3 != 2;                                     // pillars
                case 5: return a >= 1.7f || r < 2 || r >= rows - 1;                                  // window
                case 6: return r < rows - Mathf.Abs((u + 4.5f) % 4.5f - 2.25f) * rows * 0.28f;       // two teeth
                case 7: return Mathf.Min(Mathf.Abs(u - 2.5f), Mathf.Abs(u + 2.5f)) <= (rows - r) * 2.2f / rows + 0.3f; // two bunches
                case 8: return a <= 1.2f + Mathf.Abs(r - mid) * 3.4f / mid;                          // hourglass
                case 9: return r == 0 || (r + c) % 4 != 3;                                           // speckled gaps
                case 10: return u + 4.5f <= 9f - r * 7f / rows;                                      // stairs
                case 11: return a / 4.9f + Mathf.Abs(r - mid) / (mid + 1.6f) <= 1.02f;               // diamond
                case 12: return r == 0 || (r + a * 0.9f) % 4f < 2.9f;                                // chevrons
                case 13: return r < rows * (0.62f + 0.38f * Mathf.Cos(u * 2.1f));                    // waves
                case 14:                                                                             // heart
                    if (r == 0) return a >= 1f && a <= 3.2f;
                    var fall = r > 1.2f ? 1f - Mathf.Pow((r - 1.2f) / (rows - 0.6f), 1.25f) : 1f;
                    return a <= 4.7f * Mathf.Sqrt(Mathf.Max(0f, fall));
                default: return true;                                                                // a full wall
            }
        }

        /// <summary>Which band of a colour pattern a bubble is in: 1 arches, 2 slanted stripes, 3 blocks out from the middle (0 has none).</summary>
        static int Band(int pattern, int r, float u)
        {
            var a = Mathf.Abs(u);
            return pattern == 1 ? (r + (int)a) / 2 : pattern == 2 ? (int)(u + 5f + r * 0.5f) / 2 : (int)(a + 0.5f) / 2 + r / 3;
        }
    }
}
