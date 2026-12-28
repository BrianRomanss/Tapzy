using System.Collections.Generic;
using System.Globalization;
using Tapzy.Core;
using Tapzy.UI;
using UnityEngine;
using UnityEngine.UI;

namespace Tapzy.Hub
{
    /// <summary>The tabs for playing: Home and Games (GDD v2 screens 1 and 2). Missions, Shop and Redeem have their own files. Each is rebuilt from the latest state.</summary>
    public static class HubScreens
    {
        const float CardW = 1000f;
        static readonly string[] WeekNames = { "Mon", "Tue", "Wed", "Thu", "Fri", "Sat", "Sun" };

        static int gamesFilter;      // 0 all, 1 arcade, 2 board

        // ====================================================================================
        // Home: one big game, today's three rewards, then every other game
        // ====================================================================================

        public static void Home(HubController hub, RectTransform root)
        {
            var content = Ui.Scroll(root);
            var s = Services.State;
            var y = -50f; // the banner's picture breaks out of its top

            var last = Find(s.lastGameId);
            var featured = last ?? TodaysGame();
            if (featured != null)
            {
                GameCards.Banner(hub, content, featured, last != null ? "Keep playing" : "Today's pick", new Vector2(0f, y - 210f), new Vector2(CardW, 420f));
                y -= 420f;
            }

            // ----- check-in, spin and missions: small, with a red dot while something waits -----
            y -= 62f;
            var (status, ink, waiting) = CheckInStatus(s);
            RewardCard(content, Icon.Calendar, "Check in", status, ink, waiting, new Vector2(-340f, y - 100f), () => hub.Open(HubController.Page.Calendar));
            var sp = s.spin;
            RewardCard(content, Icon.Wheel, "Spin", sp.freeReady ? "Free spin ready" : sp.adReady ? "1 more with ad" : "Back tomorrow",
                sp.freeReady ? Theme.Coin : Theme.TextDim, sp.freeReady, new Vector2(0f, y - 100f), () => hub.Open(HubController.Page.Spin));
            var claim = HubController.HasClaimable();
            RewardCard(content, Icon.Clipboard, "Missions", claim ? "Claim reward" : s.missions.Count == 0 ? "See all" : s.missions.FindAll(m => m.completed).Count + " of " + s.missions.Count + " done",
                claim ? Theme.Good : Theme.TextDim, claim, new Vector2(340f, y - 100f), () => hub.Show(HubController.Tab.Missions));
            y -= 200f;

            // ----- the other games -----
            y -= 26f;
            Ui.Label(content, "All games", 60, Theme.Coin, new Vector2(-250f, y - 42f), new Vector2(480f, 84f), TextAnchor.MiddleLeft, Ui.Top, true);
            Kit.Pill(content, Icon.Diamond, s.diamondsToday + " of " + s.diamondsDailyMax + " today", new Vector2(333f, y - 42f), new Vector2(334f, 78f), Ui.Top);
            y -= 100f;
            Grid(hub, content, Services.Games.FindAll(g => g != featured), 3, 330f, ref y);
            Ui.SetContentHeight(content, -y + 20f);
        }

        /// <summary>What the check-in card says: today's coins, a missed day the player can afford to restore, or the streak.</summary>
        static (string, Color, bool) CheckInStatus(PlayerState s)
        {
            var c = s.calendar;
            if (!c.checkedInToday) return ("+" + c.todayCoins + " coins", Theme.Coin, true);
            if (c.latestMissed > 0 && c.nextRestoreCost > 0 && s.embers >= c.nextRestoreCost && c.streakIfRestored > c.streak)
                return ("Restore " + WeekNames[((c.firstWeekday + c.latestMissed - 1) % 7 + 7) % 7], Hex("FF8FA3"), true);
            return (c.streak > 1 ? c.streak + "-day streak" : "Done today", Theme.Good, false);
        }

        /// <summary>A small card with its icon breaking out of the top, a name and one line of status.</summary>
        static void RewardCard(Transform content, Icon icon, string title, string status, Color ink, bool waiting, Vector2 pos, System.Action onClick)
        {
            var card = Kit.Card(content, pos, new Vector2(320f, 200f), null, Ui.Top);
            card.name = "Reward " + title;
            Kit.Tap(card.transform, onClick);
            Kit.Draw(card.transform, icon, new Vector2(0f, 66f), 128f);
            Ui.Label(card.transform, title, 44, Theme.Text, new Vector2(0f, -20f), new Vector2(290f, 62f), bold: true);
            Ui.FitLine(Kit.Strong(card.transform, status, 30, ink, new Vector2(0f, -62f), new Vector2(286f, 42f), TextAnchor.MiddleCenter), 20);
            if (waiting) Kit.Badge(card.transform, new Vector2(146f, 84f), 48f).gameObject.AddComponent<Pulse>().amount = 0.1f;
        }

