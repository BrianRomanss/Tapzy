using System.Collections;
using Tapzy.Core;
using Tapzy.UI;
using UnityEngine;
using UnityEngine.UI;

namespace Tapzy.Hub
{
    /// <summary>
    /// The monthly check-in calendar (GDD v2 screen 3): the streak and the four chests on one track, a stamped month,
    /// the card that restores a missed day with Embers, and today's check-in button.
    /// </summary>
    public static class CalendarPage
    {
        const float CardW = 1000f;
        static readonly string[] WeekShort = { "Mon", "Tue", "Wed", "Thu", "Fri", "Sat", "Sun" };
        static readonly string[] WeekNames = { "Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday", "Sunday" };
        static readonly Color Checked = Theme.Hex("2F9E58"), Missed = Theme.Hex("4A2350");

        static int restoreDay; // the missed day picked for restoring (0 = the latest)
        static int stampDay;   // this day's cell is stamped in with a bounce the next time it is drawn

        public static void Draw(HubController hub, RectTransform root)
        {
            var s = Services.State;
            var c = s.calendar;
            Kit.Back(root, hub.Back);
            HubPages.Title(root, c.monthName ?? "", c.checkIns + (c.checkIns == 1 ? " check-in this month" : " check-ins this month"), 400f);
            HubPages.Balances(hub, root);

            var content = Ui.Scroll(Ui.Fill(root, "Body", 0f, 200f, 0f, 200f));
            var y = -20f;
            var stamping = stampDay > 0 && c.IsChecked(stampDay);
            Track(hub, content, c, stamping, ref y);
            Month(hub, content, c, ref y);
            if (restoreDay > 0) Restore(hub, content, s, ref y);
            Ui.SetContentHeight(content, -y + 20f);

            if (!c.checkedInToday)
            {
                Button btn = null;
                btn = Kit.IconLabelBtn(root, "Check in  +" + c.todayCoins, Icon.Coin, Theme.Good, new Vector2(0f, 100f), new Vector2(CardW, 150f), () => CheckIn(hub, btn), Ui.Bottom, 60);
                btn.gameObject.AddComponent<Pulse>().amount = 0.02f;
            }
            else
            {
                var done = Kit.Plate(root, Theme.Inset, new Vector2(0f, 100f), new Vector2(CardW, 130f), Theme.ButtonRadius, Ui.Bottom, 0f, false);
                Kit.Draw(done.transform, Icon.Check, new Vector2(-400f, 0f), 64f);
                Ui.Fit(Kit.Strong(done.transform, "Checked in today. See you tomorrow!", 42, Theme.Good, new Vector2(50f, 0f), new Vector2(800f, 60f), TextAnchor.MiddleCenter), 30);
            }
        }

        // ---------- the streak and the chests ----------

        static void Track(HubController hub, Transform content, CalendarState c, bool stamping, ref float y)
        {
            var card = Kit.Card(content, new Vector2(0f, y - 175f), new Vector2(CardW, 350f), null, Ui.Top);
            var flame = Kit.Draw(card.transform, Icon.Flame, new Vector2(-425f, 120f), 104f);
            if (stamping) flame.gameObject.AddComponent<PopIn>().from = 1.8f;
            var streak = Ui.FitLine(Ui.Label(card.transform, c.streak + "-day streak", 58, Theme.Text, new Vector2(-145f, 119f), new Vector2(430f, 84f), TextAnchor.MiddleLeft, bold: true), 36);
            if (stamping) streak.gameObject.AddComponent<PopIn>().from = 1.35f;

            var last = Economy.ChestAt.Length - 1;
            var ready = false;
            for (var i = 0; i <= last; i++) ready |= c.ChestReady(i);
            var next = c.NextChest();
            var togo = next >= 0 ? Economy.ChestAt[next] - c.checkIns : 0;
            var goal = ready ? "A chest is ready!" : next < 0 ? "All chests reached" : togo == 1 ? "1 more for a chest" : togo + " more for a chest";
            Kit.Strong(card.transform, goal, 36, ready ? Theme.Coin : Theme.TextDim, new Vector2(265f, 119f), new Vector2(400f, 54f), TextAnchor.MiddleRight);

            // the chests stand on the bar exactly where they are reached
            const float left = -440f, width = 840f, barY = -68f;
            Kit.Bar(card.transform, new Vector2(left + width * 0.5f, barY), width, 28f, c.checkIns / (float)Economy.ChestAt[last], Theme.Good);
            for (var i = 0; i <= last; i++)
            {
                var x = left + width * Economy.ChestAt[i] / Economy.ChestAt[last];
                var open = c.ChestOpen(i);
                var isReady = c.ChestReady(i);
                if (isReady) HubFx.Rays(card.transform, new Vector2(x, 2f), 250f, Theme.Coin.Alpha(0.75f), null, 30f);
                var mark = Kit.Dot(card.transform, Theme.Outline, new Vector2(x, barY), 62f);
                Kit.Dot(mark.transform, c.checkIns >= Economy.ChestAt[i] ? Theme.Good : Theme.PanelLight, Vector2.zero, 50f);
                Kit.Strong(mark.transform, Economy.ChestAt[i].ToString(), 28, Theme.Text, Vector2.zero, new Vector2(60f, 40f), TextAnchor.MiddleCenter);
                var chest = Kit.Draw(card.transform, open ? Icon.ChestOpen : Icon.Chest, new Vector2(x, 12f), isReady ? 138f : 124f);
                if (isReady)
                {
                    chest.gameObject.AddComponent<Pulse>().amount = 0.07f;
                    var index = i;
                    Kit.Tap(Ui.Node(card.transform, "Open chest " + Economy.ChestAt[i], new Vector2(x, -30f), new Vector2(200f, 250f)), () => OpenChest(hub, index));
                }
                else if (!open && next == i && togo == 1) chest.gameObject.AddComponent<Wiggle>(); // one check-in away

                if (open) Kit.Strong(card.transform, "Opened", 30, Theme.TextDim, new Vector2(x, -128f), new Vector2(200f, 44f), TextAnchor.MiddleCenter);
                else if (isReady)
                {
                    var tag = Kit.Plate(card.transform, Theme.Good, new Vector2(x, -126f), new Vector2(168f, 66f), 22f, null, 6f);
                    Ui.Label(tag.transform, "Open", 38, Theme.Text, new Vector2(0f, 3f), new Vector2(160f, 56f), bold: true);
                    tag.transform.SetSiblingIndex(card.transform.childCount - 2); // the tap area stays on top
                }
                else
                {
                    Kit.Tally(card.transform, Icon.Diamond, Economy.ChestDiamonds[i].ToString(), new Vector2(i == last ? x - 34f : x, -128f), 46f, Theme.Diamond);
                    // the last chest also holds the month's skin
                    if (i == last) Kit.Tally(card.transform, Icon.Star, "", new Vector2(x + 58f, -128f), 46f, Theme.Text);
                }
            }
            y -= 380f;
        }

