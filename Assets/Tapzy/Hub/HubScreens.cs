using System.Collections.Generic;
using System.Globalization;
using Tapzy.Core;
using Tapzy.UI;
using UnityEngine;
using UnityEngine.UI;

namespace Tapzy.Hub
{
    /// <summary>The five tabs (GDD v2 screens 1, 2, 5 and 8, plus Redeem). Each is rebuilt from the latest state.</summary>
    public static class HubScreens
    {
        const float CardW = 1000f;
        static readonly string[] WeekLetters = { "M", "T", "W", "T", "F", "S", "S" };
        static readonly string[] WeekNames = { "Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday", "Sunday" };

        static int gamesFilter;      // 0 all, 1 arcade, 2 board
        static int missionsTab;      // 0 daily, 1 weekly, 2 achievements
        static string shopGame;
        static string shopSlot;
        static string shopFocus;

        // ====================================================================================
        // Home: today at a glance
        // ====================================================================================

        public static void Home(HubController hub, RectTransform root)
        {
            var content = Ui.Scroll(root);
            var s = Services.State;
            var c = s.calendar;
            var y = -20f;

            // ----- calendar card: this week's check-ins -----
            var cal = Kit.Card(content, new Vector2(0f, y - 200f), new Vector2(CardW, 400f), null, Ui.Top);
            Kit.Tap(cal.transform, () => hub.Open(HubController.Page.Calendar));
            Ui.Label(cal.transform, c.monthName + " check-in", 50, Theme.Text, new Vector2(-150f, 140f), new Vector2(660f, 70f), TextAnchor.MiddleLeft, bold: true, outline: false);
            var next = c.NextChest();
            Kit.Label(cal.transform, c.checkIns + " check-ins" + (next >= 0 ? "  ·  next chest at " + Economy.ChestAt[next] : "  ·  every chest reached"),
                34, Theme.TextDim, new Vector2(-150f, 84f), new Vector2(660f, 46f));
            if (!c.checkedInToday)
                Kit.Btn(cal.transform, "Check in", Theme.Coin, new Vector2(345f, 120f), new Vector2(250f, 104f), () => hub.Open(HubController.Page.Calendar), null, 40);
            else
            {
                Kit.Draw(cal.transform, Icon.Check, new Vector2(270f, 120f), 50f);
                Ui.Fit(Kit.Strong(cal.transform, "Checked in", 36, Theme.Good, new Vector2(380f, 120f), new Vector2(200f, 50f)), 26);
            }

            // the last seven days, today on the right
            string missedName = null;
            for (var i = 0; i < 7; i++)
            {
                var day = c.today - 6 + i;
                var weekday = ((c.firstWeekday + day - 1) % 7 + 7) % 7;
                var pos = new Vector2(-405f + i * 135f, -36f);
                var size = new Vector2(120f, 120f);
                var ink = Theme.TextDim;
                Image cell;
                if (day < 1) cell = Kit.Shape(cal.transform, Theme.Inset.Alpha(0.5f), pos, size, 24f);
                else if (day == c.today)
                {
                    cell = c.checkedInToday
                        ? Kit.OutlinedCard(cal.transform, pos, size, Theme.Coin, Hex("2E6B4F"), 6f)
                        : Kit.Shape(cal.transform, Theme.Coin, pos, size, 24f);
                    ink = c.checkedInToday ? Hex("A8F0C6") : Theme.Dark;
                    if (!c.checkedInToday) cell.gameObject.AddComponent<Pulse>().amount = 0.04f;
                }
                else if (c.IsChecked(day))
                {
                    cell = Kit.Shape(cal.transform, Hex("2E6B4F"), pos, size, 24f);
                    ink = Hex("A8F0C6");
                }
                else if (c.IsMissed(day))
                {
                    cell = Kit.OutlinedCard(cal.transform, pos, size, Theme.Bad, Theme.Dark, 6f);
                    ink = Theme.Bad;
                    missedName = WeekNames[weekday];
                }
                else cell = Kit.Shape(cal.transform, Theme.Inset, pos, size, 24f); // before the player joined
                if (day >= 1)
                {
                    Ui.Label(cell.transform, WeekLetters[weekday], 30, ink, new Vector2(0f, 26f), new Vector2(110f, 40f), bold: true, outline: false);
                    Ui.Label(cell.transform, day.ToString(), 36, ink, new Vector2(0f, -20f), new Vector2(110f, 50f), bold: true, outline: false);
                }
            }
            if (missedName != null && c.nextRestoreCost > 0)
                Kit.Label(cal.transform, "You missed " + missedName + ". Restore it to keep your streak.", 32, Hex("FF8FA3"),
                    new Vector2(0f, -150f), new Vector2(920f, 46f));
            else
                Kit.Label(cal.transform, c.streak > 0 ? c.streak + "-day streak. Keep it going!" : "Check in every day to grow a streak.", 32, Theme.TextDim,
                    new Vector2(0f, -150f), new Vector2(920f, 46f));
            y -= 430f;

            // ----- spin and diamonds-today cards -----
            var sp = s.spin;
            var spin = Kit.Shape(content, Theme.Coin, new Vector2(-255f, y - 110f), new Vector2(490f, 220f), Theme.CardRadius, Ui.Top);
            Kit.Shape(spin.transform, Theme.Coin.Shade(0.78f), new Vector2(0f, -Kit.Edge * 0.5f - 104f), new Vector2(490f, Kit.Edge), 4f).transform.SetAsFirstSibling();
            Kit.Tap(spin.transform, () => hub.Open(HubController.Page.Spin));
            Kit.Draw(spin.transform, Icon.Wheel, new Vector2(-155f, 0f), 120f, Theme.Dark);
            Ui.Label(spin.transform, "Daily spin", 44, Theme.Dark, new Vector2(70f, 26f), new Vector2(300f, 60f), TextAnchor.MiddleLeft, bold: true, outline: false);
            Kit.Label(spin.transform, sp.freeReady ? "1 free spin ready" : sp.adReady ? "1 more after an ad" : "Back tomorrow", 32, Theme.Dark,
                new Vector2(70f, -28f), new Vector2(300f, 44f));
            if (sp.freeReady) Kit.Badge(spin.transform, new Vector2(215f, 80f));

            var dt = Kit.Card(content, new Vector2(255f, y - 110f), new Vector2(490f, 220f), null, Ui.Top);
            Kit.Label(dt.transform, "Diamonds today", 34, Theme.TextDim, new Vector2(0f, 60f), new Vector2(420f, 46f));
            Kit.Strong(dt.transform, s.diamondsToday + " / " + s.diamondsDailyMax, 52, Theme.Text, new Vector2(0f, 0f), new Vector2(420f, 70f));
            Kit.Bar(dt.transform, new Vector2(0f, -66f), 410f, 24f, (float)s.diamondsToday / Mathf.Max(1, s.diamondsDailyMax), Theme.Diamond);
            y -= 250f;

            // ----- today's missions -----
            var rows = s.missions.Count;
            var mh = 130f + rows * 112f;
            var mc = Kit.Card(content, new Vector2(0f, y - mh * 0.5f), new Vector2(CardW, mh), null, Ui.Top);
            Ui.Label(mc.transform, "Today's missions", 46, Theme.Text, new Vector2(-150f, mh * 0.5f - 64f), new Vector2(660f, 64f), TextAnchor.MiddleLeft, bold: true, outline: false);
            var seeAll = Kit.Strong(mc.transform, "See all", 38, Theme.Coin, new Vector2(390f, mh * 0.5f - 64f), new Vector2(180f, 64f), TextAnchor.MiddleRight);
            Kit.Tap(seeAll.transform, () => hub.Show(HubController.Tab.Missions));
            var ry = mh * 0.5f - 150f;
            foreach (var m in s.missions)
            {
                MissionRow(hub, mc.transform, m, ry);
                ry -= 112f;
            }
            y -= mh + 30f;

            // ----- continue card -----
            var last = Find(s.lastGameId) ?? FirstGame();
            if (last != null)
            {
                var cc = Kit.OutlinedCard(content, new Vector2(0f, y - 115f), new Vector2(CardW, 230f), Theme.Accent, null, 6f, Ui.Top);
                GameIcon(cc.transform, last, new Vector2(-385f, 0f), 150f);
                Kit.Label(cc.transform, string.IsNullOrEmpty(s.lastGameId) ? "Try" : "Continue", 32, Theme.TextDim, new Vector2(-70f, 52f), new Vector2(420f, 44f));
                Kit.Strong(cc.transform, last.title, 46, Theme.Text, new Vector2(-70f, 0f), new Vector2(420f, 60f));
                var left = s.DiamondsLeft(last.id);
                Kit.Strong(cc.transform, left > 0 ? left + " diamonds left today" : "Limit reached today", 32, left > 0 ? Theme.Diamond : Theme.TextDim,
                    new Vector2(-70f, -50f), new Vector2(420f, 44f));
                var g = last;
                Kit.Btn(cc.transform, "Play", Theme.Coin, new Vector2(345f, 0f), new Vector2(230f, 120f), () => hub.PlayGame(g), null, 46);
                y -= 260f;
            }
            Ui.SetContentHeight(content, -y + 30f);
        }