        /// <summary>
        /// Game tiles in rows. A last row that would not be full gets wider tiles, so there is never a gap: one game
        /// left over becomes a full-width tile, two share the width.
        /// </summary>
        static void Grid(HubController hub, Transform content, List<GameDefinition> games, int columns, float height, ref float y, bool details = false)
        {
            const float gap = 20f;
            for (var start = 0; start < games.Count; start += columns)
            {
                var n = Mathf.Min(columns, games.Count - start);
                var w = (CardW - gap * (n - 1)) / n;
                var h = n == 1 ? height * 0.7f : height;
                for (var i = 0; i < n; i++)
                    GameCards.Tile(hub, content, games[start + i], new Vector2(-CardW * 0.5f + w * (i + 0.5f) + gap * i, y - h * 0.5f), new Vector2(w, h), details);
                y -= h + gap;
            }
        }

        /// <summary>A different game each day for players who have not played yet.</summary>
        static GameDefinition TodaysGame()
        {
            var games = Services.Games;
            return games.Count > 0 ? games[Services.State.calendar.today % games.Count] : null;
        }

        // ====================================================================================
        // Games: every game, with what it still pays today
        // ====================================================================================

        public static void Games(HubController hub, RectTransform root)
        {
            var content = Ui.Scroll(root);
            var s = Services.State;
            var y = -20f;

            var labels = new[] { "All", "Arcade", "Board games" };
            var widths = new[] { 160f, 250f, 330f };
            var x = -500f;
            for (var i = 0; i < labels.Length; i++)
            {
                var index = i;
                Kit.Chip(content, labels[i], gamesFilter == i, new Vector2(x + widths[i] * 0.5f, y - 50f), new Vector2(widths[i], 100f), () =>
                {
                    gamesFilter = index;
                    hub.Redraw();
                }, Ui.Top);
                x += widths[i] + 24f;
            }
            y -= 130f;

            var dl = Kit.Card(content, new Vector2(0f, y - 75f), new Vector2(CardW, 150f), null, Ui.Top);
            Kit.Draw(dl.transform, Icon.Diamond, new Vector2(-420f, 6f), 88f);
            Kit.Strong(dl.transform, "Diamonds left today", 40, Theme.Text, new Vector2(-100f, 32f), new Vector2(500f, 56f));
            Kit.Strong(dl.transform, s.DiamondsLeftAllGames() + " of " + s.DiamondLimitAllGames(), 42, Theme.Diamond, new Vector2(320f, 32f), new Vector2(260f, 56f), TextAnchor.MiddleRight);
            Kit.Bar(dl.transform, new Vector2(50f, -24f), 800f, 26f, (float)s.DiamondsLeftAllGames() / Mathf.Max(1, s.DiamondLimitAllGames()), Theme.Diamond);
            y -= 176f;

            var games = Services.Games;
            if (gamesFilter != 2)
            {
                Section(content, "Arcade", "Diamonds for reaching targets", ref y);
                Grid(hub, content, games.FindAll(g => !g.IsBoard), 2, 420f, ref y, true);
                y -= 10f;
            }
            if (gamesFilter != 1)
            {
                Section(content, "Board games", "Diamonds for wins", ref y);
                Grid(hub, content, games.FindAll(g => g.IsBoard), 2, 420f, ref y, true);
                y -= 10f;
            }
            Kit.Label(content, "Every round pays coins. Wins pay diamonds until each game's daily limit. Pass and Play pays coins only.",
                32, Theme.TextDim, new Vector2(0f, y - 60f), new Vector2(CardW, 110f), TextAnchor.UpperLeft, anchor: Ui.Top);
            y -= 140f;
            Ui.SetContentHeight(content, -y + 20f);
        }

        static void Section(Transform content, string title, string note, ref float y)
        {
            Ui.Label(content, title, 56, Theme.Coin, new Vector2(-270f, y - 40f), new Vector2(460f, 80f), TextAnchor.MiddleLeft, Ui.Top, true);
            Kit.Strong(content, note, 32, Theme.TextDim, new Vector2(230f, y - 44f), new Vector2(540f, 70f), TextAnchor.MiddleRight, Ui.Top);
            y -= 96f;
        }

        /// <summary>A game's square badge: its colour with its picture, or its initial while art is missing.</summary>
        public static Image GameIcon(Transform parent, GameDefinition g, Vector2 pos, float size, Vector2? anchor = null)
        {
            var box = Kit.Plate(parent, g.tileColour, pos, new Vector2(size, size), size * 0.22f, anchor, size >= 100f ? 6f : 4f, false);
            var art = GameCards.HeroArt(g) ?? (g.icon != null ? g.icon : Art.Get("tile_" + g.id));
            if (art != null)
            {
                var img = Ui.Box(box.transform, Color.white, new Vector2(0f, 3f), new Vector2(size * 0.8f, size * 0.8f), null, false);
                img.sprite = art;
                img.preserveAspect = true;
            }
            else
                Ui.Label(box.transform, g.title.Replace("Tapzy ", "").Substring(0, 1), Mathf.RoundToInt(size * 0.5f),
                    g.tileColour.Luminance() > 0.6f ? Theme.Dark : Theme.Text, Vector2.zero, new Vector2(size, size), bold: true);
            return box;
        }

        // ---------- helpers ----------

        public static GameDefinition Find(string id) => string.IsNullOrEmpty(id) ? null : Services.Catalogue.Find(id);

        public static Color Hex(string hex) => Theme.Hex(hex);
    }
}
