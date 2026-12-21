using System;
using System.Collections.Generic;
using Tapzy.Contract;
using Tapzy.Core;
using Tapzy.UI;
using UnityEngine;
using UnityEngine.UI;

namespace Tapzy.Hub
{
    /// <summary>
    /// Full-screen pages over the tabs (GDD v2 screens 3, 4, 6 and 7, plus leaderboard and profile).
    /// Each has its own header with a back button and no tab bar.
    /// </summary>
    public static class HubPages
    {
        const float CardW = 1000f;
        static readonly string[] WeekShort = { "Mon", "Tue", "Wed", "Thu", "Fri", "Sat", "Sun" };
        static readonly string[] WeekNames = { "Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday", "Sunday" };

        static readonly Dictionary<string, BotLevel> levels = new Dictionary<string, BotLevel>();
        static readonly Dictionary<string, int> seatsPicked = new Dictionary<string, int>();
        static readonly Dictionary<string, int> variantPicked = new Dictionary<string, int>();
        static int restoreDay;        // the missed day picked for restoring (0 = the latest)
        static int justRestored;      // pops in once after a restore
        static int leaderboardGame;

        static Color Hex(string h) => Theme.Hex(h);

        static void Title(Transform root, string title, string subtitle = null)
        {
            Ui.Label(root, title, 80, Theme.Text, new Vector2(-110f, subtitle == null ? -100f : -82f), new Vector2(560f, 100f), TextAnchor.MiddleLeft, Ui.Top, true, false);
            if (subtitle != null)
                Kit.Strong(root, subtitle, 34, Theme.TextDim, new Vector2(-110f, -150f), new Vector2(560f, 46f), TextAnchor.MiddleLeft, Ui.Top);
        }

        // ====================================================================================
        // Monthly calendar (screen 3)
        // ====================================================================================

