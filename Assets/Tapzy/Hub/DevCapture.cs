using System;
using System.Collections;
using System.IO;
using System.Reflection;
using Tapzy.Contract;
using Tapzy.Core;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Tapzy.Hub
{
    /// <summary>
    /// Developer tool, inactive in normal play. Launching the app with
    ///   -tapzyShots "C:\some\folder"
    /// saves a screenshot of every hub tab and of every game's first screen, then quits.
    /// Add  -tapzyOnly pool  to capture just that game, or  -tapzyOnly hub  for just the hub's tabs and pages,
    /// or  -tapzyOnly rw  for just the reward screens,  -tapzyOnly pages  for the shop, gift cards, ranks and profile of a
    /// busy player,  -tapzyOnly skins  for every game wearing the month's set, and  -tapzyOnly ingame  for the VS intro, the
    /// start, pause and revive screens and the teaching hand.
    /// -tapzyOnly rewards  really checks in and spins, to watch the rewards arrive: it changes the save, so back it up first.
    /// Used to review the look of the whole app without clicking through it.
    /// </summary>
    public static class DevCapture
    {
        static bool started;
        static string only; // a game id: skip everything else

        /// <summary>
        /// A capture must run without the keyboard focus, from the first frame on: Windows does not give a new window
        /// the focus while someone is typing elsewhere, and the app would pause until it is clicked.
        /// </summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSplashScreen)]
        static void KeepRunningUnfocused()
        {
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-tapzyShots") >= 0) Application.runInBackground = true;
        }

        public static void TryStart(HubController hub)
        {
            if (started) return;
            var args = Environment.GetCommandLineArgs();
            var index = Array.IndexOf(args, "-tapzyShots");
            if (index < 0 || index + 1 >= args.Length) return;
            started = true;
            var o = Array.IndexOf(args, "-tapzyOnly");
            if (o >= 0 && o + 1 < args.Length) only = args[o + 1];
            Directory.CreateDirectory(args[index + 1]);
            Services.Runner.StartCoroutine(Run(args[index + 1]));
        }

        static IEnumerator Run(string folder)
        {
            var hub = UnityEngine.Object.FindFirstObjectByType<HubController>();
            if (only == "rewards")
            {
                yield return RewardsLive(folder, hub);
                Application.Quit();
                yield break;
            }
            if (only == "ingame")
            {
                yield return SharedScreens(folder);
                Application.Quit();
                yield break;
            }
            if (only == "skins")
            {
                yield return SkinsInPlay(folder);
                Application.Quit();
                yield break;
            }
            yield return Shot(folder, "hub_0_first_screen");
            foreach (var tab in new[] { HubController.Tab.Home, HubController.Tab.Games, HubController.Tab.Missions, HubController.Tab.Shop, HubController.Tab.Redeem })
            {
                hub.ClosePopups();
                hub.Show(tab);
                yield return Shot(folder, "hub_" + ((int)tab + 1) + "_" + tab.ToString().ToLowerInvariant());
            }

            yield return Busy(folder, hub);
            yield return Rewards(folder, hub);
            yield return BusyPages(folder, hub);

            // the pages, over the Home tab
            var board = Services.Games.Find(g => g.IsBoard);
            var solo = Services.Games.Find(g => !g.IsBoard);
            hub.Show(HubController.Tab.Home);
            hub.Open(HubController.Page.Calendar);
            yield return Shot(folder, "page_calendar");
            hub.Show(HubController.Tab.Home);
            hub.Open(HubController.Page.Spin);
            yield return Shot(folder, "page_spin");
            hub.Show(HubController.Tab.Home);
            hub.Open(HubController.Page.Mode, board);
            yield return Shot(folder, "page_mode");
            var multi = Services.Games.Find(g => g.IsBoard && g.variants != null && g.variants.Length > 1);
            if (multi != null)
            {
                hub.Show(HubController.Tab.Home);
                hub.Open(HubController.Page.Mode, multi);
                yield return Shot(folder, "page_mode_" + multi.id);
            }
            hub.Show(HubController.Tab.Home);
            hub.Open(HubController.Page.Leaderboard, board);
            yield return Shot(folder, "page_leaderboard");
            hub.Show(HubController.Tab.Home);
            hub.Open(HubController.Page.Profile);
            yield return Shot(folder, "page_profile");
            hub.Show(HubController.Tab.Home);
            // a sample reply (not from the backend) laid out like the design's result screen
            hub.Open(HubController.Page.Result, solo, new RoundReply
            {
                accepted = true, gameId = solo.id, score = 3480, previousBest = 2915, personalBest = 3480, newBest = true, won = true,
                coinsEarned = 40, diamondsEarned = 1, diamondNote = "1,500 points: 1 diamond", gameDiamondsToday = 5, gameDiamondLimit = 5,
                diamondsToday = 17, diamondsDailyMax = 50, doubleCoins = 40, missionsDone = { "Score 2,000 in " + solo.title }
            });
            yield return Shot(folder, "page_result_sample");
            hub.Show(HubController.Tab.Home);

            foreach (var game in Services.Games)
            {
                if (only != null && game.id != only) continue;
                Services.SceneLoader.StartGame(game);
                while (SceneManager.GetActiveScene().name != game.sceneName) yield return null;
                yield return Shot(folder, "game_" + game.id);

                // then a few seconds of real play: board games on one phone, with a short turn clock so turns play themselves
                if (game.IsBoard && game.passAndPlay)
                {
                    Round.Abandon();
                    while (SceneManager.GetActiveScene().name != Services.HubScene) yield return null;
                    yield return new WaitForSecondsRealtime(0.3f);
                    Services.SceneLoader.StartGame(game, RoundMode.SamePhone(game.maxBots + 1));
                    while (SceneManager.GetActiveScene().name != game.sceneName) yield return null;
                    yield return null;
                }
                StartPlaying(0.6f);
                Time.timeScale = 2f;
                yield return new WaitForSecondsRealtime(4f);
                Time.timeScale = 1f;
                if (game != solo) TryCall(RunningGame(), "DevShowcase");
                yield return Shot(folder, "game_" + game.id + "_play");
                if (TryCall(RunningGame(), "DevFinish"))
                {
                    // a game's own ending, caught at a few moments (Bubble Pop: perfect clear, bonus launch, level card)
                    yield return new WaitForSecondsRealtime(0.2f);
                    yield return Shot(folder, "game_" + game.id + "_end1");
                    yield return new WaitForSecondsRealtime(0.4f);
                    yield return Shot(folder, "game_" + game.id + "_end2");
                    yield return new WaitForSecondsRealtime(1.5f);
                    yield return Shot(folder, "game_" + game.id + "_end3");
                }
                if (game == solo)
                {
                    // the shared feedback set (banners, praise, toast, confetti, revive), shown once
                    var g = RunningGame();
                    Call(g, "DevShowcase");
                    Call(g, "Banner", "COMBO 6", Kind(g, "Combo"), null, 200f, 0.5f, false);
                    Call(g, "Praise", 2, new Vector2(0f, -250f));
                    yield return Shot(folder, "fx_1_combo");
                    Call(g, "Banner", "PERFECT CLEAR!", Kind(g, "Gold"), null, 200f, 0.5f, false);
                    yield return Shot(folder, "fx_2_gold");
                    Call(g, "Banner", "Foul", Kind(g, "Foul"), "Potting the striker is a foul", 200f, 0.5f, false);
                    yield return Shot(folder, "fx_3_foul");
                    Call(g, "Banner", "You are Stripes!", Kind(g, "Info"), null, 200f, 0.5f, false);
                    Call(g, "Toast", "It's your turn", -760f, 2f);
                    yield return Shot(folder, "fx_4_info");
                    Call(g, "Banner", "YOU WIN!", Kind(g, "Win"), null, 200f, 0.5f, false);
                    Call(g, "Confetti", 70);
                    yield return Shot(folder, "fx_5_win");
                    yield return new WaitForSecondsRealtime(1.2f);
                    Call(g, "ShowContinue");
                    yield return Shot(folder, "fx_6_revive");
                }
                Round.Abandon();
                while (SceneManager.GetActiveScene().name != Services.HubScene) yield return null;
                yield return new WaitForSecondsRealtime(0.3f);

                // and against an Easy bot, caught twice: the bot is often lining up its shot or move
                if (game.IsBoard && game.botLevels)
                {
                    Services.SceneLoader.StartGame(game, RoundMode.VsBot(BotLevel.Easy));
                    while (SceneManager.GetActiveScene().name != game.sceneName) yield return null;
                    yield return null;
                    StartPlaying(0.6f);
                    for (var i = 1; i <= 2; i++)
                    {
                        yield return new WaitForSecondsRealtime(i == 1 ? 2.2f : 1.1f);
                        yield return Shot(folder, "game_" + game.id + "_bot" + i);
                    }
                    Round.Abandon();
                    while (SceneManager.GetActiveScene().name != Services.HubScene) yield return null;
                    yield return new WaitForSecondsRealtime(0.3f);
                }
            }
            Application.Quit();
        }

        /// <summary>Skips "tap to start" on the running game and shortens its turn clock, through reflection (the hub does not reference GameKit).</summary>
        static void StartPlaying(float turnSeconds)
        {
            const BindingFlags Any = BindingFlags.NonPublic | BindingFlags.Instance;
            foreach (var mb in UnityEngine.Object.FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None))
            {
                var baseType = mb.GetType();
                while (baseType != null && baseType.Name != "MiniGameBase") baseType = baseType.BaseType;
                if (baseType == null) continue;
                baseType.GetMethod("CloseOverlay", Any)?.Invoke(mb, null);
                var state = baseType.GetField("state", Any);
                state?.SetValue(mb, Enum.ToObject(state.FieldType, 1));
                var match = mb.GetType().GetField("match", Any)?.GetValue(mb);
                match?.GetType().GetProperty("TurnSeconds")?.SetValue(match, turnSeconds);
                // the turn already running keeps its full clock unless it is restarted too
                var timer = match?.GetType().GetProperty("Timer")?.GetValue(match);
                timer?.GetType().GetMethod("Start")?.Invoke(timer, new object[] { turnSeconds });
                return;
            }
        }

        static MonoBehaviour RunningGame()
        {
            foreach (var mb in UnityEngine.Object.FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None))
            {
                var t = mb.GetType();
                while (t != null && t.Name != "MiniGameBase") t = t.BaseType;
                if (t != null) return mb;
            }
            return null;
        }

        /// <summary>Calls a MiniGameBase method by name (the hub does not reference GameKit), passing every argument.</summary>
        static void Call(MonoBehaviour game, string method, params object[] args)
        {
            if (game == null) return;
            const BindingFlags Any = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;
            for (var t = game.GetType(); t != null; t = t.BaseType)
                foreach (var m in t.GetMethods(Any | BindingFlags.DeclaredOnly))
                    if (m.Name == method && m.GetParameters().Length == args.Length)
                    {
                        m.Invoke(game, args);
                        return;
                    }
            Debug.LogWarning("DevCapture: no " + method + "(" + args.Length + ")");
        }

        /// <summary>Calls a game's private no-argument dev hook if it has one. True if it did.</summary>
        static bool TryCall(MonoBehaviour game, string method)
        {
            if (game == null) return false;
            const BindingFlags Any = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;
            var m = game.GetType().GetMethod(method, Any, null, Type.EmptyTypes, null);
            if (m == null) return false;
            m.Invoke(game, null);
            return true;
        }

        static object Kind(MonoBehaviour game, string name)
        {
            var type = game == null ? null : game.GetType().Assembly.GetType("Tapzy.GameKit.BannerKind");
            for (var t = game?.GetType(); type == null && t != null; t = t.BaseType) type = t.Assembly.GetType("Tapzy.GameKit.BannerKind");
            return type == null ? null : Enum.Parse(type, name);
        }

        /// <summary>
        /// Home and Games for a player with real progress, scrolled down too, and Home's banner for every game. The made-up
        /// numbers only go on screen: nothing is saved or sent.
        /// </summary>
        static IEnumerator Busy(string folder, HubController hub)
        {
            if (only != null && only != "hub") yield break;
            var original = Services.State;
            var s = JsonUtility.FromJson<PlayerState>(JsonUtility.ToJson(original));
            s.coins = 12_450;
            s.diamonds = 386;
            s.diamondsToday = 17;
            s.calendar.streak = 5;
            s.calendar.checkedInToday = true;
            s.spin.freeReady = false;
            s.spin.adReady = true;
            for (var i = 0; i < s.missions.Count && i < 1; i++)
            {
                s.missions[i].progress = s.missions[i].target;
                s.missions[i].completed = true;
            }
            for (var i = 0; i < s.games.Count; i++)
            {
                s.games[i].diamondsToday = Mathf.Min(s.games[i].limit, i);
                s.bests.Add(new BestScore { gameId = s.games[i].gameId, best = 240 + i * 1730 });
            }
            s.lastGameId = Services.Games[0].id;
            Services.Apply(s);
            foreach (var tab in new[] { HubController.Tab.Home, HubController.Tab.Games })
            {
                hub.Show(tab);
                yield return Shot(folder, "hub_busy_" + tab.ToString().ToLowerInvariant());
                var scroll = hub.GetComponentInChildren<UnityEngine.UI.ScrollRect>();
                if (scroll == null) scroll = UnityEngine.Object.FindFirstObjectByType<UnityEngine.UI.ScrollRect>();
                if (scroll != null) scroll.verticalNormalizedPosition = 0f;
                yield return Shot(folder, "hub_busy_" + tab.ToString().ToLowerInvariant() + "_end");
            }
            hub.Show(HubController.Tab.Home);
            foreach (var g in Services.Games)
            {
                s.lastGameId = g.id;
                Services.Apply(s);
                yield return Shot(folder, "hub_banner_" + g.id);
            }
            Services.Apply(original);
        }

        /// <summary>Shop, Redeem, Leaderboard and Profile for a player who owns and has done a lot. Made-up numbers, on screen only.</summary>
        static IEnumerator BusyPages(string folder, HubController hub)
        {
            if (only != null && only != "hub" && only != "pages") yield break;
            var original = Services.State;
            var s = JsonUtility.FromJson<PlayerState>(JsonUtility.ToJson(original));
            s.coins = 5_250;
            s.diamonds = 3_386;
            var c = s.calendar;
            c.checkIns = 19;
            s.ownedSkins.Add("carrom.red_lacquer");
            s.ownedSkins.Add(Skins.MonthlyExclusiveId(c.year - 1, 11));
            s.equipped.Add(new EquippedSkin { key = "carrom/Board", skinId = "carrom.red_lacquer" });
            for (var i = 0; i < Services.Games.Count; i++)
                if (i % 3 != 2) s.bests.Add(new BestScore { gameId = Services.Games[i].id, best = 240 + i * 1730 });
            s.redemptions.Add(new RedemptionInfo { id = "1", brand = "Amazon Pay", rupees = 10, status = "pending", day = "2026-12-27" });
            s.redemptions.Add(new RedemptionInfo { id = "2", brand = "Google Play", rupees = 25, status = "sent", code = "SAMPLE-CODE-1234", day = "2026-12-20" });
            s.redemptions.Add(new RedemptionInfo { id = "3", brand = "Google Play", rupees = 10, status = "rejected", note = "The account is too new", day = "2026-12-12" });
            Services.Apply(s);
            var set = Skins.MonthSkin(c.year, c.month, "carrom", "Board");
            foreach (var (name, game, slot, skin) in new[]
            {
                ("carrom", "carrom", "Board", null), ("month", "carrom", "Board", set.id), ("owned", "carrom", "Board", "carrom.red_lacquer"), ("striker", "carrom", "Striker", null),
                ("pool", "pool", "Table", null), ("cue", "pool", "Cue", "pool.fire_trail_cue"), ("ludo", "ludo", "Board", "ludo.night_garden"), ("dice", "ludo", "Dice", null),
                ("snakes", "snakes_ladders", "Board", null), ("snake", "snakes_ladders", "Snake", "snakes_ladders.neon_snakes"), ("blocks", "block_fit", "Blocks", null),
                ("bubbles", "bubble_burst", "Bubbles", null), ("blade", "blade_spin", "Blade", null), ("log", "blade_spin", "Log", null), ("trail", "juice_slash", "Trail", "juice_slash.fire_trail")
            })
            {
                ShopPage.Look(game, slot, skin);
                hub.Show(HubController.Tab.Shop);
                yield return Shot(folder, "hub_pg_shop_" + name, 0.3f);
            }
            foreach (var tab in new[] { HubController.Tab.Shop, HubController.Tab.Redeem })
            {
                hub.Show(tab);
                if (tab == HubController.Tab.Redeem) yield return Shot(folder, "hub_pg_redeem", 0.3f);
                var scroll = hub.GetComponentInChildren<UnityEngine.UI.ScrollRect>();
                if (scroll == null) scroll = UnityEngine.Object.FindFirstObjectByType<UnityEngine.UI.ScrollRect>();
                if (scroll != null) scroll.verticalNormalizedPosition = 0f;
                yield return Shot(folder, "hub_pg_" + tab.ToString().ToLowerInvariant() + "_end", 0.3f);
            }
            hub.Show(HubController.Tab.Shop);
            RewardPopup.Show(hub, new Prize { title = "New skin!", note = "You're wearing it now", skin = Skins.Find("carrom.neon_night"), button = "Great!" });
            yield return new WaitForSecondsRealtime(0.6f);
            yield return Shot(folder, "hub_pg_shop_bought");
            hub.ClosePopups();

            hub.Show(HubController.Tab.Home);
            hub.Open(HubController.Page.Leaderboard, Services.Games.Find(g => g.id == "bubble_burst"));
            yield return Shot(folder, "hub_pg_ranks");
            hub.Show(HubController.Tab.Home);
            hub.Open(HubController.Page.Mode, Services.Games.Find(g => g.id == "snakes_ladders"));
            yield return Shot(folder, "hub_pg_mode_snakes");
            hub.Show(HubController.Tab.Home);
            hub.Open(HubController.Page.Profile);
            yield return Shot(folder, "hub_pg_profile");
            Press("Switch Vibration");
            var page = UnityEngine.Object.FindFirstObjectByType<UnityEngine.UI.ScrollRect>();
            if (page != null) page.verticalNormalizedPosition = 0f;
            yield return Shot(folder, "hub_pg_profile_end");
            Press("Switch Vibration");
            ShopPage.Look(null);
            Services.Apply(original);
        }

        /// <summary>What the games share: the start screen or VS intro, the teaching hand's lessons, the pause menu, the revive offer.</summary>
        static IEnumerator SharedScreens(string folder)
        {
            foreach (var game in Services.Games)
            {
                PlayerPrefs.DeleteKey("tapzy_taught_" + game.id); // a new player
                Services.SceneLoader.StartGame(game, game.IsBoard ? RoundMode.VsBot(BotLevel.Medium, game.id == "snakes_ladders" ? 2 : game.maxBots) : RoundMode.Solo);
                while (SceneManager.GetActiveScene().name != game.sceneName) yield return null;
                yield return Shot(folder, "ig_" + game.id + (game.IsBoard ? "_vs" : "_start"), 1.1f);
                StartPlaying(20f);
                yield return new WaitForSecondsRealtime(game.id == "juice_slash" ? 2.6f : 1.9f);
                yield return Shot(folder, "ig_" + game.id + "_hand", 0.1f);
                var second = game.id == "carrom" ? "placed" : game.id == "pool" ? "aimed" : null;
                if (second != null)
                {
                    RunningGame().GetType().GetField(second, BindingFlags.NonPublic | BindingFlags.Instance)?.SetValue(RunningGame(), true);
                    yield return Shot(folder, "ig_" + game.id + "_hand2", 1f);
                }
                if (game.id == "carrom" || game.id == "blade_spin")
                {
                    Call(RunningGame(), game.IsBoard ? "TogglePause" : "ShowContinue");
                    yield return Shot(folder, "ig_" + game.id + (game.IsBoard ? "_pause" : "_revive"), 0.4f);
                }
                Round.Abandon();
                while (SceneManager.GetActiveScene().name != Services.HubScene) yield return null;
                yield return new WaitForSecondsRealtime(0.3f);
            }
        }

        /// <summary>Every game with the month's set on, then Ludo in Night Garden: what the shop's previews promise. On screen only.</summary>
        static IEnumerator SkinsInPlay(string folder)
        {
            var original = Services.State;
            foreach (var game in Services.Games)
            foreach (var look in game.id == "ludo" ? new[] { "month", "night_garden" } : game.id == "juice_slash" ? new[] { "month", "white_trail", "ocean_trail" } : new[] { "month" })
            {
                var s = JsonUtility.FromJson<PlayerState>(JsonUtility.ToJson(original));
                s.equipped.Clear();
                if (look == "month")
                    foreach (var slot in Skins.SlotsFor(game.id))
                        s.equipped.Add(new EquippedSkin { key = game.id + "/" + slot, skinId = Skins.MonthSkin(s.calendar.year, s.calendar.month, game.id, slot).id });
                else if (look != "white_trail") s.equipped.Add(new EquippedSkin { key = game.id + (game.id == "ludo" ? "/Board" : "/Trail"), skinId = game.id + "." + look });
                Services.Apply(s);
                Services.SceneLoader.StartGame(game, game.IsBoard ? RoundMode.VsBot(BotLevel.Easy, 1) : RoundMode.Solo);
                while (SceneManager.GetActiveScene().name != game.sceneName) yield return null;
                yield return null;
                StartPlaying(8f);
                yield return new WaitForSecondsRealtime(1f);
                if (game.id == "juice_slash" || game.id == "bubble_burst" || game.id == "block_fit") TryCall(RunningGame(), "DevShowcase");
                if (game.id == "juice_slash")
                    for (var i = 0; i < 16; i++) // one swipe, drawn whole
                    {
                        Vector2 On(int step) => new Vector2(-380f + step * 48f, -420f + Mathf.Sin(step * 0.13f) * 520f);
                        Call(RunningGame(), "AddTrail", On(i), On(i + 1));
                    }
                yield return Shot(folder, "skin_" + game.id + "_" + look, game.id == "juice_slash" ? 0f : 0.8f);
                Round.Abandon();
                while (SceneManager.GetActiveScene().name != Services.HubScene) yield return null;
                yield return new WaitForSecondsRealtime(0.3f);
            }
            Services.Apply(original);
        }

        /// <summary>The reward screens part-way through a month, with chests, claims and wins. Made-up numbers, on screen only.</summary>
        static IEnumerator Rewards(string folder, HubController hub)
        {
            if (only != null && only != "hub" && only != "rw") yield break;
            var original = Services.State;
            var s = JsonUtility.FromJson<PlayerState>(JsonUtility.ToJson(original));
            s.coins = 12_450;
            s.diamonds = 386;
            s.embers = 12;
            s.diamondsToday = 17;
            var c = s.calendar;
            c.checkedDays.Clear();
            c.missedDays.Clear();
            c.restoredDays.Clear();
            for (var d = 1; d < c.today; d++)
                if (d % 9 == 4) c.missedDays.Add(d);
                else c.checkedDays.Add(d);
            if (c.checkedDays.Count > 3) c.restoredDays.Add(c.checkedDays[2]);
            c.checkIns = 14;
            c.chestsOpened.Clear();
            c.chestsOpened.Add(0);
            c.streak = 5;
            c.checkedInToday = false;
            c.todayCoins = 100;
            c.restoresUsed = 1;
            c.nextRestoreCost = 10;
            c.latestMissed = c.missedDays.Count > 0 ? c.missedDays[c.missedDays.Count - 1] : 0;
            c.streakIfRestored = 14;
            Services.Apply(s);
            hub.Show(HubController.Tab.Home);
            hub.Open(HubController.Page.Calendar);
            yield return Shot(folder, "hub_rw_calendar");
            c.checkedDays.Add(c.today);
            c.checkedInToday = true;
            c.checkIns = 20;
            c.chestsOpened.Add(1);
            hub.Redraw();
            yield return Shot(folder, "hub_rw_calendar_done");
            RewardPopup.Show(hub, new Prize { title = "14 check-ins!", diamonds = 15, chest = true });
            yield return Shot(folder, "hub_rw_chest_1", 0.95f);
            yield return Shot(folder, "hub_rw_chest_2", 0.12f);
            yield return Shot(folder, "hub_rw_chest_3");
            Press("Btn Collect");
            yield return Shot(folder, "hub_rw_chest_fly", 0.75f);
            yield return new WaitForSecondsRealtime(1f);
            RewardPopup.Show(hub, new Prize { title = "28 check-ins!", note = "Your new skin works in every game. Equip it in the Shop", diamonds = 30, skin = Skins.MonthSkin(c.year, c.month, "carrom", "Board"), chest = true, big = true });
            yield return new WaitForSecondsRealtime(1.6f);
            yield return Shot(folder, "hub_rw_chest_last");
            hub.ClosePopups();

            s.spin.freeReady = true;
            hub.Show(HubController.Tab.Home);
            hub.Open(HubController.Page.Spin);
            yield return Shot(folder, "hub_rw_spin");
            s.spin.freeReady = false;
            s.spin.adReady = true;
            s.spin.lastCoins = 150;
            s.spin.lastWasToday = true;
            hub.Redraw();
            yield return Shot(folder, "hub_rw_spin_ad");
            RewardPopup.Show(hub, new Prize { title = "Nice spin!", coins = 150 });
            yield return new WaitForSecondsRealtime(0.6f);
            yield return Shot(folder, "hub_rw_spin_won");
            hub.ClosePopups();
            RewardPopup.Show(hub, new Prize { title = "Jackpot!", coins = 500, big = true });
            yield return new WaitForSecondsRealtime(0.6f);
            yield return Shot(folder, "hub_rw_spin_jackpot");
            hub.ClosePopups();

            for (var i = 0; i < s.missions.Count; i++)
            {
                var m = s.missions[i];
                m.progress = i < 2 ? m.target : Mathf.Max(0, m.target / 2);
                m.completed = i < 2;
                m.claimed = i == 1;
            }
            for (var i = 0; i < s.weekly.Count; i++) s.weekly[i].progress = s.weekly[i].target * i / 6;
            s.dailyBonusClaimed = false;
            hub.Show(HubController.Tab.Missions);
            yield return Shot(folder, "hub_rw_missions");
            HubFx.FlyAll(hub, new Vector2(Screen.width * 0.85f, Screen.height * 0.6f), 50, 4, 1);
            yield return Shot(folder, "hub_rw_missions_fly1", 0.3f);
            yield return Shot(folder, "hub_rw_missions_fly2", 0.25f);
            foreach (var m in s.missions) { m.progress = m.target; m.completed = m.claimed = true; }
            hub.Redraw();
            yield return Shot(folder, "hub_rw_missions_chest");
            s.dailyBonusClaimed = true;
            hub.Redraw();
            yield return Shot(folder, "hub_rw_missions_done");
            Press("Chip Weekly");
            yield return Shot(folder, "hub_rw_weekly");
            Press("Chip Achievements");
            yield return Shot(folder, "hub_rw_achievements");
            Press("Chip Daily");

            var board = Services.Games.Find(g => g.IsBoard);
            var solo = Services.Games.Find(g => !g.IsBoard);
            var mission = s.missions.Count > 0 ? s.missions[0] : null;
            if (mission != null) mission.claimed = false;
            var win = new RoundReply
            {
                accepted = true, gameId = board.id, score = 1, won = true, coinsEarned = 30, diamondsEarned = 2, diamondNote = "Win vs bots: 2 diamonds",
                gameDiamondsToday = 4, gameDiamondLimit = 5, diamondsToday = 19, diamondsDailyMax = 50, doubleCoins = 30
            };
            if (mission != null) win.missionsDone.Add(mission.description);
            hub.Show(HubController.Tab.Home);
            hub.Open(HubController.Page.Result, board, win);
            yield return Shot(folder, "hub_rw_result_win");
            yield return Shot(folder, "hub_rw_result_win_fly", 0.25f);
            yield return new WaitForSecondsRealtime(2f);
            yield return Shot(folder, "hub_rw_result_win_end");
            hub.Show(HubController.Tab.Home);
            hub.Open(HubController.Page.Result, board, new RoundReply
            {
                accepted = true, gameId = board.id, coinsEarned = 30, diamondNote = "Win to earn diamonds", gameDiamondsToday = 4, gameDiamondLimit = 5,
                diamondsToday = 19, diamondsDailyMax = 50, doubleCoins = 30
            });
            yield return Shot(folder, "hub_rw_result_lost");
            hub.Show(HubController.Tab.Home);
            hub.Open(HubController.Page.Result, solo, new RoundReply
            {
                accepted = true, gameId = solo.id, score = 860, personalBest = 3480, coinsEarned = 18, diamondNote = "Reach 1,500 points for a diamond",
                gameDiamondsToday = 1, gameDiamondLimit = 5, diamondsToday = 19, diamondsDailyMax = 50, doubleCoins = 18
            });
            yield return Shot(folder, "hub_rw_result_plain");
            yield return new WaitForSecondsRealtime(2f);
            hub.Show(HubController.Tab.Home);
            Services.Apply(original);
        }

        /// <summary>Really checks in and spins, pressing Spin twice, and logs that the balance shown ends on the real one.</summary>
        static IEnumerator RewardsLive(string folder, HubController hub)
        {
            void Report(string step) => Debug.Log("LIVE " + step + ": coins " + Services.State.coins + ", shown " + hub.Purse.Shown(UI.Icon.Coin) + ", page " + hub.CurrentPage + ", frozen " + hub.Frozen);
            hub.ClosePopups();
            hub.Show(HubController.Tab.Home);
            hub.Open(HubController.Page.Calendar);
            yield return Shot(folder, "live_1_calendar");
            Report("start");
            Press("Btn Check in  +" + Services.State.calendar.todayCoins);
            Report("checked in, coins in the air");
            yield return Shot(folder, "live_2_checkin", 0.3f);
            yield return Shot(folder, "live_3_checkin", 0.15f);
            yield return new WaitForSecondsRealtime(3f);
            Report("coins landed");
            yield return Shot(folder, "live_4_after");
            hub.ClosePopups();

            hub.Show(HubController.Tab.Home);
            hub.Open(HubController.Page.Spin);
            yield return new WaitForSecondsRealtime(0.5f);
            Press("Btn Spin free");
            Press("Btn Spin free"); // a second tap must do nothing
            yield return Shot(folder, "live_5_spinning", 1f);
            Press("Btn Spin free");
            Report("spinning, pressed three times");
            yield return Shot(folder, "live_6_spinning", 3.6f);
            for (var t = 0f; t < 10f && GameObject.Find("Btn Collect") == null; t += Time.unscaledDeltaTime) yield return null;
            Report("prize shown");
            yield return Shot(folder, "live_7_prize", 0.5f);
            Press("Btn Collect");
            yield return Shot(folder, "live_8_fly", 0.6f);
            yield return new WaitForSecondsRealtime(2f);
            Report("collected");
            yield return Shot(folder, "live_9_end");
        }

        /// <summary>Taps a button by its object's name, if it is there and takes taps.</summary>
        static void Press(string name)
        {
            var go = GameObject.Find(name);
            var button = go == null ? null : go.GetComponent<UnityEngine.UI.Button>();
            if (button == null) Debug.LogWarning("DevCapture: no button " + name);
            else if (button.IsInteractable()) button.onClick.Invoke();
        }

        static IEnumerator Shot(string folder, string name, float wait = 0.8f)
        {
            if (name.StartsWith("live_"))
            {
                yield return new WaitForSecondsRealtime(wait);
                yield return new WaitForEndOfFrame();
                ScreenCapture.CaptureScreenshot(Path.Combine(folder, name + ".png"));
                yield return null;
                yield break;
            }
            var hubShot = name.StartsWith("hub_") || name.StartsWith("page_");
            var gameShot = name.StartsWith("game_" + only) || name.StartsWith("fx_"); // the effects are only shown inside a game
            var wanted = only == "hub" ? hubShot : only == "rw" ? name.StartsWith("hub_rw") : only == "pages" ? name.StartsWith("hub_pg") : only == "skins" ? name.StartsWith("skin_") : only == "ingame" ? name.StartsWith("ig_") : gameShot;
            if (only != null && !wanted) yield break;
            yield return new WaitForSecondsRealtime(wait);
            yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot(Path.Combine(folder, name + ".png"));
            // the picture is written over the next frames; quick follow-ups only need the frame itself
            if (wait < 0.8f) yield return null;
            else yield return new WaitForSecondsRealtime(0.3f);
        }
    }
}
