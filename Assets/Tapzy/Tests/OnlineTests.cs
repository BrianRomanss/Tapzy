using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using Tapzy.Contract;
using Tapzy.GameKit;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Tapzy.Tests
{
    /// <summary>
    /// Online board games without a server: a fake match log stands in for the server (it numbers the moves
    /// and rolls the dice) and the test plays the other phone. Every move, this phone's own included, has to
    /// go through the log and come back before it is applied, as on a real match.
    /// </summary>
    public class OnlineTests
    {
        const BindingFlags Any = BindingFlags.NonPublic | BindingFlags.Instance;

        /// <summary>The server's move log, in memory.</summary>
        class FakeLog
        {
            public readonly List<MatchMove> moves = new List<MatchMove>();
            readonly System.Random dice = new System.Random(7);

            public void Post(int seat, string data, bool rollDice)
            {
                var m = new MatchMove { seq = moves.Count, seat = seat, data = data, dice = rollDice ? dice.Next(1, 7) : 0 };
                moves.Add(m);
                MatchLink.Deliver(m);
            }
        }

        [UnityTest, Timeout(90000)]
        public IEnumerator SnakesPlaysThroughTheLogAgainstAnotherPhone()
        {
            var log = new FakeLog();
            yield return Start("snakes_ladders", "Game_SnakesLadders", log);
            var game = UnityEngine.Object.FindFirstObjectByType<MiniGameBase>();
            var match = game.GetType().GetField("match", Any).GetValue(game);
            var type = match.GetType();
            var readyFor = type.GetMethod("ReadyFor");

            var postedOnTurn = -1;
            yield return Run(3f, 15f, () =>
            {
                // the other phone: rolls once on each of seat 1's turns
                var current = (int)type.GetProperty("Current").GetValue(match);
                var number = (int)type.GetProperty("TurnNumber").GetValue(match);
                if (current == 1 && number != postedOnTurn && (bool)readyFor.Invoke(match, new object[] { 1 }))
                {
                    postedOnTurn = number;
                    log.Post(1, "{\"m\":0}", true);
                }
            });

            var turns = (int)type.GetProperty("TurnNumber").GetValue(match);
            Assert.GreaterOrEqual(turns, 8, "turns keep coming");
            Assert.IsTrue(log.moves.Exists(m => m.seat == 0), "this phone's moves went into the log");
            Assert.IsTrue(log.moves.Exists(m => m.seat == 1), "the other phone's moves were applied");
            Assert.IsTrue(log.moves.TrueForAll(m => m.dice >= 1 && m.dice <= 6), "every Snakes move is a server roll");
            Finish();
        }

        [UnityTest, Timeout(90000)]
        public IEnumerator LudoStandInBotCoversAnAbsentPlayer()
        {
            var log = new FakeLog();
            yield return Start("ludo", "Game_Ludo", log);
            MatchLink.SecondsAway = seat => seat == 1 ? 45f : 0f; // the other phone has been gone 45 s

            yield return Run(3f, 20f, null);

            var game = UnityEngine.Object.FindFirstObjectByType<MiniGameBase>();
            var match = game.GetType().GetField("match", Any).GetValue(game);
            Assert.GreaterOrEqual((int)match.GetType().GetProperty("TurnNumber").GetValue(match), 8, "turns keep coming");
            Assert.IsTrue(log.moves.Exists(m => m.seat == 1), "the stand-in bot played the absent player's seat, through the log");
            Assert.IsTrue(log.moves.Exists(m => m.seat == 0), "and this phone played its own");
            Assert.IsTrue(log.moves.Exists(m => m.dice > 0), "rolls came from the log");
            for (var i = 0; i < log.moves.Count; i++) Assert.AreEqual(i, log.moves[i].seq);
            Finish();
        }

        [UnityTest, Timeout(120000)] public IEnumerator CarromShotsCarryTheShootersFinalPositions() => PhysicsMatch("carrom", "Game_Carrom", 19);
        [UnityTest, Timeout(120000)] public IEnumerator PoolShotsCarryTheShootersFinalPositions() => PhysicsMatch("pool", "Game_Pool", 16);

        /// <summary>The other phone is away, so a stand-in plays its seat; every shot in the log must carry a snapshot of every piece.</summary>
        static IEnumerator PhysicsMatch(string gameId, string scene, int pieces)
        {
            var log = new FakeLog();
            yield return Start(gameId, scene, log);
            MatchLink.SecondsAway = seat => seat == 1 ? 45f : 0f;
            yield return Run(3f, 30f, null);

            Assert.GreaterOrEqual(log.moves.Count, 4, gameId + ": shots keep coming");
            var seats = string.Join(",", log.moves.ConvertAll(m => m.seat.ToString()));
            Assert.IsTrue(log.moves.Exists(m => m.seat == 0) && log.moves.Exists(m => m.seat == 1), "both seats shot, through the log; seats in order: " + seats);
            foreach (var m in log.moves)
            {
                StringAssert.Contains("\"final\":[", m.data, "a shot carries where everything stopped");
                var values = m.data.Substring(m.data.IndexOf("\"final\":[", StringComparison.Ordinal)).Split(',').Length;
                Assert.GreaterOrEqual(values, pieces * 3, "x, y and on-the-board for every piece");
            }
            Finish();
        }

        static IEnumerator Start(string gameId, string scene, FakeLog log)
        {
            MatchLink.End();
            MatchLink.Begin("test-match", 0, new[] { "You", "Remote" });
            MatchLink.Sender = log.Post;
            Round.Begin(gameId, 4242, RoundMode.OnlineMatch("test-match", 0, 2, false), r => { }, () => { });
            SceneManager.LoadScene(scene);
            yield return null;
            yield return null;

            var game = UnityEngine.Object.FindFirstObjectByType<MiniGameBase>();
            Assert.IsNotNull(game, scene + " has its game");
            typeof(MiniGameBase).GetMethod("CloseOverlay", Any).Invoke(game, null);
            var state = typeof(MiniGameBase).GetField("state", Any);
            state.SetValue(game, Enum.ToObject(state.FieldType, 1));

            // a short clock: this phone's turns time out and play themselves (through the log)
            var match = game.GetType().GetField("match", Any).GetValue(game);
            match.GetType().GetProperty("TurnSeconds").SetValue(match, 0.1f);
            var timer = match.GetType().GetProperty("Timer").GetValue(match);
            timer.GetType().GetMethod("Start").Invoke(timer, new object[] { 0.1f });
        }

        static IEnumerator Run(float timeScale, float seconds, Action everyFrame)
        {
            Time.timeScale = timeScale;
            try
            {
                for (var t = 0f; t < seconds && Round.Active; t += Time.unscaledDeltaTime)
                {
                    everyFrame?.Invoke();
                    yield return null;
                }
            }
            finally
            {
                Time.timeScale = 1f;
            }
        }

        static void Finish()
        {
            if (Round.Active) Round.Abandon();
            MatchLink.End();
        }
    }
}