        public static void Calendar(HubController hub, RectTransform root)
        {
            var s = Services.State;
            var c = s.calendar;
            Kit.Back(root, hub.Back);
            Title(root, c.monthName, c.checkIns + " check-ins this month");
            Kit.Pill(root, Icon.Flame, c.streak + "-day streak", new Vector2(330f, -100f), new Vector2(330f, 92f), Ui.Top);

            var content = Ui.Scroll(Ui.Fill(root, "Body", 0f, 200f, 0f, 200f));
            var y = -20f;

            // ----- milestone chests -----
            var chests = Kit.Card(content, new Vector2(0f, y - 150f), new Vector2(CardW, 300f), null, Ui.Top);
            Kit.Bar(chests.transform, new Vector2(0f, 110f), 800f, 24f, c.checkIns / (float)Economy.ChestAt[Economy.ChestAt.Length - 1], Theme.Good);
            for (var i = 0; i < Economy.ChestAt.Length; i++)
            {
                var x = -345f + i * 230f;
                var open = c.ChestOpen(i);
                var ready = c.ChestReady(i);
                var togo = Economy.ChestAt[i] - c.checkIns;
                var colour = open ? Theme.Accent : ready || togo <= 2 ? Theme.Coin : i == 3 ? Hex("B04AE0") : Theme.PanelLight;
                var chest = Kit.Draw(chests.transform, Icon.Chest, new Vector2(x, 20f), 96f, colour);
                if (open) Kit.Draw(chest, Icon.Check, new Vector2(0f, 0f), 54f);
                if (ready)
                {
                    chest.gameObject.AddComponent<Pulse>().amount = 0.08f;
                    var index = i;
                    Kit.Tap(chest, () => Services.Daily.OpenChest(index, r =>
                    {
                        hub.Toast(r.message);
                        if (r.ok) HubFx.CoinBurst(hub.FxLayer, HubFx.ScreenPos(hub.FxLayer), 14, Theme.Diamond);
                    }));
                }
                else if (togo == 1) chest.gameObject.AddComponent<Wiggle>(); // one check-in away
                var label = open ? Economy.ChestAt[i] + " · opened" : ready ? "Open!" : togo <= 7 ? Economy.ChestAt[i] + " · " + togo + " to go" : Economy.ChestAt[i].ToString();
                Kit.Strong(chests.transform, label, 30, ready || (!open && togo <= 7) ? Theme.Coin : Theme.TextDim, new Vector2(x, -58f), new Vector2(230f, 44f), TextAnchor.MiddleCenter);
                Kit.Strong(chests.transform, Economy.ChestDiamonds[i] + (i == 3 ? " + skin" : ""), 32, Theme.Diamond, new Vector2(x, -104f), new Vector2(230f, 44f), TextAnchor.MiddleCenter);
            }
            y -= 330f;

            // ----- month grid -----
            for (var i = 0; i < 7; i++)
                Kit.Strong(content, WeekShort[i], 32, Theme.TextDim, new Vector2(-429f + i * 143f, y - 25f), new Vector2(140f, 50f), TextAnchor.MiddleCenter, Ui.Top);
            y -= 60f;
            if (restoreDay == 0 || !c.IsMissed(restoreDay)) restoreDay = c.latestMissed;
            var rowsCount = (c.firstWeekday + c.daysInMonth + 6) / 7;
            for (var d = 1; d <= c.daysInMonth; d++)
            {
                var slot = c.firstWeekday + d - 1;
                var pos = new Vector2(-429f + slot % 7 * 143f, y - 60f - slot / 7 * 140f);
                var size = new Vector2(128f, 120f);
                Image cell;
                var ink = Theme.TextDim.Alpha(0.6f);
                if (d == c.today && !c.checkedInToday)
                {
                    cell = Kit.OutlinedCard(content, pos, size, Theme.Text, Theme.Coin, 6f, Ui.Top);
                    ink = Theme.Dark;
                    cell.gameObject.AddComponent<Pulse>().amount = 0.05f; // pulses until tapped
                    Kit.Tap(cell.transform, () => CheckIn(hub, cell));
                }
                else if (c.IsChecked(d))
                {
                    cell = Kit.Shape(content, Hex("2E6B4F"), pos, size, 24f, Ui.Top);
                    ink = Theme.Text;
                    if (d == justRestored)
                    {
                        cell.gameObject.AddComponent<PopIn>();
                        justRestored = 0;
                    }
                }
                else if (c.IsMissed(d))
                {
                    var picked = d == restoreDay;
                    cell = Kit.OutlinedCard(content, pos, size, picked ? Theme.Bad : Theme.Bad.Alpha(0.55f), Theme.Dark, picked ? 6f : 4f, Ui.Top);
                    ink = Theme.Bad;
                    // a crack across the cell
                    var crack = Ui.Box(cell.transform, Theme.Bad, new Vector2(22f, -4f), new Vector2(6f, 38f), null, false);
                    crack.rectTransform.localEulerAngles = new Vector3(0f, 0f, -30f);
                    var day = d;
                    Kit.Tap(cell.transform, () =>
                    {
                        restoreDay = day;
                        hub.Redraw();
                    });
                }
                else cell = Kit.Shape(content, Theme.Inset, pos, size, 24f, Ui.Top);
                Ui.Label(cell.transform, d.ToString(), 40, ink, c.IsMissed(d) ? new Vector2(-12f, 0f) : Vector2.zero, size, bold: true, outline: false);
            }
            y -= rowsCount * 140f + 20f;

            // ----- restore a missed day -----
            if (restoreDay > 0)
            {
                var weekday = (c.firstWeekday + restoreDay - 1) % 7;
                var card = Kit.OutlinedCard(content, new Vector2(0f, y - 160f), new Vector2(CardW, 320f), Theme.Bad, null, 6f, Ui.Top);
                Kit.Strong(card.transform, WeekNames[weekday] + ", " + c.monthName.Substring(0, 3) + " " + restoreDay + " was missed", 40, Theme.Text,
                    new Vector2(0f, 110f), new Vector2(920f, 56f));
                var why = restoreDay == c.latestMissed && c.streak > 0 && c.streakIfRestored > c.streak + 1
                    ? "Restore it to turn your " + c.streak + "-day streak back into " + c.streakIfRestored + " days."
                    : "Restore it to count it for this month's chests and your streak.";
                Kit.Label(card.transform, why, 32, Theme.TextDim, new Vector2(0f, 60f), new Vector2(920f, 46f));
                if (c.nextRestoreCost > 0)
                {
                    var cost = c.nextRestoreCost;
                    var day = restoreDay;
                    var btn = Kit.Btn(card.transform, "Restore · " + cost + "     ", Hex("FF8A5B"), new Vector2(-150f, -36f), new Vector2(600f, 120f), () =>
                        Services.Daily.Restore(day, r =>
                        {
                            hub.Toast(r.message);
                            if (r.ok)
                            {
                                justRestored = day;
                                restoreDay = 0;
                                hub.Redraw();
                            }
                        }), null, 42);
                    Kit.Draw(btn.transform, Icon.Flame, new Vector2(130f, 0f), 44f, Theme.Dark);
                    if (s.embers < cost) Kit.Disable(btn);
                    Kit.Strong(card.transform, "You have " + s.embers, 34, Hex("FF8A5B"), new Vector2(330f, -36f), new Vector2(260f, 50f), TextAnchor.MiddleCenter);
                    Kit.Draw(card.transform, Icon.Flame, new Vector2(460f, -36f), 36f);
                    var left = Economy.RestoreCost.Length - c.restoresUsed;
                    Kit.Label(card.transform, left + " restore" + (left == 1 ? "" : "s") + " left this month. Embers come only from missions. A restored day counts for chests, not for coins.",
                        28, Theme.TextDim, new Vector2(0f, -124f), new Vector2(920f, 80f));
                }
                else
                    Kit.Label(card.transform, "No restores left this month. Missed days can be restored 3 times a month.", 32, Theme.TextDim,
                        new Vector2(0f, -50f), new Vector2(920f, 90f));
                y -= 350f;
            }
            Ui.SetContentHeight(content, -y + 20f);

            // ----- check in -----
            if (!c.checkedInToday)
            {
                Button btn = null;
                btn = Kit.Btn(root, "Check in today · +" + c.todayCoins + " coins", Theme.Good, new Vector2(0f, 100f), new Vector2(CardW, 140f),
                    () => CheckIn(hub, btn), Ui.Bottom, 50);
            }
            else
            {
                var done = Kit.Shape(root, Theme.Inset, new Vector2(0f, 100f), new Vector2(CardW, 140f), Theme.ButtonRadius, Ui.Bottom);
                Kit.Draw(done.transform, Icon.Check, new Vector2(-260f, 0f), 56f);
                Ui.Fit(Kit.Strong(done.transform, "Checked in today. See you tomorrow!", 40, Theme.Good, new Vector2(40f, 0f), new Vector2(700f, 60f)), 30);
            }
        }

        static System.Collections.IEnumerator OfferRemindersSoon(HubController hub)
        {
            yield return new WaitForSeconds(1.5f); // let the coin burst and toast play first
            if (hub != null) HubPopups.OfferReminders(hub);
        }

        static void CheckIn(HubController hub, Component from)
        {
            var origin = HubFx.ScreenPos(from);
            Services.Daily.CheckIn(r =>
            {
                if (!r.ok)
                {
                    hub.Toast(r.message);
                    return;
                }
                HubFx.CoinBurst(hub.FxLayer, origin, 18);
                hub.Toast("+" + r.coins + " coins. " + r.state.calendar.streak + "-day streak!");
                hub.StartCoroutine(OfferRemindersSoon(hub));
            });
        }

        // ====================================================================================
        // Daily spin (screen 4)
        // ====================================================================================