        static void OpenChest(HubController hub, int index)
        {
            Services.Daily.OpenChest(index, r =>
            {
                if (!r.ok)
                {
                    hub.Toast(r.message);
                    return;
                }
                var last = index == Economy.ChestAt.Length - 1;
                RewardPopup.Show(hub, new Prize
                {
                    title = Economy.ChestAt[index] + " check-ins!", note = last ? "Your new skin works in every game. Equip it in the Shop" : null,
                    diamonds = r.diamonds > 0 ? r.diamonds : Economy.ChestDiamonds[index], skin = last ? Skins.MonthSkin(r.state.calendar.year, r.state.calendar.month, "carrom", "Board") : null, chest = true, big = last
                });
            });
        }

        // ---------- the month ----------

        static void Month(HubController hub, Transform content, CalendarState c, ref float y)
        {
            const float across = 143f, down = 136f;
            for (var i = 0; i < 7; i++)
                Kit.Strong(content, WeekShort[i], 32, Theme.TextDim, new Vector2((i - 3) * across, y - 22f), new Vector2(140f, 44f), TextAnchor.MiddleCenter, Ui.Top);
            y -= 52f;
            if (restoreDay == 0 || !c.IsMissed(restoreDay)) restoreDay = c.latestMissed;
            var size = new Vector2(136f, 128f);
            for (var d = 1; d <= c.daysInMonth; d++)
            {
                var slot = c.firstWeekday + d - 1;
                var pos = new Vector2((slot % 7 - 3) * across, y - size.y * 0.5f - slot / 7 * down);
                if (d == c.today && !c.checkedInToday)
                {
                    var cell = Day(content, d, pos, size, Theme.Coin, Theme.Dark, Icon.Coin, 72f);
                    cell.gameObject.AddComponent<Pulse>().amount = 0.05f; // pulses until tapped
                    Kit.Tap(cell.transform, () => CheckIn(hub, cell));
                }
                else if (c.IsChecked(d))
                {
                    // a restored day keeps the flame that bought it back
                    var restored = c.restoredDays != null && c.restoredDays.Contains(d);
                    var cell = Day(content, d, pos, size, Checked, Theme.Text, restored ? Icon.Flame : Icon.Check, 66f, d == c.today ? Theme.Coin : (Color?)null);
                    if (d != stampDay) continue;
                    cell.gameObject.AddComponent<PopIn>().from = 1.9f;
                    cell.transform.SetAsLastSibling();
                    stampDay = 0;
                }
                else if (c.IsMissed(d))
                {
                    var day = d;
                    var cell = Day(content, d, pos, size, Missed, Theme.Bad, Icon.Cross, 48f, d == restoreDay ? Theme.Bad : (Color?)null);
                    Kit.Tap(cell.transform, () =>
                    {
                        restoreDay = day;
                        hub.Redraw();
                    });
                }
                else
                {
                    var cell = Kit.Shape(content, Theme.Inset, pos, size - new Vector2(8f, 8f), 26f, Ui.Top);
                    Ui.Label(cell.transform, d.ToString(), 40, Theme.TextDim.Alpha(d < c.today ? 0.4f : 0.75f), Vector2.zero, size, bold: true, outline: false);
                }
            }
            y -= (c.firstWeekday + c.daysInMonth + 6) / 7 * down + 14f;
        }

