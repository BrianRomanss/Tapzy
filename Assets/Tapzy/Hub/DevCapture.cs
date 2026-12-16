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
    /// Used to review the look of the whole app without clicking through it.
    /// </summary>
    public static class DevCapture
    {
        static bool started;

        public static void TryStart(HubController hub)
        {
            if (started) return;
            var args = Environment.GetCommandLineArgs();
            var index = Array.IndexOf(args, "-tapzyShots");
            if (index < 0 || index + 1 >= args.Length) return;
            started = true;
            Application.runInBackground = true; // keep capturing when the window loses focus
            Directory.CreateDirectory(args[index + 1]);
            Services.Runner.StartCoroutine(Run(args[index + 1]));
        }

        static IEnumerator Run(string folder)
        {
            var hub = UnityEngine.Object.FindFirstObjectByType<HubController>();
            yield return Shot(folder, "hub_0_first_screen");
            foreach (var tab in new[] { HubController.Tab.Home, HubController.Tab.Games, HubController.Tab.Missions, HubController.Tab.Shop, HubController.Tab.Redeem })
            {
                hub.ClosePopups();
                hub.Show(tab);
                yield return Shot(folder, "hub_" + ((int)tab + 1) + "_" + tab.ToString().ToLowerInvariant());
            }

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
                yield return Shot(folder, "game_" + game.id + "_play");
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

        static IEnumerator Shot(string folder, string name)
        {
            yield return new WaitForSecondsRealtime(0.8f);
            yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot(Path.Combine(folder, name + ".png"));
            yield return new WaitForSecondsRealtime(0.3f);
        }
    }
}
