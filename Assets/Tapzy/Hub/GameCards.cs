using System;
using System.Collections.Generic;
using Tapzy.Core;
using Tapzy.UI;
using UnityEngine;
using UnityEngine.UI;

namespace Tapzy.Hub
{
    /// <summary>
    /// The big game pictures of Home and Games (new look, Dec 2026): a wide banner for one game, and tiles for the
    /// rest. Each is the game's own colour with light rays, its picture (art file "hero_" + game id) and its name.
    /// </summary>
    public static class GameCards
    {
        /// <summary>The featured game: picture on the left breaking out of the top, name and Play on the right.</summary>
        public static void Banner(HubController hub, Transform parent, GameDefinition g, string tag, Vector2 pos, Vector2 size)
        {
            var card = Stage(parent, g, pos, size, new Vector2(-size.x * 0.25f, 0f));
            Kit.Tap(card.transform, () => hub.PlayGame(g));
            var art = Picture(card.transform, g, new Vector2(-size.x * 0.25f, 18f), new Vector2(size.x * 0.48f, size.y * 1.08f));
            art.gameObject.AddComponent<Bob>();

            var x = size.x * 0.235f;
            var width = size.x * 0.48f;
            var chip = Kit.Shape(card.transform, Theme.Dark.Alpha(0.55f), new Vector2(x, size.y * 0.5f - 58f), new Vector2(250f, 54f), 999f);
            Kit.Strong(chip.transform, tag, 32, Theme.Text, Vector2.zero, new Vector2(240f, 50f), TextAnchor.MiddleCenter);
            Ui.FitLine(Ui.Label(card.transform, Name(g), 104, Theme.Text, new Vector2(x, 78f), new Vector2(width - 20f, 130f), bold: true), 40);

            var left = Services.State.DiamondsLeft(g.id);
            var line = left > 0 ? left + (left == 1 ? " diamond" : " diamonds") + " left today" : "Diamond limit reached";
            var text = Kit.Strong(card.transform, line, 34, Theme.Text, new Vector2(x + 24f, 2f), new Vector2(width - 60f, 48f), TextAnchor.MiddleCenter);
            Outlined(text);
            var half = Ui.WidthOf(text) * 0.5f;
            Kit.Draw(card.transform, Icon.Diamond, new Vector2(x + 24f - half - 34f, 2f), 50f);

            // a gold button would vanish on a gold card
            var play = Kit.Btn(card.transform, "Play", NearGold(g.tileColour) ? Theme.Good : Theme.Coin, new Vector2(x, -size.y * 0.5f + 104f), new Vector2(360f, 126f),
                () => hub.PlayGame(g), null, 64);
            play.gameObject.AddComponent<Pulse>().amount = 0.025f;
        }

        /// <summary>
        /// A tile: the picture with the name under it. Wide tiles put the name beside the picture instead. With
        /// details it also shows the diamonds this game still pays today and the player's best score.
        /// </summary>
        public static void Tile(HubController hub, Transform parent, GameDefinition g, Vector2 pos, Vector2 size, bool details = false)
        {
            var wide = size.x > size.y * 2f;
            // the picture gets the room between the pills (or the top edge) and the name
            var centre = wide ? new Vector2(-size.x * 0.29f, 4f) : new Vector2(0f, details ? 6f : size.y * 0.11f);
            var room = wide ? new Vector2(size.x * 0.4f, size.y * 0.9f) : new Vector2(size.x * 0.88f, size.y - (details ? 172f : 96f));
            var card = Stage(parent, g, pos, size, centre);
            Kit.Tap(card.transform, () => hub.PlayGame(g));
            Picture(card.transform, g, centre, room);
            if (wide)
            {
                Ui.FitLine(Ui.Label(card.transform, Name(g), 72, Theme.Text, new Vector2(size.x * 0.16f, 6f), new Vector2(size.x * 0.6f, 100f), bold: true), 36);
                return;
            }
            var title = details ? 56 : 46;
            Ui.FitLine(Ui.Label(card.transform, details ? Name(g) : ShortName(g), title, Theme.Text, new Vector2(0f, -size.y * 0.5f + 20f + title * 0.72f),
                new Vector2(size.x - 40f, title * 1.4f), bold: true), 28);
            if (details) Details(card.transform, g, size);
        }

        /// <summary>Every game, the board games first.</summary>
        public static List<GameDefinition> BoardsFirst()
        {
            var order = Services.Games.FindAll(g => g.IsBoard);
            order.AddRange(Services.Games.FindAll(g => !g.IsBoard));
            return order;
        }

        /// <summary>All the games as a row of small badges, the picked one larger with a gold rim (Shop, Leaderboard).</summary>
        public static void Strip(Transform parent, string picked, Vector2 pos, Action<GameDefinition> pick)
        {
            var games = BoardsFirst();
            var step = Mathf.Min(126f, 1000f / Mathf.Max(1, games.Count));
            for (var i = 0; i < games.Count; i++)
            {
                var g = games[i];
                var on = g.id == picked;
                var at = pos + new Vector2((i - (games.Count - 1) * 0.5f) * step, 0f);
                if (on) Kit.Plate(parent, Theme.Coin, at, Vector2.one * (step + 8f), 34f, Ui.Top, 6f, false);
                var badge = HubScreens.GameIcon(parent, g, at + new Vector2(0f, on ? 3f : 0f), on ? step - 18f : step - 22f, Ui.Top);
                badge.name = "Pick " + g.id;
                if (!on) Kit.Tap(badge.transform, () => pick(g));
            }
        }