        public static void Spin(HubController hub, RectTransform root)
        {
            var sp = Services.State.spin;
            Kit.Back(root, hub.Back);
            Ui.Label(root, "Daily spin", 80, Theme.Text, new Vector2(0f, -100f), new Vector2(600f, 100f), anchor: Ui.Top, bold: true, outline: false);
            var info = Kit.Dot(root, Theme.Panel, new Vector2(460f, -100f), 120f, Ui.Top);
            Kit.Draw(info.transform, Icon.Info, Vector2.zero, 60f);
            Kit.Tap(info.transform, () => HubPopups.Message(hub, "Spin odds", OddsText()));
            Kit.Label(root, "One free spin every day. The wheel pays coins only.", 34, Theme.TextDim, new Vector2(0f, -200f), new Vector2(1000f, 50f), TextAnchor.MiddleCenter, anchor: Ui.Top);

            // the wheel: wedges clockwise from the top, 20 first, the 500 jackpot last
            var centre = new Vector2(0f, -720f);
            Kit.Dot(root, Theme.Coin, centre, 840f, Ui.Top);
            Kit.Dot(root, Theme.Dark, centre, 800f, Ui.Top);
            var wheel = Ui.Node(root, "Wheel", centre, new Vector2(780f, 780f), Ui.Top);
            var n = Economy.SpinCoins.Length;
            for (var i = 0; i < n; i++)
            {
                var jackpot = i == n - 1;
                var wedge = Ui.Box(wheel, jackpot ? Theme.Bad : i % 2 == 0 ? Hex("FFD36B") : Hex("FFF1C9"), Vector2.zero, new Vector2(780f, 780f), null, false);
                wedge.sprite = Kit.Circle;
                wedge.type = Image.Type.Filled;
                wedge.fillMethod = Image.FillMethod.Radial360;
                wedge.fillOrigin = (int)Image.Origin360.Top;
                wedge.fillClockwise = true;
                wedge.fillAmount = 1f / n;
                wedge.rectTransform.localEulerAngles = new Vector3(0f, 0f, -i * 360f / n);
                var a = (i + 0.5f) * Mathf.PI * 2f / n;
                Ui.Label(wheel, Economy.SpinCoins[i].ToString(), 50, jackpot ? Theme.Text : Theme.Dark, new Vector2(Mathf.Sin(a), Mathf.Cos(a)) * 255f,
                    new Vector2(200f, 70f), bold: true, outline: false);
                var p = i * Mathf.PI * 2f / n;
                Kit.Dot(wheel, Theme.Dark, new Vector2(Mathf.Sin(p), Mathf.Cos(p)) * 375f, 22f);
            }
            var hubDisc = Kit.Dot(root, Theme.Coin, centre, 180f, Ui.Top);
            Kit.Dot(hubDisc.transform, Theme.Dark, Vector2.zero, 150f);
            Ui.Label(hubDisc.transform, "SPIN", 44, Theme.Coin, Vector2.zero, new Vector2(160f, 70f), bold: true, outline: false);
            var pointer = Kit.Shape(root, Theme.Bad, centre + new Vector2(0f, 410f), new Vector2(70f, 70f), 6f, Ui.Top);
            pointer.rectTransform.localEulerAngles = new Vector3(0f, 0f, 45f);
            var spinner = wheel.gameObject.AddComponent<SpinWheel>();
            spinner.pointer = pointer.rectTransform;

            // legend
            Kit.Shape(root, Theme.Coin, new Vector2(-150f, -1170f), new Vector2(40f, 40f), 8f, Ui.Top);
            Kit.Strong(root, "Coins", 32, Theme.TextDim, new Vector2(-60f, -1170f), new Vector2(140f, 44f), TextAnchor.MiddleLeft, Ui.Top);
            Kit.Shape(root, Theme.Bad, new Vector2(60f, -1170f), new Vector2(40f, 40f), 8f, Ui.Top);
            Kit.Strong(root, "Jackpot", 32, Theme.TextDim, new Vector2(160f, -1170f), new Vector2(160f, 44f), TextAnchor.MiddleLeft, Ui.Top);

            void Go(bool afterAd)
            {
                hub.Frozen = true;
                Services.Daily.SpinWheel(afterAd, reply =>
                {
                    if (!reply.ok)
                    {
                        hub.Frozen = false;
                        hub.Toast(reply.message);
                        return;
                    }
                    spinner.Spin(reply.wedge, () =>
                    {
                        if (reply.wedge == Economy.SpinCoins.Length - 1)
                        {
                            HubFx.CoinBurst(hub.FxLayer, HubFx.ScreenPos(hubDisc), 40);
                        }
                        else HubFx.CoinBurst(hub.FxLayer, HubFx.ScreenPos(hubDisc), 12);
                        HubPopups.Prize(hub, "+" + reply.coins + " coins", reply.wedge == Economy.SpinCoins.Length - 1 ? "Jackpot!" : "Nice spin!", () =>
                        {
                            hub.Frozen = false;
                            Services.Apply(reply.state);
                        });
                    });
                });
            }

            if (sp.freeReady)
                Kit.Btn(root, "Spin free", Theme.Coin, new Vector2(0f, -1280f), new Vector2(CardW, 140f), () => Go(false), Ui.Top, 52)
                    .gameObject.AddComponent<Pulse>().amount = 0.03f;
            else
            {
                var used = Kit.Shape(root, Theme.Inset, new Vector2(0f, -1280f), new Vector2(CardW, 140f), Theme.ButtonRadius, Ui.Top);
                Kit.Strong(used.transform, "Free spin used today", 44, Theme.TextDim, Vector2.zero, new Vector2(900f, 60f), TextAnchor.MiddleCenter);
            }
            var ad = Kit.OutlinedCard(root, new Vector2(0f, -1430f), new Vector2(CardW, 130f), Theme.Accent, Theme.Panel, 6f, Ui.Top);
            Kit.Draw(ad.transform, Icon.Play, new Vector2(-280f, 0f), 56f);
            Kit.Strong(ad.transform, sp.adReady ? "Watch an ad for 1 more spin" : sp.freeReady ? "1 more spin after an ad" : "Extra spin used today", 40,
                sp.adReady ? Theme.Text : Theme.TextDim, new Vector2(40f, 0f), new Vector2(620f, 60f), TextAnchor.MiddleCenter);
            if (sp.adReady) Kit.Tap(ad.transform, () => Go(true));

            var foot = Kit.Card(root, new Vector2(0f, -1590f), new Vector2(CardW, 150f), null, Ui.Top);
            Kit.Draw(foot.transform, Icon.Coin, new Vector2(-410f, 0f), 90f);
            var last = sp.lastCoins > 0 ? (sp.lastWasToday ? "Today you won " : "Last time you won ") + sp.lastCoins + " coins" : "Spin to win up to 500 coins";
            Kit.Strong(foot.transform, last, 40, Theme.Text, new Vector2(30f, 24f), new Vector2(780f, 56f));
            Kit.Label(foot.transform, "Next free spin resets at midnight", 32, Theme.TextDim, new Vector2(30f, -28f), new Vector2(780f, 46f));
        }