        /// <summary>A mission inside the Home card: name, bar, then progress, a Claim button or a tick.</summary>
        static void ClaimMission(HubController hub, string id) => Services.Missions.Claim(id, r => Claimed(hub, r));

        /// <summary>A mission paid out: diamonds spray from the middle of the screen, with a chime.</summary>
        static void Claimed(HubController hub, ActionReply r)
        {
            hub.Toast(r.message);
            if (r.ok) HubFx.CoinBurst(hub.FxLayer, HubFx.ScreenPos(hub.FxLayer), 14, Theme.Diamond);
        }

        static void MissionRow(HubController hub, Transform card, MissionState m, float y)
        {
            Kit.Strong(card, m.description, 36, Theme.Text, new Vector2(-150f, y + 22f), new Vector2(660f, 50f));
            var fraction = m.target > 0 ? (float)m.progress / m.target : 0f;
            Kit.Bar(card, new Vector2(-130f, y - 26f), 700f, 20f, fraction, Theme.Good);
            var right = new Vector2(390f, y);
            if (m.claimed) Kit.Draw(card, Icon.Check, right + new Vector2(30f, 0f), 50f);
            else if (m.completed)
            {
                var id = m.id;
                Kit.Btn(card, "Claim", Theme.Good, right, new Vector2(180f, 90f), () => ClaimMission(hub, id), null, 36)
                    .gameObject.AddComponent<Pulse>().amount = 0.04f;
            }
            else Kit.Strong(card, Progress(m), 34, Theme.TextDim, right + new Vector2(20f, -10f), new Vector2(180f, 50f), TextAnchor.MiddleRight);
        }

