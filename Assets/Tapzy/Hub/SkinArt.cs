using Tapzy.Core;
using Tapzy.UI;
using UnityEngine;
using UnityEngine.UI;

namespace Tapzy.Hub
{
    /// <summary>
    /// A skin's picture for the Shop: the thing itself, built from the same art and colours its game uses (Looks), so what
    /// is shown is what the player gets.
    /// </summary>
    public static class SkinArt
    {
        const float Box = 300f; // everything below is laid out in a square of this size

        public static RectTransform Draw(Transform parent, SkinDef k, Vector2 pos, float size)
        {
            var n = Ui.Node(parent, "Skin " + k.Look, pos, new Vector2(Box, Box));
            n.SetScale(size / Box);
            // the games see no colour at all for a default skin
            var colour = k.tier == SkinTier.Default ? (Color?)null : Theme.Hex(k.colour);
            var gem = colour ?? Theme.Diamond;
            switch (k.gameId + "/" + k.slot)
            {
                case "carrom/Board": CarromBoard(n, k.Look, gem); break;
                case "carrom/Striker": Striker(n, k.Look); break;
                case "pool/Table": PoolTable(n, k.Look, gem); break;
                case "pool/Cue": Cue(n, k.Look); break;
                case "ludo/Board": LudoBoard(n, k.Look, gem); break;
                case "snakes_ladders/Board": SnakesBoard(n, k.Look, gem); break;
                case "snakes_ladders/Snake": SnakePair(n, k.Look, gem); break;
                case "ludo/Dice":
                case "snakes_ladders/Dice":
                    Picture(n, "dice_5", Vector2.zero, new Vector2(320f, 320f), Looks.Dice(k.Look, colour));
                    Looks.Gems(k.Look, n, gem, 270f);
                    break;
                case "block_fit/Blocks": Blocks(n, k.Look, gem); break;
                case "bubble_burst/Bubbles": Bubbles(n, k.Look); break;
                case "blade_spin/Blade":
                    var blade = Ui.Node(n, "Blade", new Vector2(6f, -4f), new Vector2(82f, 328f));
                    blade.SetRot(-38f);
                    Picture(blade, "blade_metal", Vector2.zero, new Vector2(82f, 328f), Looks.Blade(k.Look, colour));
                    Picture(blade, "blade_grip", Vector2.zero, new Vector2(82f, 328f), Color.white);
                    break;
                case "blade_spin/Log": Picture(n, Looks.Log(k.Look, out _), Vector2.zero, new Vector2(290f, 290f), Color.white); break;
                case "juice_slash/Trail": Trail(n, k.Look, Looks.Trail(colour)); break;
                default: Kit.Shape(n, gem, Vector2.zero, new Vector2(260f, 260f), 30f); break;
            }
            return n;
        }

        static Image Picture(Transform parent, string art, Vector2 pos, Vector2 size, Color tint)
        {
            var img = Ui.Box(parent, tint, pos, size, null, false);
            img.sprite = Art.Get(art);
            img.preserveAspect = true;
            img.enabled = img.sprite != null;
            return img;
        }

        static void Ball(Transform parent, Color colour, Vector2 pos, float size)
        {
            Kit.Dot(parent, Theme.Outline, pos, size + 5f);
            Kit.Dot(parent, colour, pos, size).sprite = Shapes.Ball;
        }

        // ---------- carrom ----------

        // the middle colours of the frame and rail textures (Tools/Blender/carrom.py and pool.py)
        static Color CarromFrame(string look, Color gem)
        {
            switch (look)
            {
                case "red_lacquer": return Theme.Hex("3A1613");
                case "ice_rink": return Theme.Hex("A4CFE8");
                case "neon_night": return Theme.Hex("2A2450");
                case "galaxy_swirl": return Theme.Hex("321A5E");
                case Looks.Month: return gem;
                default: return Theme.Hex("7A4A22");
            }
        }