        static string OddsText()
        {
            var t = "The server picks the result before the wheel moves.\n\n";
            for (var i = 0; i < Economy.SpinCoins.Length; i++)
                t += Economy.SpinCoins[i] + " coins: " + Economy.SpinChance[i] + "%\n";
            return t + "\nThe wheel never pays diamonds.";
        }

        // ====================================================================================
        // Game mode select for board games (screen 6)
        // ====================================================================================

        /// <summary>Online needs the server, a game that plays online, and a signed-in account (GDD: guests cannot play online).</summary>
        static void GoOnline(HubController hub, GameDefinition game, Action open)
        {
            if (!game.online) hub.Toast("Online play is coming for " + game.title + ".");
            else if (!Services.Backend.Online) hub.Toast("Online play needs the Tapzy server.");
            else if (Services.Auth.IsGuest) HubPopups.SignIn(hub, "Sign in to play online. Your opponent sees your name, never your number or email.", open);
            else open();
        }

        public static void Mode(HubController hub, RectTransform root, GameDefinition game)
        {
            if (game == null)
            {
                hub.Back();
                return;
            }
            var s = Services.State;
            var d = s.Game(game.id);
            Kit.Back(root, hub.Back);
            Kit.Pill(root, Icon.Diamond, (d?.Left ?? 0) + " of " + (d?.limit ?? 0) + " diamonds left today", new Vector2(195f, -100f), new Vector2(620f, 92f), Ui.Top);

            var content = Ui.Scroll(Ui.Fill(root, "Body", 0f, 190f, 0f, 0f));
            var y = -10f;
            var banner = Kit.Shape(content, game.tileColour.Shade(0.9f), new Vector2(0f, y - 230f), new Vector2(CardW, 460f), Theme.CardRadius, Ui.Top);
            HubScreens.GameIcon(banner.transform, game, Vector2.zero, 380f);
            y -= 490f;
            Ui.Label(content, game.title, 76, Theme.Text, new Vector2(-150f, y - 50f), new Vector2(700f, 100f), TextAnchor.MiddleLeft, Ui.Top, true, false);
            y -= 120f;

            // table: how many players and which rules, shared by vs Bot and Pass and Play
            var maxSeats = game.maxBots + 1;
            if (!seatsPicked.TryGetValue(game.id, out var seats)) seats = maxSeats;
            seats = Mathf.Clamp(seats, game.minPlayers, maxSeats);
            if (!variantPicked.TryGetValue(game.id, out var variant)) variant = 0;
            var variants = game.variants ?? new string[0];
            variant = variants.Length > 0 ? Mathf.Clamp(variant, 0, variants.Length - 1) : 0;
            if (maxSeats > game.minPlayers)
            {
                var options = new List<string>();
                for (var n = game.minPlayers; n <= maxSeats; n++) options.Add(n + " players");
                y = ChipRow(hub, content, y, options.ToArray(), seats - game.minPlayers, i => seatsPicked[game.id] = game.minPlayers + i);
            }
            if (variants.Length > 1)
                y = ChipRow(hub, content, y, variants, variant, i => variantPicked[game.id] = i);

            // vs bot
            if (!levels.TryGetValue(game.id, out var level)) level = BotLevel.Medium;
            var botH = game.botLevels ? 330f : 200f;
            var bot = Kit.Card(content, new Vector2(0f, y - botH * 0.5f), new Vector2(CardW, botH), null, Ui.Top);
            var top = botH * 0.5f - 80f;
            Kit.Strong(bot.transform, game.botLevels ? "Play vs Bot" : "Play vs Bots", 46, Theme.Text, new Vector2(-150f, top + 14f), new Vector2(660f, 60f));
            Kit.Label(bot.transform, game.botLevels
                    ? "Win on Medium: " + Plural(game.winMedium) + ". Hard: " + game.winHard
                    : "Win: " + Plural(game.winMedium), 32, Theme.TextDim, new Vector2(-150f, top - 40f), new Vector2(660f, 46f));
            Kit.Btn(bot.transform, "Play", Theme.Coin, new Vector2(345f, top - 10f), new Vector2(240f, 120f),
                () => hub.StartGame(game, RoundMode.VsBot(game.botLevels ? level : BotLevel.Medium, seats - 1, variant)), null, 46);
            if (game.botLevels)
            {
                var names = new[] { "Easy", "Medium", "Hard" };
                for (var i = 0; i < 3; i++)
                {
                    var l = (BotLevel)i;
                    var pos = new Vector2(-315f + i * 315f, -botH * 0.5f + 80f);
                    var chip = l == level
                        ? Kit.OutlinedCard(bot.transform, pos, new Vector2(290f, 100f), Theme.Coin, Theme.PanelLight, 6f)
                        : Kit.OutlinedCard(bot.transform, pos, new Vector2(290f, 100f), Theme.PanelLight, Theme.Panel, 5f);
                    Ui.Label(chip.transform, names[i], 38, l == level ? Theme.Text : Theme.TextDim, Vector2.zero, new Vector2(290f, 100f), bold: true, outline: false);
                    Kit.Tap(chip.transform, () =>
                    {
                        levels[game.id] = l;
                        hub.Redraw();
                    });
                }
            }
            y -= botH + 30f;

            // the other modes
            ModeCard(content, Icon.Globe, "Quick Match", game.online ? "Online 1v1: " + Plural(game.winOnline) : "Coming soon", new Vector2(-255f, y - 120f),
                () => GoOnline(hub, game, () => HubPopups.Searching(hub, game)));
            ModeCard(content, Icon.Lock, "Private Room", game.online ? "Invite with a code" : "Coming soon", new Vector2(255f, y - 120f),
                () => GoOnline(hub, game, () => HubPopups.Room(hub, game)));
            y -= 270f;
            ModeCard(content, Icon.Phone, "Pass and Play", game.passAndPlay ? "1 phone, coins only" : "Coming soon", new Vector2(-255f, y - 120f), () =>
            {
                if (game.passAndPlay) hub.StartGame(game, RoundMode.SamePhone(seats, variant));
                else hub.Toast("Pass and Play is coming for " + game.title + ".");
            });
            var rank = ModeCard(content, Icon.Trophy, "Leaderboard", "This week's ranks", new Vector2(255f, y - 120f), () => hub.Open(HubController.Page.Leaderboard, game));
            Services.Backend.GetLeaderboard(game.id, board =>
            {
                if (rank != null && board.player != null) rank.text = "You are #" + board.player.rank + " this week";
            });
            y -= 270f;
            Kit.Label(content, "No entry fee. Every match pays coins; only a bot or online win pays diamonds. Pass and Play pays coins only.",
                30, Theme.TextDim, new Vector2(0f, y - 50f), new Vector2(CardW, 100f), TextAnchor.MiddleCenter, anchor: Ui.Top);
            y -= 120f;
            Ui.SetContentHeight(content, -y + 20f);
        }