        static string Progress(MissionState m) => m.progress.ToString("N0") + "/" + m.target.ToString("N0");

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

            var dl = Kit.Card(content, new Vector2(0f, y - 70f), new Vector2(CardW, 140f), null, Ui.Top);
            Kit.Draw(dl.transform, Icon.Diamond, new Vector2(-445f, 22f), 44f);
            Kit.Strong(dl.transform, "Diamonds left today", 38, Theme.Text, new Vector2(-180f, 22f), new Vector2(480f, 56f));
            Kit.Strong(dl.transform, s.DiamondsLeftAllGames() + " of " + s.DiamondLimitAllGames(), 40, Theme.Diamond, new Vector2(330f, 22f), new Vector2(260f, 56f), TextAnchor.MiddleRight);
            Kit.Bar(dl.transform, new Vector2(0f, -36f), 920f, 22f, (float)s.DiamondsLeftAllGames() / Mathf.Max(1, s.DiamondLimitAllGames()), Theme.Diamond);
            y -= 170f;

            var games = Services.Games;
            if (gamesFilter != 2)
            {
                Section(content, "Arcade", "Diamonds for reaching targets", ref y);
                var arcade = games.FindAll(g => !g.IsBoard);
                for (var i = 0; i < arcade.Count; i++)
                {
                    var pos = new Vector2(i % 2 == 0 ? -255f : 255f, y - 170f - (i / 2) * 365f);
                    ArcadeTile(hub, content, arcade[i], pos);
                }
                y -= Mathf.CeilToInt(arcade.Count / 2f) * 365f + 10f;
            }
            if (gamesFilter != 1)
            {
                Section(content, "Board games", "Diamonds for wins", ref y);
                var board = games.FindAll(g => g.IsBoard);
                for (var i = 0; i < board.Count; i++)
                {
                    var pos = new Vector2(-381f + (i % 4) * 254f, y - 150f - (i / 4) * 320f);
                    BoardTile(hub, content, board[i], pos);
                }
                y -= Mathf.CeilToInt(board.Count / 4f) * 320f + 10f;
            }
            Kit.Label(content, "Every round pays coins. Wins pay diamonds until each game's daily limit. Pass and Play pays coins only.",
                32, Theme.TextDim, new Vector2(0f, y - 60f), new Vector2(CardW, 110f), TextAnchor.UpperLeft, anchor: Ui.Top);
            y -= 140f;
            Ui.SetContentHeight(content, -y + 20f);
        }

        static void Section(Transform content, string title, string note, ref float y)
        {
            Ui.Label(content, title, 48, Theme.Text, new Vector2(-250f, y - 40f), new Vector2(500f, 70f), TextAnchor.MiddleLeft, Ui.Top, true, false);
            Kit.Strong(content, note, 32, Theme.TextDim, new Vector2(250f, y - 40f), new Vector2(500f, 70f), TextAnchor.MiddleRight, Ui.Top);
            y -= 90f;
        }

        static void ArcadeTile(HubController hub, Transform parent, GameDefinition g, Vector2 pos)
        {
            var s = Services.State;
            var tile = Kit.Card(parent, pos, new Vector2(490f, 340f), null, Ui.Top);
            Kit.Tap(tile.transform, () => hub.PlayGame(g));
            GameIcon(tile.transform, g, new Vector2(-150f, 78f), 140f);
            var best = s.BestFor(g.id);
            if (best > 0)
            {
                var badge = Kit.Shape(tile.transform, Theme.Inset, new Vector2(115f, 108f), new Vector2(220f, 64f), 999f);
                Kit.Strong(badge.transform, "Best " + best.ToString("N0"), 30, Theme.Text, Vector2.zero, new Vector2(210f, 60f), TextAnchor.MiddleCenter);
            }
            Kit.Strong(tile.transform, g.title, 44, Theme.Text, new Vector2(0f, -30f), new Vector2(420f, 60f));
            DiamondsLine(tile.transform, g, new Vector2(0f, -88f), "{0} of {1} left");
            var d = s.Game(g.id);
            Kit.Bar(tile.transform, new Vector2(0f, -136f), 420f, 18f, d != null ? (float)d.Left / Mathf.Max(1, d.limit) : 0f, Theme.Diamond);
        }

        static void BoardTile(HubController hub, Transform parent, GameDefinition g, Vector2 pos)
        {
            var tile = Kit.Card(parent, pos, new Vector2(236f, 290f), null, Ui.Top);
            Kit.Tap(tile.transform, () => hub.PlayGame(g));
            GameIcon(tile.transform, g, new Vector2(0f, 62f), 130f);
            var title = g.title.StartsWith("Tapzy ") ? g.title.Substring(6) : g.title;
            if (title.StartsWith("Snakes")) title = "Snakes";
            Kit.Strong(tile.transform, title, 36, Theme.Text, new Vector2(0f, -40f), new Vector2(226f, 50f), TextAnchor.MiddleCenter);
            DiamondsLine(tile.transform, g, new Vector2(0f, -94f), "{0} of {1}", 30, true);
        }