        static void CarromBoard(Transform n, string look, Color gem)
        {
            const float face = 248f;
            var frame = Kit.Plate(n, CarromFrame(look, gem), Vector2.zero, new Vector2(294f, 298f), 34f, null, 6f, false).transform;
            var top = Picture(frame, "skin_carrom_board_" + look, new Vector2(0f, 4f), new Vector2(face, face), Color.white).transform;
            foreach (var x in new[] { -1f, 1f })
            foreach (var y in new[] { -1f, 1f })
                Kit.Dot(top, Theme.Dark, new Vector2(x, y) * face * 0.451f, 25f);
            Ball(top, Theme.Hex("E53935"), Vector2.zero, 17f);
            for (var i = 0; i < 6; i++)
            {
                var a = i * Mathf.PI / 3f;
                Ball(top, i % 2 == 0 ? Theme.Hex("FFF6DF") : Theme.Hex("4A4440"), new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * 21f, 17f);
            }
        }

        static void Striker(Transform n, string look)
        {
            var month = look == Looks.Month;
            Picture(n, "skin_carrom_striker" + (month ? "_" + look : ""), Vector2.zero, new Vector2(270f, 270f), look == "gold_striker" ? Theme.Hex("FFD966") : Color.white);
            Kit.Dot(n, Color.white.Alpha(0.35f), new Vector2(-52f, 72f), 62f);
        }

        // ---------- pool ----------

        static void PoolTable(Transform n, string look, Color gem)
        {
            Color felt, rail;
            switch (look)
            {
                case "royal_blue": felt = Theme.Hex("2F5BD3"); rail = Theme.Hex("4A372C"); break;
                case "crimson_felt": felt = Theme.Hex("B0283E"); rail = Theme.Hex("2C2629"); break;
                case Looks.Month: felt = gem.Shade(0.72f); rail = Theme.Hex("EDAE2E"); break;
                default: felt = Theme.Hex("1E9E6A"); rail = Theme.Hex("8A1F1B"); break;
            }
            // standing up, as the player sees it, a little under twice as long as it is wide
            var table = Kit.Plate(n, rail, Vector2.zero, new Vector2(186f, 300f), 30f, null, 6f, false).transform;
            var bed = Kit.Shape(table, felt, new Vector2(0f, 4f), new Vector2(136f, 246f), 8f).transform;
            var light = Ui.Box(bed, Color.white.Alpha(0.28f), Vector2.zero, new Vector2(170f, 230f), null, false);
            light.sprite = Plates.Glow;
            foreach (var x in new[] { -1f, 1f })
            foreach (var y in new[] { -1f, 0f, 1f })
                Kit.Dot(bed, Theme.Dark, new Vector2(x * (y == 0f ? 70f : 63f), y * 118f), 27f);
            Ball(bed, Color.white, new Vector2(0f, -62f), 21f);
            var rack = new[] { "F7C21B", "1F4FD1", "D7261E", "1E8A3C", "26262C", "F26A1B" };
            var i = 0;
            for (var row = 0; row < 3; row++)
            for (var c = 0; c <= row; c++, i++)
                Ball(bed, Theme.Hex(rack[i]), new Vector2((c - row * 0.5f) * 24f, 38f + row * 21f), 21f);
        }

        static void Cue(Transform n, string look)
        {
            var name = look.EndsWith("_cue") ? look.Substring(0, look.Length - 4) : look;
            Picture(n, "skin_pool_cue_" + name, Vector2.zero, new Vector2(48f, 372f), Color.white).SetRot(-45f);
        }

        // ---------- ludo and snakes ----------

        static void LudoBoard(Transform n, string look, Color gem)
        {
            Kit.Shape(n, Theme.Outline, Vector2.zero, new Vector2(300f, 300f), 14f);
            var board = Ui.Box(n, Color.white, Vector2.zero, new Vector2(290f, 290f), null, false);
            board.sprite = Looks.LudoPicture(look, gem);
            var yards = new[] { new Vector2(-1f, -1f), new Vector2(-1f, 1f), new Vector2(1f, 1f), new Vector2(1f, -1f) };
            for (var c = 0; c < 4; c++)
                Picture(board.transform, "ludo_token", yards[c] * 83f + new Vector2(0f, 4f), new Vector2(66f, 66f), Looks.LudoCorners[c]);
        }

