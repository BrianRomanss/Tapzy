using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Tapzy.UI
{
    /// <summary>
    /// What every skin looks like: the colours and small details behind a skin's key ("night_garden", "gold_dice").
    /// The games draw with these and the Shop draws its previews with the same ones, so a preview is always true.
    /// Carrom boards, pool tables and cues are textures named after the skin instead (see Tools/Blender).
    /// </summary>
    public static class Looks
    {
        /// <summary>
        /// The set from the calendar's 28-day chest ("December Gold"). It works in every game: gold, with the month's
        /// gem colour beside it, which arrives as the skin's own colour.
        /// </summary>
        public const string Month = "month_gold";

        public static readonly Color Gold = Theme.Hex("FFC83A"), PaleGold = Theme.Hex("FFE9A3"), DeepGold = Theme.Hex("D98E14");

        // ---------- colours for the solo games ----------

        static readonly Color[] BrightBlocks = Hexes("EF4747", "9B51E0", "2BB8EA", "3CC45A", "F5841F", "F7C21B", "3E74E8");
        static readonly Color[] GlossyBubbles = Hexes("E8364A", "2E6CE6", "3DBA4A", "F4B41A", "9B4DDB", "33C8F0");

        /// <summary>Block Burst's block colours.</summary>
        public static Color[] Blocks(string look, Color gem)
        {
            switch (look)
            {
                case "pastel_blocks": return Hexes("FFB3C7", "B3E5FF", "C8F7C5", "FFF1A8", "D9C2FF", "FFD1A8");
                case "wooden_blocks": return Hexes("C8935A", "A9713D", "E0B27A", "8B5A2B", "D9A066", "B07A47");
                case "jelly_blocks": return Hexes("FF4D8D", "4DD8FF", "7CFF8A", "FFE14D", "C07CFF", "FF9A4D");
                case "neon_blocks": return Hexes("FF2BD6", "00F0FF", "39FF14", "FFF000", "B026FF", "FF6A00");
                case "galaxy_blocks": return Hexes("6E3BD8", "3A2A8C", "9B5CFF", "2F5BD3", "C04AE0", "5B3FD0");
                case Month: return new[] { Gold, gem, Theme.Hex("FFF3D0"), DeepGold, gem.Shade(0.7f), Theme.Hex("FFDF7A") };
                default: return BrightBlocks;
            }
        }

        /// <summary>Bubble Pop's six bubble colours. They decide what matches, so every set keeps them far apart.</summary>
        public static Color[] Bubbles(string look)
        {
            switch (look)
            {
                case "fruit_bubbles": return Hexes("E8304F", "3B5BDB", "8BD13A", "FFE03A", "7B3FA0", "FF8C1A");
                case "glass_bubbles": return Hexes("FF8FB5", "8FEAFF", "B5FF9A", "FFE98A", "CFAEFF", "FFC28A");
                case "planet_bubbles": return Hexes("D9467A", "2F80ED", "3FAE5A", "E8B93A", "7A4FD0", "E06A2C");
                case "candy_bubbles": return Hexes("FF6FB5", "6FD8FF", "8CF27A", "FFE66F", "C48CFF", "FFB36F");
                case "rainbow_bubbles": return Hexes("FF1F6B", "1FD1FF", "4DFF1F", "FFE600", "A64DFF", "FF7A00");
                default: return GlossyBubbles; // the month's set keeps these and adds a gold rim (see BubbleRim)
            }
        }

        /// <summary>The month's bubbles wear a gold rim.</summary>
        public static void BubbleRim(string look, Transform bubble, float diameter)
        {
            if (look != Month) return;
            var rim = Kit.Ring(bubble, Gold, Vector2.zero, diameter);
            rim.sprite = Shapes.Band;
            rim.raycastTarget = false;
        }

        /// <summary>Blade Spin: the blade's metal.</summary>
        public static Color Blade(string look, Color? colour) => look == Month ? Gold : colour ?? Theme.Text;

        /// <summary>Juice Slash: the glow around the blade's trail. The free one is plain white.</summary>
        public static Color Trail(Color? colour) => colour ?? Color.white;

        /// <summary>Blade Spin: the log's picture, and the colour of the chips that fly off it.</summary>
        public static string Log(string look, out Color chips)
        {
            switch (look)
            {
                case "birch_log":
                    chips = Theme.Hex("F7E3BC");
                    return "blade_log_birch";
                case "stone_log":
                    chips = Theme.Hex("B4B9C2");
                    return "blade_log_stone";
                case Month:
                    chips = Theme.Hex("FFD452");
                    return "blade_log_month_gold";
                default:
                    chips = Theme.Hex("EDB673");
                    return "blade_log_oak";
            }
        }

        // ---------- board games ----------

        /// <summary>A die's colour. The month's die is gold; <see cref="Gems"/> puts the gem glints on it.</summary>
        public static Color Dice(string look, Color? colour) => look == Month ? Theme.Hex("FFD45E") : colour ?? Color.white;

        /// <summary>Glints in the month's gem colour round something gold. Does nothing for any other skin.</summary>
        public static void Gems(string look, Transform parent, Color gem, float size)
        {
            if (look != Month) return;
            var at = new[] { new Vector3(-0.36f, 0.34f, 0.3f), new Vector3(0.4f, 0.16f, 0.22f), new Vector3(0.26f, -0.38f, 0.26f) };
            for (var i = 0; i < at.Length; i++)
            {
                var pos = new Vector2(at[i].x, at[i].y) * size;
                var glint = Ui.Box(parent, gem, pos, Vector2.one * at[i].z * size, null, false);
                glint.name = "Gem";
                glint.sprite = Shapes.Sparkle;
                glint.raycastTarget = false;
                glint.gameObject.AddComponent<Twinkle>().offset = i * 2.1f;
            }
        }

        /// <summary>Ludo's plain squares and the frame round the board.</summary>
        public static void LudoBoard(string look, Color gem, out Color cell, out Color frame)
        {
            switch (look)
            {
                case "marble_board":
                    cell = Theme.Hex("ECE7DE");
                    frame = Theme.Hex("8C8478");
                    break;
                case "night_garden":
                    cell = Theme.Hex("3E6B52");
                    frame = Theme.Hex("1F3B2C");
                    break;
                case Month:
                    cell = Color.Lerp(Color.white, gem, 0.24f);
                    frame = Gold;
                    break;
                default:
                    cell = Theme.Hex("EEF2FF");
                    frame = Theme.Panel;
                    break;
            }
        }

        /// <summary>The colours of Ludo's four corners, from the bottom left, clockwise.</summary>
        public static readonly Color[] LudoCorners = { Theme.Hex("2F86FF"), Theme.Hex("FF3D6E"), Theme.Hex("3FCB5C"), Theme.Hex("FFC91F") };

        /// <summary>One look of the Snakes &amp; Ladders board.</summary>
        public struct SnakesBoard
        {
            public string name;
            /// <summary>The picture behind the board: "snakes_bg_" + this.</summary>
            public string backdrop;
            public Color cellA, cellB, frame, number, ladder;
            public Color[] snakes;
        }

        /// <summary>The free Snakes boards, which take turns week by week.</summary>
        public static readonly SnakesBoard[] FreeSnakesBoards =
        {
            new SnakesBoard
            {
                name = "Jungle", backdrop = "jungle", cellA = Theme.Hex("2E7D4F"), cellB = Theme.Hex("3FA266"), frame = Theme.Hex("1E4D33"),
                number = Theme.Hex("CFF5DC"), ladder = Theme.Hex("E8B04A"), snakes = Hexes("FF5A5A", "FFB347", "B56BFF", "4FC3F7")
            },
            new SnakesBoard
            {
                name = "Candy", backdrop = "candy", cellA = Theme.Hex("F48FB1"), cellB = Theme.Hex("F8BBD0"), frame = Theme.Hex("AD1457"),
                number = Theme.Hex("6A1B4D"), ladder = Theme.Hex("8D6E63"), snakes = Hexes("7E57C2", "26A69A", "FF7043", "42A5F5")
            }
        };

        static readonly SnakesBoard SpaceBoard = new SnakesBoard
        {
            name = "Space", backdrop = "space", cellA = Theme.Hex("283593"), cellB = Theme.Hex("3949AB"), frame = Theme.Hex("12123A"),
            number = Theme.Hex("B9B0E8"), ladder = Theme.Hex("B0BEC5"), snakes = Hexes("FF4D6D", "3DDC84", "FFC233", "3FE0F5")
        };

        static readonly SnakesBoard DesertBoard = new SnakesBoard
        {
            name = "Desert", backdrop = "desert", cellA = Theme.Hex("D9A35B"), cellB = Theme.Hex("E8BE7D"), frame = Theme.Hex("8A5A2B"),
            number = Theme.Hex("5A3A1A"), ladder = Theme.Hex("6D4C41"), snakes = Hexes("2E7D32", "C62828", "6A1B9A", "1565C0")
        };

        /// <summary>The Snakes &amp; Ladders board for a skin; the free ones change with <paramref name="week"/>.</summary>
        public static SnakesBoard SnakesLook(string look, Color gem, int week = 0)
        {
            switch (look)
            {
                case "space_board": return SpaceBoard;
                case "desert_board": return DesertBoard;
                case Month:
                    return new SnakesBoard
                    {
                        name = "Gold", backdrop = "space", cellA = Theme.Hex("F2B632"), cellB = Theme.Hex("FFD979"), frame = gem.Shade(0.55f),
                        number = Theme.Hex("6B3F08"), ladder = Theme.Hex("8A4B12"), snakes = Hexes("D7263D", "1E8A5A", "6A3FC0", "1F6FD1")
                    };
                default:
                    var n = FreeSnakesBoards.Length;
                    return FreeSnakesBoards[(week % n + n) % n];
            }
        }

        /// <summary>The snakes' colours: a snake skin's own, or the board's.</summary>
        public static Color[] Snakes(string look, Color gem, SnakesBoard board)
        {
            switch (look)
            {
                case "coral_snakes": return Hexes("FF7F6E", "FF9E80", "F06292", "FFAB91");
                case "neon_snakes": return Hexes("3FE0F5", "FF4DB8", "A6F04A", "FFE14D");
                case Month: return new[] { Gold, gem, PaleGold, gem.Shade(0.65f) };
                default: return board.snakes;
            }
        }

        // ---------- small boards for the shop, drawn once each ----------

        static readonly Dictionary<string, Sprite> boards = new Dictionary<string, Sprite>();

        /// <summary>The whole Ludo board in small, square for square as the game lays it out.</summary>
        public static Sprite LudoPicture(string look, Color gem)
        {
            LudoBoard(look, gem, out var cell, out var frame);
            return Board("ludo " + look + ColorUtility.ToHtmlStringRGB(gem), 15, frame, (x, y) =>
            {
                bool left = x < 6, right = x > 8, low = y < 6, high = y > 8;
                if ((left || right) && (low || high))
                {
                    // a corner base with its inner yard
                    var corner = LudoCorners[left ? (low ? 0 : 1) : high ? 2 : 3];
                    int ix = left ? x : x - 9, iy = low ? y : y - 9;
                    return ix > 0 && ix < 5 && iy > 0 && iy < 5 ? cell : corner;
                }
                if (!left && !right && !low && !high) return Theme.Coin; // home
                // the coloured lanes to home, and each colour's first square
                if (x == 7 && y > 0 && low || x == 6 && y == 1) return LudoCorners[0];
                if (y == 7 && x > 0 && left || x == 1 && y == 8) return LudoCorners[1];
                if (x == 7 && y < 14 && high || x == 8 && y == 13) return LudoCorners[2];
                if (y == 7 && x < 14 && right || x == 13 && y == 6) return LudoCorners[3];
                return cell;
            });
        }

        /// <summary>The empty Snakes &amp; Ladders board in small.</summary>
        public static Sprite SnakesPicture(string look, Color gem)
        {
            var board = SnakesLook(look, gem);
            return Board("snakes " + look + ColorUtility.ToHtmlStringRGB(gem), 10, board.frame, (x, y) => (x + y) % 2 == 0 ? board.cellA : board.cellB);
        }

        static Sprite Board(string key, int side, Color frame, System.Func<int, int, Color> square)
        {
            if (boards.TryGetValue(key, out var done) && done != null) return done;
            var step = side == 15 ? 16 : 24; // pixels per square, the last one a line between squares
            const int rim = 8;
            var size = side * step + rim * 2;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
                { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
            var px = new Color32[size * size];
            for (var j = 0; j < size; j++)
            for (var i = 0; i < size; i++)
            {
                int x = i - rim, y = j - rim;
                var inside = x >= 0 && y >= 0 && x < side * step && y < side * step;
                var colour = frame;
                if (inside)
                {
                    colour = square(x / step, y / step);
                    if (x % step == step - 1 || y % step == step - 1) colour = Color.Lerp(colour, Color.black, 0.3f);
                }
                px[j * size + i] = colour;
            }
            tex.SetPixels32(px);
            tex.Apply();
            var sprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
            sprite.hideFlags = HideFlags.HideAndDontSave;
            return boards[key] = sprite;
        }

        static Color[] Hexes(params string[] hex)
        {
            var c = new Color[hex.Length];
            for (var i = 0; i < hex.Length; i++) c[i] = Theme.Hex(hex[i]);
            return c;
        }
    }
}
