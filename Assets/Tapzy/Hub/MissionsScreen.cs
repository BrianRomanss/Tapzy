using System.Collections.Generic;
using Tapzy.Core;
using Tapzy.UI;
using UnityEngine;
using UnityEngine.UI;

namespace Tapzy.Hub
{
    /// <summary>
    /// The Missions tab (GDD v2 screen 5): three daily missions with a bonus chest, five weekly ones, and achievements
    /// to come. A claimed reward flies from its card to the balances in the header.
    /// </summary>
    public static class MissionsScreen
    {
        const float CardW = 1000f;
        static int tab; // 0 daily, 1 weekly, 2 achievements

        public static void Draw(HubController hub, RectTransform root)
        {
            var content = Ui.Scroll(root);
            var s = Services.State;
            var y = -16f;

            var names = new[] { "Daily", "Weekly", "Achievements" };
            var widths = new[] { 270f, 290f, 400f };
            var x = -CardW * 0.5f;
            for (var i = 0; i < names.Length; i++)
            {
                var index = i;
                var chip = Kit.Chip(content, names[i], tab == i, new Vector2(x + widths[i] * 0.5f, y - 50f), new Vector2(widths[i], 100f), () =>
                {
                    tab = index;
                    hub.Redraw();
                }, Ui.Top, 44);
                var waiting = i == 0 ? Waiting(s.missions) || s.DailyMissionsAllDone() && !s.dailyBonusClaimed : i == 1 && Waiting(s.weekly);
                if (waiting && tab != i) Kit.Badge(chip.transform, new Vector2(widths[i] * 0.5f - 12f, 40f), 40f);
                x += widths[i] + 20f;
            }
            y -= 128f;

            if (tab == 2)
            {
                var card = Kit.Card(content, new Vector2(0f, y - 220f), new Vector2(CardW, 440f), null, Ui.Top);
                HubFx.Rays(card.transform, new Vector2(0f, 70f), 400f, Theme.Coin.Alpha(0.4f));
                Kit.Draw(card.transform, Icon.Trophy, new Vector2(0f, 70f), 210f);
                Ui.Label(card.transform, "Achievements are coming", 56, Theme.Text, new Vector2(0f, -80f), new Vector2(940f, 80f), bold: true);
                Kit.Label(card.transform, "About 10 per game, with badges and exclusive skins.", 34, Theme.TextDim, new Vector2(0f, -146f), new Vector2(900f, 50f), TextAnchor.MiddleCenter);
                Ui.SetContentHeight(content, -y + 470f);
                return;
            }

            var list = tab == 0 ? s.missions : s.weekly;
            var done = list.FindAll(m => m.completed).Count;
            if (tab == 0) BonusChest(hub, content, s, done, ref y);
            var reset = tab == 0 ? "New missions in " + Hours(s.dailyResetSeconds) : "New missions on Monday";
            Kit.Strong(content, reset, 36, Theme.TextDim, new Vector2(-200f, y - 22f), new Vector2(600f, 50f), TextAnchor.MiddleLeft, Ui.Top);
            Kit.Strong(content, done + " of " + list.Count + " done", 36, done > 0 && done == list.Count ? Theme.Good : Theme.TextDim, new Vector2(300f, y - 22f), new Vector2(400f, 50f), TextAnchor.MiddleRight, Ui.Top);
            y -= 60f;

            foreach (var m in list) Card(hub, content, m, ref y);

            var foot = Kit.Shape(content, Theme.Inset, new Vector2(0f, y - 60f), new Vector2(CardW, 120f), Theme.CardRadius, Ui.Top);
            Kit.Draw(foot.transform, Icon.Flame, new Vector2(-436f, 0f), 72f);
            Kit.Label(foot.transform, "Missions are the only way to earn Embers, which restore missed calendar days.", 32, Theme.TextDim,
                new Vector2(38f, 0f), new Vector2(850f, 100f));
            y -= 150f;
            Ui.SetContentHeight(content, -y + 20f);
        }

        static bool Waiting(List<MissionState> list) => list.Exists(m => m.completed && !m.claimed);

        // ---------- the daily bonus chest ----------

        static void BonusChest(HubController hub, Transform content, PlayerState s, int done, ref float y)
        {
            var count = Mathf.Max(1, s.missions.Count);
            var opened = s.dailyBonusClaimed;
            var ready = !opened && s.DailyMissionsAllDone();
            var card = Kit.Plate(content, Theme.Accent, new Vector2(0f, y - 135f), new Vector2(CardW, 270f), Theme.CardRadius, Ui.Top);
            card.name = "Daily chest";
            Ui.Label(card.transform, "Daily chest", 64, Theme.Text, new Vector2(-190f, 76f), new Vector2(560f, 90f), TextAnchor.MiddleLeft, bold: true);

            var at = new Vector2(340f, ready ? 36f : 12f);
            if (!opened) HubFx.Rays(card.transform, at, ready ? 260f : 220f, Theme.Coin.Alpha(ready ? 0.8f : 0.3f), null, ready ? 30f : 10f);
            var chest = Kit.Draw(card.transform, opened ? Icon.ChestOpen : Icon.Chest, at, 190f);
            if (opened)
                Ui.FitLine(Kit.Strong(card.transform, "Opened today. A new chest tomorrow!", 34, Theme.Text, new Vector2(-160f, 12f), new Vector2(620f, 50f)), 26);
            else
            {
                Kit.Strong(card.transform, ready ? "All done! Your chest is ready." : "Finish all " + count + " missions to open it", 34, Theme.Text, new Vector2(-170f, 12f), new Vector2(600f, 50f));
                Kit.Tally(card.transform, Icon.Diamond, "+" + Economy.DailyBonusDiamonds, new Vector2(-72f, -66f), 56f, Theme.Text, TextAnchor.MiddleLeft);
                Kit.Tally(card.transform, Icon.Flame, "+" + Economy.DailyBonusEmbers, new Vector2(52f, -66f), 56f, Theme.Text, TextAnchor.MiddleLeft);
            }

            // one step for each mission
            var room = opened ? 600f : 370f;
            var w = (room - 16f * (count - 1)) / count;
            for (var i = 0; i < count; i++)
            {
                var step = Kit.Shape(card.transform, Theme.Outline, new Vector2(-470f + w * (i + 0.5f) + 16f * i, -66f), new Vector2(w, 46f), 999f);
                Kit.Shape(step.transform, i < done ? Theme.Good : Theme.Inset, Vector2.zero, new Vector2(w - 10f, 36f), 999f);
                if (i < done) Kit.Draw(step.transform, Icon.Check, Vector2.zero, 32f, Color.white);
            }

            if (ready)
            {
                chest.gameObject.AddComponent<Pulse>().amount = 0.06f;
                Kit.Btn(card.transform, "Open", Theme.Good, new Vector2(340f, -76f), new Vector2(240f, 100f), () => OpenBonus(hub), null, 52);
                Kit.Tap(card.transform, () => OpenBonus(hub));
            }
            y -= 296f;
        }