        /// <summary>A row of chips with one picked, on its own card. Returns the y below it.</summary>
        static float ChipRow(HubController hub, Transform content, float y, string[] options, int picked, System.Action<int> pick)
        {
            const float h = 140f;
            var card = Kit.Card(content, new Vector2(0f, y - h * 0.5f), new Vector2(CardW, h), null, Ui.Top);
            var w = (CardW - 40f) / options.Length - 20f;
            for (var i = 0; i < options.Length; i++)
            {
                var index = i;
                var pos = new Vector2(-CardW * 0.5f + 30f + (w + 20f) * (i + 0.5f), 0f);
                var on = i == picked;
                var chip = on
                    ? Kit.OutlinedCard(card.transform, pos, new Vector2(w, 100f), Theme.Coin, Theme.PanelLight, 6f)
                    : Kit.OutlinedCard(card.transform, pos, new Vector2(w, 100f), Theme.PanelLight, Theme.Panel, 5f);
                Ui.Label(chip.transform, options[i], 36, on ? Theme.Text : Theme.TextDim, Vector2.zero, new Vector2(w, 100f), bold: true, outline: false);
                Kit.Tap(chip.transform, () =>
                {
                    pick(index);
                    hub.Redraw();
                });
            }
            return y - h - 30f;
        }

        static Text ModeCard(Transform parent, Icon icon, string title, string sub, Vector2 pos, System.Action onClick)
        {
            var card = Kit.Card(parent, pos, new Vector2(490f, 240f), null, Ui.Top);
            Kit.Draw(card.transform, icon, new Vector2(-180f, 60f), 64f);
            Kit.Strong(card.transform, title, 42, Theme.Text, new Vector2(10f, -14f), new Vector2(430f, 56f));
            var t = Kit.Label(card.transform, sub, 32, Theme.TextDim, new Vector2(10f, -66f), new Vector2(430f, 46f));
            Kit.Tap(card.transform, onClick);
            return t;
        }

        static string Plural(int diamonds) => diamonds == 1 ? "1 diamond" : diamonds + " diamonds";

        // ====================================================================================
        // Game result (screen 7)
        // ====================================================================================