        /// <summary>"◆ 3 of 5 left", or "Limit reached today" once the game pays no more diamonds today.</summary>
        static void DiamondsLine(Transform parent, GameDefinition g, Vector2 pos, string format, int size = 32, bool centred = false)
        {
            var d = Services.State.Game(g.id);
            var left = d?.Left ?? 0;
            if (left <= 0)
            {
                Kit.Strong(parent, centred ? "Limit reached" : "Limit reached today", size, Theme.TextDim, pos, new Vector2(420f, 46f),
                    centred ? TextAnchor.MiddleCenter : TextAnchor.MiddleLeft);
                return;
            }
            var text = string.Format(format, left, d.limit);
            var width = size * 0.55f * text.Length;
            var start = centred ? -width * 0.5f - 10f : -200f;
            Kit.Draw(parent, Icon.Diamond, new Vector2(start + size * 0.4f, pos.y), size * 0.9f);
            Kit.Strong(parent, text, size, Theme.Diamond, new Vector2(start + size + 210f, pos.y), new Vector2(420f, 46f));
        }

        /// <summary>The game's tile: its colour with its tile art, or its initial while art is missing.</summary>
        public static void GameIcon(Transform parent, GameDefinition g, Vector2 pos, float size)
        {
            var box = Kit.Shape(parent, g.tileColour, pos, new Vector2(size, size), size * 0.22f);
            var art = g.icon != null ? g.icon : Art.Get("tile_" + g.id);
            if (art != null)
            {
                var img = Ui.Box(box.transform, Color.white, Vector2.zero, new Vector2(size * 0.86f, size * 0.86f), null, false);
                img.sprite = art;
                img.preserveAspect = true;
            }
            else
                Ui.Label(box.transform, g.title.Replace("Tapzy ", "").Substring(0, 1), Mathf.RoundToInt(size * 0.5f),
                    g.tileColour.Luminance() > 0.6f ? Theme.Dark : Theme.Text, Vector2.zero, new Vector2(size, size), bold: true, outline: false);
        }

        // ====================================================================================
        // Missions: daily, weekly, achievements
        // ====================================================================================

        public static void Missions(HubController hub, RectTransform root)
        {
            var content = Ui.Scroll(root);
            var s = Services.State;
            var y = -20f;

            var seg = Kit.Shape(content, Theme.Inset, new Vector2(0f, y - 55f), new Vector2(CardW, 110f), 999f, Ui.Top);
            var names = new[] { "Daily", "Weekly", "Achievements" };
            for (var i = 0; i < 3; i++)
            {
                var index = i;
                var pos = new Vector2(-330f + i * 330f, 0f);
                if (missionsTab == i) Kit.Shape(seg.transform, Theme.Coin, pos, new Vector2(320f, 92f), 999f);
                var t = Ui.Label(seg.transform, names[i], 38, missionsTab == i ? Theme.Dark : Theme.TextDim, pos, new Vector2(320f, 92f), bold: true, outline: false);
                var hit = Ui.Node(seg.transform, "Seg", pos, new Vector2(320f, 92f));
                Kit.Tap(hit, () =>
                {
                    missionsTab = index;
                    hub.Redraw();
                });
            }
            y -= 140f;

            if (missionsTab == 2)
            {
                var card = Kit.Card(content, new Vector2(0f, y - 160f), new Vector2(CardW, 320f), null, Ui.Top);
                Kit.Draw(card.transform, Icon.Trophy, new Vector2(0f, 70f), 110f);
                Kit.Strong(card.transform, "Achievements are coming", 42, Theme.Text, new Vector2(0f, -30f), new Vector2(900f, 60f), TextAnchor.MiddleCenter);
                Kit.Label(card.transform, "About 10 per game, with badges and exclusive skins.", 32, Theme.TextDim, new Vector2(0f, -90f), new Vector2(900f, 50f), TextAnchor.MiddleCenter);
                Ui.SetContentHeight(content, -y + 360f);
                return;
            }

            var list = missionsTab == 0 ? s.missions : s.weekly;
            var done = list.FindAll(m => m.completed).Count;
            var reset = missionsTab == 0 ? "Resets in " + Hours(s.dailyResetSeconds) : "Resets Monday at midnight";
            Kit.Strong(content, reset, 34, Theme.TextDim, new Vector2(-250f, y - 25f), new Vector2(500f, 50f), TextAnchor.MiddleLeft, Ui.Top);
            Kit.Strong(content, done + " of " + list.Count + " done", 34, Theme.TextDim, new Vector2(250f, y - 25f), new Vector2(500f, 50f), TextAnchor.MiddleRight, Ui.Top);
            y -= 70f;

            foreach (var m in list)
            {
                MissionCard(hub, content, m, ref y);
            }

            if (missionsTab == 0)
            {
                var all = s.DailyMissionsAllDone();
                var bonus = Kit.OutlinedCard(content, new Vector2(0f, y - 95f), new Vector2(CardW, 190f), Theme.Accent, Theme.Dark, 5f, Ui.Top);
                Kit.Draw(bonus.transform, Icon.Gift, new Vector2(-405f, 0f), 96f);
                Kit.Strong(bonus.transform, "Finish all three", 42, Theme.Text, new Vector2(-60f, 28f), new Vector2(560f, 56f));
                Kit.Label(bonus.transform, "Bonus +" + Economy.DailyBonusDiamonds + " diamonds and +" + Economy.DailyBonusEmbers + " Ember", 32, Theme.TextDim,
                    new Vector2(-60f, -28f), new Vector2(560f, 46f));
                if (s.dailyBonusClaimed) Kit.Draw(bonus.transform, Icon.Check, new Vector2(400f, 0f), 56f);
                else if (all)
                    Kit.Btn(bonus.transform, "Claim", Theme.Good, new Vector2(370f, 0f), new Vector2(190f, 96f),
                        () => Services.Missions.ClaimDailyBonus(r => Claimed(hub, r)), null, 38).gameObject.AddComponent<Pulse>().amount = 0.04f;
                y -= 220f;
            }

            var foot = Kit.Shape(content, Theme.Inset, new Vector2(0f, y - 70f), new Vector2(CardW, 140f), Theme.CardRadius, Ui.Top);
            Kit.Draw(foot.transform, Icon.Flame, new Vector2(-445f, 0f), 40f);
            Kit.Label(foot.transform, "Missions are the only way to earn Embers, which restore missed calendar days.", 32, Theme.TextDim,
                new Vector2(30f, 0f), new Vector2(860f, 110f));
            y -= 170f;
            Ui.SetContentHeight(content, -y + 20f);
        }