        static void OpenBonus(HubController hub)
        {
            Services.Missions.ClaimDailyBonus(r =>
            {
                if (r.ok) RewardPopup.Show(hub, new Prize { title = "Daily chest!", note = "All of today's missions done", diamonds = r.diamonds, embers = r.embers, coins = r.coins, chest = true });
                else hub.Toast(r.message);
            });
        }

        // ---------- one mission ----------

        static void Card(HubController hub, Transform content, MissionState m, ref float y)
        {
            var at = new Vector2(0f, y - 115f);
            var size = new Vector2(CardW, 230f);
            var ready = m.completed && !m.claimed;
            var card = ready ? Kit.OutlinedCard(content, at, size, Theme.Good, null, 6f, Ui.Top) : Kit.Card(content, at, size, m.claimed ? Theme.Panel.Shade(0.72f) : (Color?)null, Ui.Top);
            card.name = "Mission " + m.id;

            var picture = new Vector2(-396f, 4f);
            var g = HubScreens.Find(m.gameId);
            if (g != null) HubScreens.GameIcon(card.transform, g, picture, 160f);
            else
            {
                var plate = Kit.Plate(card.transform, Theme.Accent, picture, new Vector2(160f, 160f), 34f, null, 6f);
                Kit.Draw(plate.transform, m.type == MissionType.CheckInDays ? Icon.Calendar : m.type == MissionType.WinHardBot ? Icon.Trophy : Icon.Clipboard, new Vector2(0f, 3f), 120f);
            }

            var ink = m.claimed ? Theme.TextDim : Theme.Text;
            Ui.FitLine(Kit.Strong(card.transform, m.description, 42, ink, new Vector2(-24f, 62f), new Vector2(540f, 64f)), 26);

            const float left = -294f, width = 540f;
            Kit.Bar(card.transform, new Vector2(left + width * 0.5f, -14f), width, 34f, m.claimed ? 1f : m.target > 0 ? (float)m.progress / m.target : 0f, m.completed ? Theme.Good : Theme.Coin);
            var count = Ui.Label(card.transform, m.completed ? "Done" : m.progress.ToString("N0") + " / " + m.target.ToString("N0"), 32, Theme.Text,
                new Vector2(left + width * 0.5f, -13f), new Vector2(width - 40f, 44f), bold: true);
            Ui.FitLine(count, 22);

            Kit.Tally(card.transform, Icon.Diamond, "+" + m.diamonds, new Vector2(left, -73f), 50f, ink, TextAnchor.MiddleLeft);
            Kit.Tally(card.transform, Icon.Coin, "+" + m.coins, new Vector2(left + 172f, -73f), 50f, ink, TextAnchor.MiddleLeft);
            Kit.Tally(card.transform, Icon.Flame, "+" + m.embers, new Vector2(left + 382f, -73f), 50f, ink, TextAnchor.MiddleLeft);

            var right = new Vector2(372f, 4f);
            if (m.claimed) Kit.Draw(card.transform, Icon.Check, right, 104f);
            else if (ready)
            {
                Button claim = null;
                claim = Kit.Btn(card.transform, "Claim", Theme.Good, right, new Vector2(212f, 130f), () => Claim(hub, m.id, claim), null, 54);
                claim.gameObject.AddComponent<Pulse>().amount = 0.04f;
            }
            else
                Kit.Btn(card.transform, "Go", Theme.Accent, right, new Vector2(190f, 116f), () =>
                {
                    if (g != null) hub.PlayGame(g);
                    else if (m.type == MissionType.CheckInDays) hub.Open(HubController.Page.Calendar);
                    else hub.Show(HubController.Tab.Games);
                }, null, 54);
            y -= 254f;
        }

        /// <summary>Claims a finished mission; its rewards fly from the button to the balances.</summary>
        public static void Claim(HubController hub, string id, Component from)
        {
            var origin = HubFx.ScreenPos(from);
            Services.Missions.Claim(id, r =>
            {
                if (r.ok) HubFx.FlyAll(hub, origin, r.coins, r.diamonds, r.embers);
                else hub.Toast(r.message);
            });
        }

        static string Hours(int seconds)
        {
            seconds = Mathf.Max(0, seconds);
            return seconds / 3600 + "h " + seconds % 3600 / 60 + "m";
        }
    }
}