        public static void Result(HubController hub, RectTransform root, RoundReply reply, GameDefinition game)
        {
            if (reply == null)
            {
                hub.Back();
                return;
            }
            var s = Services.State;
            var title = game != null ? game.title : "Result";
            Kit.Strong(root, title.ToUpperInvariant(), 40, Theme.TextDim, new Vector2(0f, -90f), new Vector2(900f, 60f), TextAnchor.MiddleCenter, Ui.Top);

            var content = Ui.Scroll(Ui.Fill(root, "Body", 0f, 130f, 0f, 200f));
            var y = 0f;
            var board = game != null && game.IsBoard;
            if (board)
            {
                // board games are won or lost: the headline is the outcome, not a points total
                // on one phone the result belongs to everyone at the table, so it names no winner here
                var together = Services.SceneLoader.LastMode.play == GameMode.PassAndPlay;
                var outcome = !reply.accepted || together ? "Match over" : reply.won ? "You won!" : "You lost";
                var headline = Kit.Strong(content, outcome, 120, reply.won && reply.accepted ? Theme.Coin : Theme.Text, new Vector2(0f, y - 110f),
                    new Vector2(1000f, 180f), TextAnchor.MiddleCenter, Ui.Top);
                headline.gameObject.AddComponent<PopIn>();
                if (reply.won && reply.accepted) Sfx.Play(Cue.Win, 0.9f);
                y -= 250f;
            }
            else if (reply.newBest)
            {
                var pill = Kit.Shape(content, Theme.Flame, new Vector2(0f, y - 40f), new Vector2(260f, 80f), 999f, Ui.Top);
                Kit.Strong(pill.transform, "New best!", 36, Theme.Text, Vector2.zero, new Vector2(260f, 80f), TextAnchor.MiddleCenter);
                pill.gameObject.AddComponent<PopIn>();
                Sfx.Play(Cue.Best, 0.8f);
            }
            if (!board)
            {
                y -= 90f;
                var score = Ui.Label(content, reply.score.ToString("N0"), 200, Theme.Text, new Vector2(0f, y - 110f), new Vector2(1000f, 220f), anchor: Ui.Top, bold: true, outline: false);
                if (reply.score > 0) CountUp.Run(score, 0, reply.score, 0.8f, ticks: true);
                y -= 220f;
                Kit.Strong(content, reply.newBest && reply.previousBest > 0 ? "Previous best " + reply.previousBest.ToString("N0") : "Best " + reply.personalBest.ToString("N0"),
                    36, Theme.TextDim, new Vector2(0f, y - 30f), new Vector2(900f, 50f), TextAnchor.MiddleCenter, Ui.Top);
                y -= 80f;
            }

            if (!reply.accepted)
            {
                var bad = Kit.OutlinedCard(content, new Vector2(0f, y - 90f), new Vector2(CardW, 180f), Theme.Bad, null, 6f, Ui.Top);
                Kit.Strong(bad.transform, reply.rejectReason, 38, Theme.Bad, Vector2.zero, new Vector2(900f, 140f), TextAnchor.MiddleCenter);
                y -= 210f;
            }
            else
            {
                // rewards: diamonds line, coins, this game's diamonds today, all diamonds today
                var card = Kit.Card(content, new Vector2(0f, y - 230f), new Vector2(CardW, 460f), null, Ui.Top);
                var won = reply.diamondsEarned > 0;
                Kit.Strong(card.transform, won ? (game != null && game.IsBoard ? "Match won" : "Target reached") : reply.won ? "Win" : "Round over", 44, Theme.Text,
                    new Vector2(-150f, 172f), new Vector2(660f, 60f));
                Ui.Fit(Kit.Label(card.transform, reply.diamondNote, 32, Theme.TextDim, new Vector2(-150f, 124f), new Vector2(660f, 46f)), 20);
                if (won)
                {
                    Kit.Draw(card.transform, Icon.Diamond, new Vector2(300f, 150f), 66f);
                    var gems = Kit.Strong(card.transform, "+" + reply.diamondsEarned, 60, Theme.Diamond, new Vector2(425f, 150f), new Vector2(130f, 80f), TextAnchor.MiddleCenter);
                    gems.gameObject.AddComponent<PopIn>();
                }
                Kit.Strong(card.transform, "Coins earned", 38, Theme.TextDim, new Vector2(-150f, 52f), new Vector2(660f, 56f));
                var coins = Kit.Strong(card.transform, "+" + reply.coinsEarned, 40, Theme.Coin, new Vector2(390f, 52f), new Vector2(180f, 56f), TextAnchor.MiddleRight);
                if (reply.coinsEarned > 0)
                {
                    CountUp.Run(coins, 0, reply.coinsEarned, 0.6f, "+", ticks: true);
                    Sfx.Coin();
                }
                Kit.Strong(card.transform, (game != null ? game.title : "Game") + " diamonds today", 34, Theme.TextDim, new Vector2(-150f, -16f), new Vector2(660f, 50f));
                Kit.Strong(card.transform, reply.gameDiamondsToday + " / " + reply.gameDiamondLimit, 34, Theme.TextDim, new Vector2(390f, -16f), new Vector2(180f, 50f), TextAnchor.MiddleRight);
                Kit.Bar(card.transform, new Vector2(0f, -62f), 900f, 22f, (float)reply.gameDiamondsToday / Mathf.Max(1, reply.gameDiamondLimit), Theme.Diamond);
                Kit.Strong(card.transform, "Diamonds today", 34, Theme.TextDim, new Vector2(-150f, -120f), new Vector2(660f, 50f));
                Kit.Strong(card.transform, reply.diamondsToday + " / " + reply.diamondsDailyMax, 34, Theme.TextDim, new Vector2(390f, -120f), new Vector2(180f, 50f), TextAnchor.MiddleRight);
                Kit.Bar(card.transform, new Vector2(0f, -166f), 900f, 22f, (float)reply.diamondsToday / Mathf.Max(1, reply.diamondsDailyMax), Theme.Diamond);
                y -= 490f;

                // the rewarded ad: double this round's coins, once
                if (reply.doubleCoins > 0)
                {
                    Button twice = null;
                    twice = Kit.Btn(content, "Watch ad: double coins  +" + reply.doubleCoins, Theme.Good, new Vector2(0f, y - 60f), new Vector2(CardW, 120f), () =>
                    {
                        twice.interactable = false;
                        Services.Wallet.DoubleLastRound(r =>
                        {
                            hub.Toast(r.message);
                            if (r.ok) reply.doubleCoins = 0;
                        });
                    }, Ui.Top, 42);
                    y -= 150f;
                }

                foreach (var m in reply.missionsDone)
                {
                    var row = Kit.Shape(content, Theme.Inset, new Vector2(0f, y - 60f), new Vector2(CardW, 120f), Theme.CardRadius, Ui.Top);
                    Kit.Draw(row.transform, Icon.Check, new Vector2(-440f, 0f), 50f);
                    Kit.Strong(row.transform, "Mission done: " + m + " · claim it in Missions", 32, Theme.Text, new Vector2(30f, 0f), new Vector2(860f, 100f));
                    Kit.Tap(row.transform, () => hub.Show(HubController.Tab.Missions));
                    y -= 140f;
                }
            }

            // next useful game: one that still pays diamonds today
            var next = NextGame(game);
            if (next != null)
            {
                var limitHit = game != null && s.DiamondsLeft(game.id) == 0;
                var card = Kit.OutlinedCard(content, new Vector2(0f, y - 110f), new Vector2(CardW, 220f), Theme.Accent, null, 6f, Ui.Top);
                HubScreens.GameIcon(card.transform, next, new Vector2(-395f, 0f), 130f);
                Kit.Label(card.transform, limitHit ? game.title + " limit reached" : "Try another game", 32, Theme.TextDim, new Vector2(10f, 40f), new Vector2(640f, 46f));
                Kit.Strong(card.transform, next.title + " still pays " + Plural(s.DiamondsLeft(next.id)) + " today", 38, Theme.Text, new Vector2(10f, -18f), new Vector2(640f, 100f));
                Kit.Draw(card.transform, Icon.Back, new Vector2(430f, 0f), 50f, Theme.Text).localEulerAngles = new Vector3(0f, 0f, 180f);
                Kit.Tap(card.transform, () => hub.PlayGame(next));
                y -= 250f;
            }
            Ui.SetContentHeight(content, -y + 20f);

            // home and play again
            var home = Kit.Shape(root, Theme.Panel, new Vector2(-420f, 100f), new Vector2(160f, 140f), Theme.CardRadius, Ui.Bottom);
            Kit.Draw(home.transform, Icon.Home, Vector2.zero, 64f, Theme.Text);
            Kit.Tap(home.transform, () => hub.Show(HubController.Tab.Home));
            Kit.Btn(root, "Play again", Theme.Coin, new Vector2(90f, 100f), new Vector2(820f, 140f), () =>
            {
                if (game == null) hub.Back();
                else if (game.IsBoard) hub.StartGame(game, Services.SceneLoader.LastMode);
                else hub.StartGame(game, RoundMode.Solo);
            }, Ui.Bottom, 52);
        }