        static void MissionCard(HubController hub, Transform content, MissionState m, ref float y)
        {
            var card = Kit.Card(content, new Vector2(0f, y - 110f), new Vector2(CardW, 220f), null, Ui.Top);
            Kit.Strong(card.transform, m.description, 40, Theme.Text, new Vector2(-130f, 56f), new Vector2(700f, 60f));
            var fraction = m.target > 0 ? (float)m.progress / m.target : 0f;
            Kit.Bar(card.transform, new Vector2(-70f, -8f), 820f, 22f, fraction, m.completed ? Theme.Good : Theme.Coin);
            if (!m.completed) Kit.Strong(card.transform, Progress(m), 30, Theme.TextDim, new Vector2(420f, -8f), new Vector2(140f, 40f), TextAnchor.MiddleRight);

            // the three rewards in their own colours
            var rewards = Ui.Node(card.transform, "Rewards", new Vector2(-40f, -66f), new Vector2(880f, 50f));
            Kit.Strong(rewards, "+" + m.diamonds + " diamonds", 32, Theme.Diamond, new Vector2(-300f, 0f), new Vector2(280f, 50f));
            Kit.Strong(rewards, "+" + m.coins + " coins", 32, Theme.Coin, new Vector2(-40f, 0f), new Vector2(240f, 50f));
            Kit.Strong(rewards, "+" + m.embers + " Ember" + (m.embers == 1 ? "" : "s"), 32, Theme.Flame, new Vector2(190f, 0f), new Vector2(240f, 50f));

            var right = new Vector2(380f, 56f);
            if (m.claimed) Kit.Draw(card.transform, Icon.Check, right + new Vector2(20f, 0f), 56f);
            else if (m.completed)
            {
                var id = m.id;
                Kit.Btn(card.transform, "Claim", Theme.Good, right, new Vector2(190f, 92f), () => ClaimMission(hub, id), null, 38)
                    .gameObject.AddComponent<Pulse>().amount = 0.04f;
            }
            else if (!string.IsNullOrEmpty(m.gameId))
            {
                var g = Find(m.gameId);
                Kit.Btn(card.transform, "Go", Theme.Accent, right, new Vector2(160f, 92f), () => hub.PlayGame(g), null, 38);
            }
            else if (m.type == MissionType.CheckInDays)
                Kit.Btn(card.transform, "Go", Theme.Accent, right, new Vector2(160f, 92f), () => hub.Open(HubController.Page.Calendar), null, 38);
            else
                Kit.Btn(card.transform, "Go", Theme.Accent, right, new Vector2(160f, 92f), () => hub.Show(HubController.Tab.Games), null, 38);
            y -= 245f;
        }

        static string Hours(int seconds)
        {
            seconds = Mathf.Max(0, seconds);
            return seconds / 3600 + "h " + seconds % 3600 / 60 + "m";
        }

        // ====================================================================================
        // Shop: skins per game, paid with coins or diamonds
        // ====================================================================================