        /// <summary>Just the picture on its stage, for the top of a game's own page.</summary>
        public static void Poster(Transform parent, GameDefinition g, Vector2 pos, Vector2 size)
        {
            var card = Stage(parent, g, pos, size, Vector2.zero);
            Picture(card.transform, g, new Vector2(0f, 6f), new Vector2(size.x * 0.8f, size.y * 0.84f)).gameObject.AddComponent<Bob>();
        }

        /// <summary>"Play this next": a wide card with the picture, the name, one line on why, and a play arrow.</summary>
        public static void Next(HubController hub, Transform parent, GameDefinition g, string line, Vector2 pos, Vector2 size)
        {
            var at = new Vector2(-size.x * 0.5f + 150f, 6f);
            var card = Stage(parent, g, pos, size, at);
            Kit.Tap(card.transform, () => hub.PlayGame(g));
            Picture(card.transform, g, at, new Vector2(250f, size.y * 0.92f));
            Ui.FitLine(Ui.Label(card.transform, Name(g), 70, Theme.Text, new Vector2(55f, 34f), new Vector2(520f, 96f), TextAnchor.MiddleLeft, bold: true), 40);
            var text = Kit.Strong(card.transform, line, 36, Theme.Text, new Vector2(55f, -38f), new Vector2(520f, 52f));
            Outlined(Ui.FitLine(text, 26));
            var go = Kit.IconBtn(card.transform, Icon.Play, NearGold(g.tileColour) ? Theme.Good : Theme.Coin, new Vector2(size.x * 0.5f - 104f, 4f), 128f, () => hub.PlayGame(g));
            go.gameObject.AddComponent<Pulse>().amount = 0.04f;
        }

        /// <summary>Two small dark pills along a tile's top: diamonds left today, and the best score once there is one.</summary>
        static void Details(Transform card, GameDefinition g, Vector2 size)
        {
            var s = Services.State;
            var y = size.y * 0.5f - 50f;
            var d = s.Game(g.id);
            var left = d?.Left ?? 0;
            Kit.Pill(card, Icon.Diamond, d == null || left <= 0 ? "Done" : left + " of " + d.limit, new Vector2(-size.x * 0.5f + 112f, y), new Vector2(176f, 64f),
                null, left > 0 ? Theme.Text : Theme.TextDim);
            var best = s.BestFor(g.id);
            if (best > 0) Kit.Pill(card, Icon.Crown, best.ToString("N0"), new Vector2(size.x * 0.5f - 126f, y), new Vector2(204f, 64f));
        }

        /// <summary>The card itself: the game's colour with light rays spreading from behind the picture.</summary>
        public static Image Stage(Transform parent, GameDefinition g, Vector2 pos, Vector2 size, Vector2 centre)
        {
            const float edge = 8f;
            var card = Kit.Plate(parent, g.tileColour, pos, size, Theme.CardRadius, Ui.Top, edge, false);
            card.name = "Game " + g.id;
            var face = new Vector2(size.x - Plates.Rim * 2f, size.y - Plates.Rim - Plates.RimBottom - edge);
            var window = Ui.Node(card.transform, "Rays", new Vector2(0f, (Plates.RimBottom + edge - Plates.Rim) * 0.5f), face);
            window.gameObject.AddComponent<RectMask2D>();
            // the picture of the rays fades to nothing at its rim, so it never shows over the card's round corners
            var across = Mathf.Min(face.x, face.y) * 1.5f;
            var rays = Ui.Box(window, new Color(1f, 1f, 1f, 0.42f), centre, new Vector2(across, across), null, false);
            rays.sprite = Plates.Burst;
            Kit.Shine(card.transform, size, Theme.CardRadius, edge);
            return card;
        }

        /// <summary>The game's big picture, as large as fits the room, or its small tile picture while that art is missing.</summary>
        static Image Picture(Transform parent, GameDefinition g, Vector2 pos, Vector2 room)
        {
            var img = Ui.Box(parent, Color.white, pos, room, null, false);
            img.name = "Picture";
            img.sprite = HeroArt(g) ?? (g.icon != null ? g.icon : Art.Get("tile_" + g.id));
            img.preserveAspect = true;
            img.enabled = img.sprite != null;
            return img;
        }

        public static Sprite HeroArt(GameDefinition g)
        {
            var art = Art.Get("hero_" + g.id);
            return art != null ? art : null;
        }

        /// <summary>The title without the app's own name in front.</summary>
        public static string Name(GameDefinition g) => g.title.StartsWith("Tapzy ") ? g.title.Substring(6) : g.title;

        /// <summary>For small tiles: a double name keeps its first half.</summary>
        public static string ShortName(GameDefinition g)
        {
            var name = Name(g);
            var and = name.IndexOf(" & ", StringComparison.Ordinal);
            return and > 0 ? name.Substring(0, and) : name;
        }

        static bool NearGold(Color c)
        {
            Color.RGBToHSV(c, out var hue, out _, out _);
            Color.RGBToHSV(Theme.Coin, out var gold, out _, out _);
            return Mathf.Abs(hue - gold) < 0.03f;
        }

        static void Outlined(Text t)
        {
            var rim = t.gameObject.AddComponent<Rim>();
            rim.effectColor = Theme.Outline;
            rim.effectDistance = new Vector2(3f, -3f);
        }
    }
}