        /// <summary>The game that still pays the most diamonds today, other than the one just played.</summary>
        static GameDefinition NextGame(GameDefinition current)
        {
            GameDefinition best = null;
            var bestLeft = 0;
            foreach (var g in Services.Games)
            {
                if (g == current) continue;
                var left = Services.State.DiamondsLeft(g.id);
                if (left > bestLeft)
                {
                    best = g;
                    bestLeft = left;
                }
            }
            return best;
        }

        // ====================================================================================
        // Leaderboard: weekly ranks per game
        // ====================================================================================

        public static void Leaderboard(HubController hub, RectTransform root, GameDefinition game)
        {
            var games = Services.Games;
            if (games.Count == 0) return;
            if (game != null) leaderboardGame = Mathf.Max(0, games.IndexOf(game));
            leaderboardGame = (leaderboardGame % games.Count + games.Count) % games.Count;
            var g = games[leaderboardGame];
            Kit.Back(root, hub.Back);
            Title(root, "Leaderboard", "This week · top " + Economy.LeaderboardWinners + " win " + Economy.LeaderboardReward.ToString("N0") + " coins");

            // game switcher
            Kit.Btn(root, "<", Theme.Panel, new Vector2(-440f, -260f), new Vector2(110f, 100f), () =>
            {
                leaderboardGame--;
                hub.Back();
                hub.Open(HubController.Page.Leaderboard, Services.Games[(leaderboardGame % games.Count + games.Count) % games.Count]);
            }, Ui.Top, 44);
            Kit.Btn(root, ">", Theme.Panel, new Vector2(440f, -260f), new Vector2(110f, 100f), () =>
            {
                leaderboardGame++;
                hub.Back();
                hub.Open(HubController.Page.Leaderboard, Services.Games[leaderboardGame % games.Count]);
            }, Ui.Top, 44);
            Ui.Label(root, g.title, 52, Theme.Text, new Vector2(0f, -255f), new Vector2(700f, 80f), anchor: Ui.Top, bold: true, outline: false);

            var list = Ui.Scroll(Ui.Fill(root, "List", 0f, 330f, 0f, 250f));
            var pinned = Ui.Node(root, "Pinned", new Vector2(0f, 100f), new Vector2(CardW, 130f), Ui.Bottom);
            Services.Backend.GetLeaderboard(g.id, board =>
            {
                if (list == null) return; // rebuilt before the reply arrived
                var y = -10f;
                // podium: 2nd, 1st, 3rd
                var order = new[] { 1, 0, 2 };
                var heights = new[] { 200f, 260f, 160f };
                for (var i = 0; i < 3 && i < board.top.Count; i++)
                {
                    var e = board.top[order[i]];
                    var x = (i - 1) * 330f;
                    var h = heights[i];
                    var colour = order[i] == 0 ? Theme.Coin : order[i] == 1 ? Hex("C9D1D9") : Hex("D68A4C");
                    var avatar = Kit.Dot(list, colour, new Vector2(x, y - 300f + h - 20f), 110f, Ui.Top);
                    Ui.Label(avatar.transform, e.name.Substring(0, 1), 50, Theme.Dark, Vector2.zero, new Vector2(110f, 110f), bold: true, outline: false);
                    var block = Kit.Shape(list, e.isPlayer ? Theme.Accent : Theme.Panel, new Vector2(x, y - 360f + h * 0.5f - 40f), new Vector2(300f, h), 24f, Ui.Top);
                    Kit.Strong(block.transform, "#" + e.rank, 44, colour, new Vector2(0f, h * 0.5f - 40f), new Vector2(280f, 60f), TextAnchor.MiddleCenter);
                    Kit.Strong(block.transform, e.name, 32, Theme.Text, new Vector2(0f, h * 0.5f - 90f), new Vector2(280f, 46f), TextAnchor.MiddleCenter);
                    Kit.Strong(block.transform, e.score.ToString("N0"), 32, Theme.TextDim, new Vector2(0f, h * 0.5f - 130f), new Vector2(280f, 46f), TextAnchor.MiddleCenter);
                }
                y -= 420f;
                for (var i = 3; i < board.top.Count; i++)
                {
                    var e = board.top[i];
                    var row = Kit.Card(list, new Vector2(0f, y - 50f), new Vector2(CardW, 96f), e.isPlayer ? Theme.Accent : (Color?)null, Ui.Top);
                    Kit.Strong(row.transform, e.rank.ToString(), 40, e.rank <= Economy.LeaderboardWinners ? Theme.Coin : Theme.TextDim, new Vector2(-420f, 0f), new Vector2(110f, 60f), TextAnchor.MiddleCenter);
                    Kit.Strong(row.transform, e.isPlayer ? e.name + " (you)" : e.name, 38, Theme.Text, new Vector2(-60f, 0f), new Vector2(560f, 60f));
                    Kit.Strong(row.transform, e.score.ToString("N0"), 38, Theme.Text, new Vector2(360f, 0f), new Vector2(250f, 60f), TextAnchor.MiddleRight);
                    y -= 110f;
                }
                Ui.SetContentHeight(list, -y + 20f);

                // own rank, pinned at the bottom
                var me = Kit.Card(pinned, Vector2.zero, new Vector2(CardW, 130f), Theme.Accent);
                if (board.player != null)
                {
                    Kit.Strong(me.transform, "#" + board.player.rank, 46, Theme.Coin, new Vector2(-400f, 0f), new Vector2(160f, 70f), TextAnchor.MiddleCenter);
                    Kit.Strong(me.transform, "You", 42, Theme.Text, new Vector2(-60f, 0f), new Vector2(500f, 60f));
                    Kit.Strong(me.transform, board.player.score.ToString("N0"), 42, Theme.Text, new Vector2(360f, 0f), new Vector2(250f, 60f), TextAnchor.MiddleRight);
                }
                else Kit.Strong(me.transform, "Play a round this week to get on the board.", 36, Theme.Text, Vector2.zero, new Vector2(920f, 60f), TextAnchor.MiddleCenter);
                if (!Services.Backend.Online)
                    Kit.Label(pinned, "Practice board. Real players and prizes arrive when Tapzy goes online.", 28, Theme.TextDim, new Vector2(0f, 98f), new Vector2(CardW, 40f), TextAnchor.MiddleCenter);
            });
        }