        static void SnakesBoard(Transform n, string look, Color gem)
        {
            Kit.Shape(n, Theme.Outline, Vector2.zero, new Vector2(300f, 300f), 14f);
            var board = Ui.Box(n, Color.white, Vector2.zero, new Vector2(290f, 290f), null, false);
            board.sprite = Looks.SnakesPicture(look, gem);
            var colours = Looks.SnakesLook(look, gem);
            SnakeArt.Ladder(board.transform, new Vector2(18f, -84f), new Vector2(98f, 100f), colours.ladder, out _, 52f);
            SnakeArt.Draw(board.transform, new Vector2(-88f, 96f), new Vector2(-24f, -106f), colours.snakes[0], 0.8f);
        }

        static void SnakePair(Transform n, string look, Color gem)
        {
            var colours = Looks.Snakes(look, gem, Looks.SnakesLook(null, gem));
            SnakeArt.Draw(n, new Vector2(54f, 104f), new Vector2(104f, -110f), colours[1], 1.15f);
            SnakeArt.Draw(n, new Vector2(-78f, 96f), new Vector2(-34f, -118f), colours[0], 1.35f);
        }

        // ---------- the solo games ----------

        static void Blocks(Transform n, string look, Color gem)
        {
            var colours = Looks.Blocks(look, gem);
            var at = new[] { new Vector2(-1f, -1f), new Vector2(0f, -1f), new Vector2(1f, -1f), new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(1f, 1f) };
            foreach (var p in at) Kit.Shape(n, Theme.Outline, p * 92f, new Vector2(102f, 102f), 16f);
            for (var i = 0; i < at.Length; i++)
            {
                var block = Ui.Box(n, colours[i % colours.Length], at[i] * 92f, new Vector2(90f, 90f), null, false);
                block.sprite = Shapes.Bevel;
                block.type = Image.Type.Sliced;
            }
        }

        static void Bubbles(Transform n, string look)
        {
            const float d = 100f;
            var colours = Looks.Bubbles(look);
            var i = 0;
            for (var row = 0; row < 3; row++)
            for (var c = 0; c < 3 - row; c++, i++)
            {
                var p = new Vector2((c - (2 - row) * 0.5f) * d, -88f + row * d * 0.87f);
                Kit.Dot(n, Theme.Outline, p, d + 4f);
                var ball = Kit.Dot(n, colours[i], p, d - 4f);
                ball.sprite = Shapes.Ball;
                Looks.BubbleRim(look, ball.transform, d - 4f);
                Kit.Dot(ball.transform, Color.white.Alpha(0.4f), new Vector2(-17f, 19f), 36f);
                Kit.Dot(ball.transform, Color.white.Alpha(0.85f), new Vector2(-21f, 24f), 14f);
            }
        }

        static void Trail(Transform n, string look, Color glow)
        {
            var light = Ui.Box(n, glow.Alpha(0.55f), Vector2.zero, new Vector2(340f, 340f), null, false);
            light.sprite = Plates.Glow;
            Swoosh(n, Theme.Outline, 312f, 1.5f);
            Swoosh(n, glow, 300f, 1.3f);
            Swoosh(n, look == Looks.Month ? Looks.Gold : Color.white, 286f, look == Looks.Month ? 0.85f : 0.62f);
            if (look == "fire_trail")
                foreach (var p in new[] { new Vector3(-66f, 26f, 26f), new Vector3(8f, 92f, 32f), new Vector3(92f, 30f, 22f) })
                    Kit.Dot(n, p.x > 0f && p.y > 60f ? Theme.Coin : Theme.Flame, p, p.z);
            Looks.Gems(look, n, glow, 270f);
        }

        /// <summary>One layer of a stroke. <paramref name="thick"/> widens it across its length only.</summary>
        static void Swoosh(Transform n, Color colour, float size, float thick)
        {
            var turn = Ui.Node(n, "Stroke", Vector2.zero, new Vector2(size, size));
            turn.SetRot(43f);
            turn.localScale = new Vector3(1f, thick, 1f);
            var img = Ui.Box(turn, colour, Vector2.zero, new Vector2(size, size), null, false);
            img.sprite = Shapes.Swoosh;
            img.SetRot(-43f);
        }
    }
}