        public static void Shop(HubController hub, RectTransform root)
        {
            var s = Services.State;
            var games = Services.Games;
            if (games.Count == 0) return;
            if (Find(shopGame) == null) shopGame = games.Find(g => g.IsBoard)?.id ?? games[0].id;
            var game = Find(shopGame);
            var slots = Skins.SlotsFor(game.id);
            if (!slots.Contains(shopSlot)) shopSlot = slots.Count > 0 ? slots[0] : null;

            // game chips scroll sideways: board games first, as on the design
            var chips = Ui.Node(root, "Chips", new Vector2(0f, -60f), new Vector2(Ui.W, 110f), Ui.Top);
            var view = Ui.Fill(chips, "View");
            view.gameObject.AddComponent<RectMask2D>();
            var strip = Ui.Node(view, "Strip", Vector2.zero, new Vector2(10f, 110f));
            strip.anchorMin = strip.anchorMax = new Vector2(0f, 0.5f);
            strip.pivot = new Vector2(0f, 0.5f);
            var order = new List<GameDefinition>(games.FindAll(g => g.IsBoard));
            order.AddRange(games.FindAll(g => !g.IsBoard));
            var x = 40f;
            foreach (var g in order)
            {
                var name = g.title.Replace("Tapzy ", "");
                if (name.StartsWith("Snakes")) name = "Snakes";
                var w = 60f + name.Length * 22f;
                var id = g.id;
                Kit.Chip(strip, name, g.id == shopGame, new Vector2(x + w * 0.5f, 0f), new Vector2(w, 96f), () =>
                {
                    shopGame = id;
                    shopFocus = null;
                    hub.Redraw();
                }, new Vector2(0f, 0.5f), 36);
                x += w + 20f;
            }
            strip.sizeDelta = new Vector2(x + 20f, 110f);
            var hs = view.gameObject.AddComponent<ScrollRect>();
            view.gameObject.AddComponent<Image>().color = Color.clear;
            hs.content = strip;
            hs.viewport = view;
            hs.vertical = false;
            hs.horizontal = true;
            hs.movementType = ScrollRect.MovementType.Clamped;

            var content = Ui.Scroll(Ui.Fill(root, "Body", 0f, 130f, 0f, 0f));
            var y = -10f;

            // slot tabs (Boards / Strikers ...)
            if (slots.Count > 1)
            {
                var seg = Kit.Shape(content, Theme.Inset, new Vector2(0f, y - 55f), new Vector2(CardW, 110f), 999f, Ui.Top);
                var w = (CardW - 20f) / slots.Count;
                for (var i = 0; i < slots.Count; i++)
                {
                    var slot = slots[i];
                    var pos = new Vector2(-CardW * 0.5f + 10f + w * (i + 0.5f), 0f);
                    if (slot == shopSlot) Kit.Shape(seg.transform, Theme.Accent, pos, new Vector2(w - 10f, 92f), 999f);
                    Ui.Label(seg.transform, Plural(slot), 38, slot == shopSlot ? Theme.Text : Theme.TextDim, pos, new Vector2(w, 92f), bold: true, outline: false);
                    Kit.Tap(Ui.Node(seg.transform, "Seg", pos, new Vector2(w, 92f)), () =>
                    {
                        shopSlot = slot;
                        shopFocus = null;
                        hub.Redraw();
                    });
                }
                y -= 140f;
            }

            var skins = Skins.ForGame(game.id).FindAll(k => k.slot == shopSlot);
            var focus = Skins.Find(shopFocus);
            if (focus == null || focus.gameId != game.id || focus.slot != shopSlot)
                focus = skins.Find(k => k.ForSale && !s.Owns(k.id)) ?? skins.Find(k => k.ForSale) ?? (skins.Count > 0 ? skins[0] : null);

            // featured skin
            if (focus != null)
            {
                var card = Kit.Card(content, new Vector2(0f, y - 190f), new Vector2(CardW, 380f), null, Ui.Top);
                SkinPreview(card.transform, focus, new Vector2(-300f, 0f), new Vector2(300f, 300f));
                var tierColour = focus.tier == SkinTier.Epic ? Hex("B04AE0") : focus.tier == SkinTier.Rare ? Hex("4A6CF7") : Theme.PanelLight;
                var tag = Kit.Shape(card.transform, tierColour, new Vector2(30f, 130f), new Vector2(170f, 60f), 999f);
                Kit.Strong(tag.transform, focus.tier.ToString(), 30, Theme.Text, Vector2.zero, new Vector2(170f, 60f), TextAnchor.MiddleCenter);
                Ui.Label(card.transform, focus.name, 48, Theme.Text, new Vector2(170f, 64f), new Vector2(560f, 70f), TextAnchor.MiddleLeft, bold: true, outline: false);
                var owned = focus.tier == SkinTier.Default || s.Owns(focus.id);
                var equipped = (s.EquippedSkin(game.id, focus.slot) ?? DefaultId(game.id, focus.slot)) == focus.id;
                if (owned)
                {
                    Kit.Label(card.transform, equipped ? "Equipped" : "You own this skin", 34, equipped ? Theme.Good : Theme.TextDim, new Vector2(170f, 4f), new Vector2(560f, 50f));
                    if (!equipped)
                    {
                        var id = focus.id;
                        Kit.Btn(card.transform, "Equip", Theme.Good, new Vector2(170f, -100f), new Vector2(560f, 120f),
                            () => Services.Shop.Equip(id, r => hub.Toast(r.message)), null, 44);
                    }
                }
                else if (!focus.ForSale)
                    Kit.Label(card.transform, "From the calendar's 28-check-in chest", 34, Theme.TextDim, new Vector2(170f, 4f), new Vector2(560f, 50f));
                else
                {
                    Kit.Label(card.transform, "Pay with coins or diamonds", 34, Theme.TextDim, new Vector2(170f, 4f), new Vector2(560f, 50f));
                    var id = focus.id;
                    var coinBtn = Kit.Btn(card.transform, "  " + focus.CoinPrice.ToString("N0"), Theme.Coin, new Vector2(30f, -100f), new Vector2(270f, 120f),
                        () => Services.Shop.Buy(id, false, r => hub.Toast(r.message)), null, 42);
                    Kit.Draw(coinBtn.transform, Icon.Coin, new Vector2(-90f, 0f), 46f, Theme.Dark);
                    if (s.coins < focus.CoinPrice) Kit.Disable(coinBtn);
                    var gemBtn = Kit.Btn(card.transform, "  " + focus.DiamondPrice.ToString("N0"), Theme.Diamond, new Vector2(320f, -100f), new Vector2(270f, 120f),
                        () => Services.Shop.Buy(id, true, r => hub.Toast(r.message)), null, 42);
                    Kit.Draw(gemBtn.transform, Icon.Diamond, new Vector2(-70f, 0f), 46f, Theme.Dark);
                    if (s.diamonds < focus.DiamondPrice) Kit.Disable(gemBtn);
                }
                y -= 410f;
            }

            // every skin for this slot, then the month's exclusive
            var cells = new List<SkinDef>(skins);
            var c = s.calendar;
            var exclusive = new SkinDef
            {
                id = Skins.MonthlyExclusiveId(c.year, c.month), gameId = game.id, slot = shopSlot,
                name = c.monthName + " Gold", tier = SkinTier.Exclusive, colour = "FFC233"
            };
            cells.Add(exclusive);
            for (var i = 0; i < cells.Count; i++)
            {
                var k = cells[i];
                var pos = new Vector2(-340f + (i % 3) * 340f, y - 135f - (i / 3) * 290f);
                var selected = focus != null && k.id == focus.id;
                var cell = selected
                    ? Kit.OutlinedCard(content, pos, new Vector2(320f, 270f), Theme.Coin, null, 6f, Ui.Top)
                    : Kit.Card(content, pos, new Vector2(320f, 270f), null, Ui.Top);
                SkinPreview(cell.transform, k, new Vector2(0f, 46f), new Vector2(270f, 140f));
                Kit.Strong(cell.transform, k.name, 32, Theme.Text, new Vector2(0f, -58f), new Vector2(300f, 44f), TextAnchor.MiddleCenter);
                var isEquipped = (s.EquippedSkin(game.id, k.slot) ?? DefaultId(game.id, k.slot)) == k.id;
                string line;
                var colour = Theme.TextDim;
                if (k.tier == SkinTier.Exclusive)
                {
                    line = s.Owns(k.id) ? "Owned" : "28-day chest";
                }
                else if (isEquipped)
                {
                    line = "Equipped";
                    colour = Theme.Good;
                }
                else if (k.tier == SkinTier.Default || s.Owns(k.id)) line = "Owned";
                else
                {
                    line = k.CoinPrice.ToString("N0") + " / " + k.DiamondPrice;
                    colour = Theme.Text;
                }
                Kit.Strong(cell.transform, line, 30, colour, new Vector2(0f, -104f), new Vector2(300f, 44f), TextAnchor.MiddleCenter);
                if (k.tier == SkinTier.Exclusive && !s.Owns(k.id)) Kit.Draw(cell.transform, Icon.Lock, new Vector2(0f, 46f), 70f, Theme.Dark);
                var fid = k.id;
                if (k.tier != SkinTier.Exclusive)
                    Kit.Tap(cell.transform, () =>
                    {
                        shopFocus = fid;
                        hub.Redraw();
                    });
            }
            y -= Mathf.CeilToInt(cells.Count / 3f) * 290f + 10f;

            // coin packs through Google Play billing: two rows of two, the store's own local price on each
            Kit.Strong(content, "Coin packs", 40, Theme.Text, new Vector2(-250f, y - 30f), new Vector2(500f, 60f), TextAnchor.MiddleLeft, Ui.Top);
            y -= 70f;
            var packs = Economy.CoinPacks;
            for (var i = 0; i < packs.Length; i++)
            {
                var p = packs[i];
                var pos = new Vector2(i % 2 == 0 ? -255f : 255f, y - 80f - (i / 2) * 180f);
                var pack = Kit.OutlinedCard(content, pos, new Vector2(490f, 160f), Theme.Coin, Theme.Inset, 6f, Ui.Top);
                Kit.Draw(pack.transform, Icon.Coin, new Vector2(-170f, 28f), 48f);
                Kit.Strong(pack.transform, p.coins.ToString("N0"), 44, Theme.Text, new Vector2(30f, 28f), new Vector2(330f, 56f), TextAnchor.MiddleCenter);
                Kit.Strong(pack.transform, p.name + "  ·  " + Services.CoinStore.PriceOf(p), 32, Theme.Coin, new Vector2(0f, -38f), new Vector2(460f, 50f), TextAnchor.MiddleCenter);
                var id = p.id;
                Kit.Tap(pack.transform, () => Services.CoinStore.Buy(id, r =>
                {
                    hub.Toast(r.message);
                    if (r.ok && r.coins > 0) hub.Redraw();
                }));
            }
            y -= Mathf.CeilToInt(packs.Length / 2f) * 180f + 10f;
            Kit.Label(content, "Coins buy skins only. They never become diamonds or gift cards.", 30, Theme.TextDim,
                new Vector2(0f, y - 30f), new Vector2(CardW, 50f), TextAnchor.MiddleCenter, anchor: Ui.Top);
            y -= 80f;
            Ui.SetContentHeight(content, -y + 20f);
        }