        // ====================================================================================
        // Profile and settings
        // ====================================================================================

        public static void Profile(HubController hub, RectTransform root)
        {
            var s = Services.State;
            Kit.Back(root, hub.Back);
            Title(root, "Profile");
            var content = Ui.Scroll(Ui.Fill(root, "Body", 0f, 190f, 0f, 0f));
            var y = -10f;

            var avatar = Kit.Dot(content, Theme.Coin, new Vector2(-400f, y - 90f), 180f, Ui.Top);
            Kit.Dot(avatar.transform, Theme.Accent, Vector2.zero, 154f);
            Ui.Label(avatar.transform, string.IsNullOrEmpty(s.displayName) ? "P" : s.displayName.Substring(0, 1).ToUpperInvariant(), 80, Theme.Text, Vector2.zero, new Vector2(154f, 154f), bold: true, outline: false);
            Ui.Input(content, s.displayName, "Your name", new Vector2(110f, y - 60f), new Vector2(760f, 110f), value =>
            {
                if (value == Services.State.displayName) return;
                Services.Backend.SetDisplayName(value, reply =>
                {
                    hub.Toast(reply.message);
                    Services.Apply(reply.state);
                });
            }, Ui.Top);
            string account;
            if (!s.isGuest)
                account = (s.linkedGoogle ? "Signed in with Google" : "Signed in with your phone") + (string.IsNullOrEmpty(s.accountLabel) ? "" : ": " + s.accountLabel);
            else if (Services.Backend.Online) account = "Guest. Sign in to keep your progress and redeem.";
            else account = "Guest. Sign-in arrives when Tapzy goes online.";
            Kit.Label(content, account, 30, Theme.TextDim, new Vector2(110f, y - 150f), new Vector2(760f, 50f), anchor: Ui.Top);
            y -= 210f;
            if (s.isGuest && Services.Backend.Online)
            {
                Kit.Btn(content, "Sign in with Google or phone", Theme.Accent, new Vector2(0f, y - 60f), new Vector2(CardW, 120f),
                    () => HubPopups.SignIn(hub, "Keep your coins, diamonds and scores safe, on any phone."), Ui.Top, 42);
                y -= 150f;
            }

            // stats per game
            Ui.Label(content, "Best scores", 44, Theme.Text, new Vector2(-250f, y - 30f), new Vector2(500f, 60f), TextAnchor.MiddleLeft, Ui.Top, true, false);
            y -= 80f;
            var games = Services.Games;
            for (var i = 0; i < games.Count; i++)
            {
                var g = games[i];
                var pos = new Vector2(i % 2 == 0 ? -255f : 255f, y - 60f - (i / 2) * 135f);
                var card = Kit.Card(content, pos, new Vector2(490f, 120f), null, Ui.Top);
                HubScreens.GameIcon(card.transform, g, new Vector2(-185f, 0f), 84f);
                Kit.Strong(card.transform, g.title.Replace("Tapzy ", ""), 32, Theme.Text, new Vector2(40f, 20f), new Vector2(330f, 44f));
                var best = s.BestFor(g.id);
                Kit.Label(card.transform, best > 0 ? "Best " + best.ToString("N0") : "Not played yet", 28, Theme.TextDim, new Vector2(40f, -24f), new Vector2(330f, 40f));
            }
            y -= Mathf.CeilToInt(games.Count / 2f) * 135f + 20f;

            Ui.Label(content, "Settings", 44, Theme.Text, new Vector2(-250f, y - 30f), new Vector2(500f, 60f), TextAnchor.MiddleLeft, Ui.Top, true, false);
            y -= 80f;
            void Row(string label, Color colour, System.Action onClick)
            {
                Kit.Btn(content, label, colour, new Vector2(0f, y - 60f), new Vector2(CardW, 120f), onClick, Ui.Top, 42);
                y -= 140f;
            }
            Row(Services.SoundOn ? "Sound: On" : "Sound: Off", Theme.Panel, () =>
            {
                Services.SoundOn = !Services.SoundOn;
                hub.Redraw();
            });
            Row(Music.Enabled ? "Music: On" : "Music: Off", Theme.Panel, () =>
            {
                Music.Enabled = !Music.Enabled;
                hub.Redraw();
            });
            Row(Reminders.On ? "Notifications: On" : "Notifications: Off", Theme.Panel, () => Reminders.Toggle(message =>
            {
                hub.Toast(message);
                hub.Redraw();
            }));
            Row("Rules", Theme.Panel, () => HubPopups.Message(hub, "Rules", HubPopups.RulesText));
            Row("Privacy policy", Theme.Panel, () => HubPopups.Message(hub, "Privacy", HubPopups.PrivacyText));
            Row("Delete my data", Theme.Bad, () => HubPopups.Confirm(hub, "Delete everything?",
                "Your coins, diamonds, Embers, streak, skins and scores will be erased. This cannot be undone.", "Delete",
                () => Services.Backend.DeleteMyData(reply =>
                {
                    Services.Apply(reply.state);
                    hub.Toast(reply.message);
                })));
            Ui.SetContentHeight(content, -y + 20f);
        }
    }
}