        /// <summary>A raised day cell: its number in the corner and a stamp. With an outline it stands out from its row.</summary>
        static Image Day(Transform content, int d, Vector2 pos, Vector2 size, Color fill, Color ink, Icon stamp, float stampSize, Color? outline = null)
        {
            var cell = outline.HasValue
                ? Kit.OutlinedCard(content, pos, size, outline.Value, fill, 6f, Ui.Top)
                : Kit.Plate(content, fill, pos, size, 28f, Ui.Top, 6f);
            cell.name = "Day " + d;
            Kit.Strong(cell.transform, d.ToString(), 32, ink, new Vector2(-30f, 28f), new Vector2(60f, 44f), TextAnchor.MiddleCenter);
            Kit.Draw(cell.transform, stamp, new Vector2(18f, -6f), stampSize, stamp == Icon.Check ? Color.white : (Color?)null);
            return cell;
        }

        // ---------- restore a missed day ----------

        static void Restore(HubController hub, Transform content, PlayerState s, ref float y)
        {
            var c = s.calendar;
            var weekday = (c.firstWeekday + restoreDay - 1) % 7;
            var card = Kit.OutlinedCard(content, new Vector2(0f, y - 178f), new Vector2(CardW, 356f), Theme.Bad, null, 6f, Ui.Top);
            Ui.FitLine(Kit.Strong(card.transform, WeekNames[weekday] + ", " + c.monthName.Substring(0, 3) + " " + restoreDay + " was missed", 42, Theme.Text,
                new Vector2(-120f, 126f), new Vector2(660f, 58f)), 28);
            var purse = Ui.Node(card.transform, "Embers", new Vector2(352f, 124f), new Vector2(200f, 80f));
            hub.Purse.Pill(purse, Icon.Flame, Vector2.zero, new Vector2(180f, 80f));
            if (c.nextRestoreCost <= 0)
            {
                Kit.Label(card.transform, "No restores left this month. Missed days can be restored 3 times a month.", 34, Theme.TextDim,
                    new Vector2(0f, -10f), new Vector2(900f, 100f));
                y -= 386f;
                return;
            }

            var why = restoreDay == c.latestMissed && c.streak > 0 && c.streakIfRestored > c.streak + 1
                ? "Restore it to turn your " + c.streak + "-day streak back into " + c.streakIfRestored + " days."
                : "Restore it to count it for this month's chests and your streak.";
            Ui.Fit(Kit.Label(card.transform, why, 32, Theme.TextDim, new Vector2(0f, 70f), new Vector2(900f, 46f)), 24);
            var cost = c.nextRestoreCost;
            var day = restoreDay;
            var enough = s.embers >= cost;
            var btn = Kit.IconLabelBtn(card.transform, "Restore  " + cost, Icon.Flame, Theme.Coin, new Vector2(enough ? 0f : -230f, -16f), new Vector2(enough ? 900f : 440f, 116f), () =>
            {
                stampDay = day;
                Services.Daily.Restore(day, r =>
                {
                    hub.Toast(r.message);
                    if (r.ok) Sfx.Play(Cue.PowerUp, 0.7f);
                    else stampDay = 0;
                });
            }, null, 46);
            if (!enough)
            {
                Kit.Disable(btn);
                Kit.Btn(card.transform, "Earn Embers", Theme.Accent, new Vector2(230f, -16f), new Vector2(440f, 116f), () => hub.Show(HubController.Tab.Missions), null, 46);
            }
            var left = Economy.RestoreCost.Length - c.restoresUsed;
            Kit.Label(card.transform, left + " restore" + (left == 1 ? "" : "s") + " left this month. Embers come only from missions. A restored day counts for chests, not for coins.",
                26, Theme.TextDim, new Vector2(0f, -116f), new Vector2(900f, 74f));
            y -= 386f;
        }

        // ---------- check in ----------

        static void CheckIn(HubController hub, Component from)
        {
            var origin = HubFx.ScreenPos(from);
            stampDay = Services.State.calendar.today; // the page is redrawn before the reply arrives here
            Services.Daily.CheckIn(r =>
            {
                if (!r.ok)
                {
                    stampDay = 0;
                    hub.Toast(r.message);
                    return;
                }
                HubFx.Fly(hub, Icon.Coin, r.coins, origin);
                Sfx.Play(Cue.Place, 0.9f);
                Haptics.Medium();
                hub.StartCoroutine(OfferRemindersSoon(hub));
            });
        }

        static IEnumerator OfferRemindersSoon(HubController hub)
        {
            yield return new WaitForSeconds(2.2f); // let the coins land first
            if (hub != null) HubPopups.OfferReminders(hub);
        }
    }
}
