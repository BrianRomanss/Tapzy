using System;
using System.Collections;
using System.Reflection;
using NUnit.Framework;
using Tapzy.Contract;
using Tapzy.Core;
using Tapzy.GameKit;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Tapzy.Tests
{
    /// <summary>
    /// Boots the app, then starts every game from the hub, lets it run, reports a result and
    /// checks the hub and the GDD v2 reward rules. Any error logged along the way fails the test.
    /// WARNING: this wipes the local save file before and after it runs.
    /// </summary>
    public class SmokeTests
    {
        [UnityTest]
        [Timeout(180000)]
        public IEnumerator BootThenPlayEveryGame()
        {
            SceneManager.LoadScene(Services.BootScene);
            yield return WaitForScene(Services.HubScene);
            yield return Frames(3);
            Assert.IsTrue(Services.Ready, "services signed in");
            if (Services.Backend.Online)
                Assert.Ignore("Runs against the offline backend only. Set OnlineConfig.UseServerInEditor to false, or use Tapzy > Online > Use Offline Backend.");

            Services.Backend.DeleteMyData(r => Services.Apply(r.state));
            Assert.AreEqual(0, Services.Wallet.Coins, "fresh account starts with no coins");
            Assert.AreEqual(0, Services.Wallet.Diamonds, "and no diamonds");
            Assert.AreEqual(Economy.DailyMissions, Services.Missions.Today.Count, "three daily missions");
            Assert.AreEqual(Economy.WeeklyMissions, Services.Missions.Weekly.Count, "five weekly missions");

            ActionReply checkIn = null;
            Services.Daily.CheckIn(r => checkIn = r);
            Assert.IsTrue(checkIn.ok, "first check-in");
            Assert.AreEqual(Economy.CheckInBase, checkIn.coins, "day 1 check-in pays 50");
            Services.Daily.CheckIn(r => checkIn = r);
            Assert.IsFalse(checkIn.ok, "one check-in a day");

            SpinReply spin = null;
            Services.Backend.Spin(false, r =>
            {
                spin = r;
                Services.Apply(r.state);
            });
            Assert.IsTrue(spin.ok, "free spin");
            Assert.AreEqual(0, Services.Wallet.Diamonds, "the spin pays coins only");

            var games = Services.Games;
            Assert.AreEqual(8, games.Count, "the eight GDD v2 games are in the catalogue");

            var expected = Economy.CheckInBase + spin.coins;
            foreach (var game in games)
            {
                var before = Services.Wallet.Coins;
                Services.SceneLoader.StartGame(game);
                yield return WaitForScene(game.sceneName);
                yield return Frames(2);

                var mini = UnityEngine.Object.FindFirstObjectByType<MiniGameBase>();
                Assert.IsNotNull(mini, game.title + ": scene has its game component");
                Assert.IsTrue(Round.Active, game.title + ": round is active");
                Assert.AreEqual(game.id, Round.GameId);
                Assert.AreEqual(game.IsBoard ? GameMode.Bot : GameMode.Solo, Round.Mode.play, game.title + ": started in the right mode");

                // skip the "tap to start" overlay and let the real gameplay loop run for a while
                Invoke(mini, "CloseOverlay");
                SetState(mini, 1);
                var t = 0f;
                while (t < 1.5f && Round.Active)
                {
                    t += Time.deltaTime;
                    yield return null;
                }

                if (Round.Active) Round.Report(1, 30f);
                yield return WaitForScene(Services.HubScene);
                yield return Frames(3);

                Assert.GreaterOrEqual(Services.State.BestFor(game.id), 1, game.title + ": result accepted and best recorded");
                var paid = Services.Wallet.Coins - before;
                if (game.IsBoard) Assert.AreEqual(Economy.BotMatchCoins, paid, game.title + ": a bot match pays 30 coins");
                else Assert.That(paid, Is.InRange(Economy.SoloCoinsMin, Economy.SoloCoinsMax), game.title + ": a solo round pays 10 to 40");
                expected += paid;
                Assert.AreEqual(Services.State.lastGameId, game.id, "the Continue card follows the last game");
            }

            var state = Services.State;
            Assert.AreEqual(expected, state.coins, "check-in, spin and every round paid, nothing else");
            Assert.LessOrEqual(state.diamondsToday, state.DiamondLimitAllGames(), "no game paid past its limit");

            // the rewarded "double it" pays the last round's coins once more, and only once
            ActionReply twice = null;
            Services.Backend.DoubleRound(r => twice = r);
            Assert.IsTrue(twice.ok, "last round can be doubled");
            Assert.AreEqual(state.coins + twice.coins, twice.state.coins, "bonus reaches the balance");
            Assert.AreEqual(state.diamonds, twice.state.diamonds, "doubling never pays diamonds");
            Services.Backend.DoubleRound(r => twice = r);
            Assert.IsFalse(twice.ok, "a round doubles only once");

            // a replayed seed and an impossible score must both be refused
            var solo = games.Find(g => !g.IsBoard);
            RoundReply reply = null;
            Services.Backend.SubmitResult(new GameResult { gameId = solo.id, score = 5, duration = 30f, seed = 12345 }, r => reply = r);
            Assert.IsFalse(reply.accepted, "unknown seed rejected");
            long seed = 0;
            Services.Backend.StartRound(solo.id, s => seed = s);
            Services.Backend.SubmitResult(new GameResult { gameId = solo.id, score = 99999999, duration = 30f, seed = seed }, r => reply = r);
            Assert.IsFalse(reply.accepted, "impossible score rejected");

            Services.Backend.DeleteMyData(r => Services.Apply(r.state));
        }

        static IEnumerator WaitForScene(string sceneName)
        {
            var t = 0f;
            while (SceneManager.GetActiveScene().name != sceneName)
            {
                t += Time.unscaledDeltaTime;
                Assert.Less(t, 15f, "timed out waiting for scene " + sceneName);
                yield return null;
            }
        }

        static IEnumerator Frames(int n)
        {
            for (var i = 0; i < n; i++) yield return null;
        }

        static void Invoke(MiniGameBase game, string method)
        {
            typeof(MiniGameBase).GetMethod(method, BindingFlags.NonPublic | BindingFlags.Instance).Invoke(game, null);
        }

        static void SetState(MiniGameBase game, int value)
        {
            var field = typeof(MiniGameBase).GetField("state", BindingFlags.NonPublic | BindingFlags.Instance);
            field.SetValue(game, Enum.ToObject(field.FieldType, value));
        }
    }
}