        static string DefaultId(string gameId, string slot) =>
            Skins.ForGame(gameId).Find(k => k.slot == slot && k.tier == SkinTier.Default)?.id;

        static string Plural(string slot) => slot.EndsWith("s") ? slot : slot == "Dice" ? "Dice" : slot + "s";

        /// <summary>A stand-in preview until skin art exists: the skin's colour in a frame of a darker shade.</summary>
        static void SkinPreview(Transform parent, SkinDef k, Vector2 pos, Vector2 size)
        {
            var main = Hex(k.colour);
            var frame = Kit.Shape(parent, main.Luminance() > 0.7f ? main.Shade(0.6f) : main.Shade(1.6f), pos, size, 24f);
            Kit.Shape(frame.transform, main, Vector2.zero, size - new Vector2(28f, 28f), 16f);
        }

        // ====================================================================================
        // Redeem: gift cards for diamonds
        // ====================================================================================

        public static void Redeem(HubController hub, RectTransform root)
        {
            var content = Ui.Scroll(root);
            var y = -20f;
            Kit.Label(content, Economy.DiamondsPerRupee + " diamonds = ₹1. Diamonds come only from wins, missions and calendar chests; they can never be bought.",
                32, Theme.TextDim, new Vector2(0f, y - 45f), new Vector2(CardW, 90f), TextAnchor.UpperLeft, anchor: Ui.Top);
            y -= 120f;

            var diamonds = Services.Wallet.Diamonds;
            Services.Backend.GetGiftCards(cards =>
            {
                if (content == null) return;
                foreach (var card in cards)
                {
                    var c = card;
                    var row = Kit.Card(content, new Vector2(0f, y - 95f), new Vector2(CardW, 190f), null, Ui.Top);
                    Kit.Draw(row.transform, Icon.Gift, new Vector2(-420f, 20f), 80f);
                    Kit.Strong(row.transform, "₹" + c.rupees + "  " + c.brand, 44, Theme.Text, new Vector2(-90f, 46f), new Vector2(560f, 60f));
                    Kit.Strong(row.transform, Ui.Coins(Mathf.Min(diamonds, c.price)) + " / " + Ui.Coins(c.price) + " diamonds", 32, Theme.TextDim,
                        new Vector2(-90f, -6f), new Vector2(560f, 46f));
                    Kit.Bar(row.transform, new Vector2(-90f, -56f), 560f, 20f, (float)diamonds / c.price, Theme.Diamond);
                    var btn = Kit.Btn(row.transform, "Get", Theme.Good, new Vector2(385f, 0f), new Vector2(180f, 110f), () => RequestCard(hub, c), null, 42);
                    if (diamonds < c.price) Kit.Disable(btn);
                    y -= 215f;
                }
                Kit.Label(content,
                    "To redeem you sign in with Google or your phone number, your account must be at least " + Economy.RedeemMinAccountAgeDays +
                    " days old, and you must be 18 or older. Each request is reviewed; codes arrive within 3 days.",
                    30, Theme.TextDim, new Vector2(0f, y - 70f), new Vector2(CardW, 140f), TextAnchor.UpperLeft, anchor: Ui.Top);
                y -= 170f;

                var requests = Services.State.redemptions;
                if (requests != null && requests.Count > 0)
                {
                    Ui.Label(content, "Your requests", 44, Theme.Text, new Vector2(-250f, y - 30f), new Vector2(500f, 60f), TextAnchor.MiddleLeft, Ui.Top, true, false);
                    y -= 80f;
                    foreach (var r in requests)
                    {
                        var row = Kit.Card(content, new Vector2(0f, y - 75f), new Vector2(CardW, 150f), null, Ui.Top);
                        Kit.Strong(row.transform, "₹" + r.rupees + "  " + r.brand, 40, Theme.Text, new Vector2(-150f, 34f), new Vector2(640f, 56f));
                        var detail = r.status == "sent" ? "Code: " + r.code
                            : r.status == "rejected" ? "Not approved" + (string.IsNullOrEmpty(r.note) ? "" : ": " + r.note) + ". Diamonds returned."
                            : "Requested " + r.day + ". Waiting for review.";
                        Kit.Label(row.transform, detail, 30, r.status == "sent" ? Theme.Coin : Theme.TextDim, new Vector2(-40f, -30f), new Vector2(860f, 50f));
                        Kit.Strong(row.transform, r.status == "sent" ? "Sent" : r.status == "rejected" ? "Refunded" : "Pending", 32,
                            r.status == "sent" ? Theme.Good : r.status == "rejected" ? Theme.Bad : Theme.Coin, new Vector2(380f, 34f), new Vector2(200f, 50f), TextAnchor.MiddleRight);
                        if (r.status == "sent")
                        {
                            var code = r.code;
                            Kit.Btn(row.transform, "Copy", Theme.PanelLight, new Vector2(400f, -30f), new Vector2(150f, 70f), () =>
                            {
                                GUIUtility.systemCopyBuffer = code;
                                hub.Toast("Code copied");
                            }, null, 30);
                        }
                        y -= 170f;
                    }
                }
                Ui.SetContentHeight(content, -y + 30f);
            });
        }

        /// <summary>
        /// Guests sign in first (the server requires it). Then the player confirms the card, the price and
        /// that they are 18 or older (GDD: redemption is 18+), and only then is the request sent.
        /// </summary>
        static void RequestCard(HubController hub, GiftCard card)
        {
            void Confirm() => HubPopups.Redeem(hub, card, Services.Wallet.Diamonds, () =>
                Services.Backend.RequestRedemption(card.id, true, reply =>
                {
                    Services.Apply(reply.state);
                    if (reply.ok) HubPopups.Message(hub, "Request sent", reply.message);
                    else hub.Toast(reply.message);
                }));

            if (Services.Backend.Online && Services.Auth.IsGuest)
                HubPopups.SignIn(hub, "Sign in to redeem gift cards. It keeps your diamonds safe and tells us where to send your code.", Confirm);
            else Confirm();
        }

        // ---------- helpers ----------

        public static GameDefinition Find(string id) => string.IsNullOrEmpty(id) ? null : Services.Catalogue.Find(id);

        static GameDefinition FirstGame()
        {
            var g = Services.Games;
            return g.Count > 0 ? g[0] : null;
        }

        public static Color Hex(string hex) => Theme.Hex(hex);
    }
}
