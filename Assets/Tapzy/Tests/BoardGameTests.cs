using System;
using System.Collections;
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
    /// Plays the board games for real on the match framework: every seat is a local player whose
    /// turn clock is a tenth of a second, so the timeout plays each turn for them (roll, pick a token,
    /// climb, get swallowed, take a carrom or pool shot). Any error logged along the way fails the test.
    /// </summary>
    public class BoardGameTests
    {
        [UnityTest, Timeout(90000)] public IEnumerator Ludo4PlayersQuick() => Play("ludo", "Game_Ludo", 4, 0, 20f);
        [UnityTest, Timeout(90000)] public IEnumerator Ludo2PlayersClassic() => Play("ludo", "Game_Ludo", 2, 1, 20f);
        [UnityTest, Timeout(90000)] public IEnumerator Snakes4Players() => Play("snakes_ladders", "Game_SnakesLadders", 4, 0);
        [UnityTest, Timeout(90000)] public IEnumerator Snakes2Players() => Play("snakes_ladders", "Game_SnakesLadders", 2, 0);
        [UnityTest, Timeout(90000)] public IEnumerator Carrom2Players() => Play("carrom", "Game_Carrom", 2, 0, 30f);
        [UnityTest, Timeout(90000)] public IEnumerator Pool2Players() => Play("pool", "Game_Pool", 2, 0, 30f);

        [UnityTest, Timeout(60000)] public IEnumerator LudoQuick2PlayersNeedsTwoHome() => LudoGoal(2, 0, 2);
        [UnityTest, Timeout(60000)] public IEnumerator LudoQuick3PlayersNeedsOneHome() => LudoGoal(3, 0, 1);
        [UnityTest, Timeout(60000)] public IEnumerator LudoQuick4PlayersNeedsOneHome() => LudoGoal(4, 0, 1);
        [UnityTest, Timeout(60000)] public IEnumerator LudoClassicNeedsAllFourHome() => LudoGoal(4, 1, 4);

        /// <summary>Walks the first player's tokens home one at a time: the match ends on exactly the token that wins, and the bot sees that move first.</summary>
        static IEnumerator LudoGoal(int seats, int variant, int goal)
        {
            const BindingFlags Any = BindingFlags.NonPublic | BindingFlags.Instance;
            Round.Begin("ludo", 4242, RoundMode.SamePhone(seats, variant), r => { }, () => { });
            SceneManager.LoadScene("Game_Ludo");
            yield return null;
            yield return null;
            var game = UnityEngine.Object.FindFirstObjectByType<MiniGameBase>();
            var type = game.GetType();
            var tokens = (IList)type.GetField("tokens", Any).GetValue(game);
            var progress = tokens[0].GetType().GetField("progress");
            var movable = (IList)type.GetField("movable", Any).GetValue(game);
            type.GetField("dice", Any).SetValue(game, 2);
            for (var i = 0; i < 4; i++) progress.SetValue(tokens[i], 10 + i); // the first player's four

            for (var home = 1; home <= goal; home++)
            {
                var token = tokens[home - 1];
                progress.SetValue(token, 54); // two squares short: a 2 takes it home
                movable.Clear();
                for (var i = 3; i >= home - 1; i--) movable.Add(tokens[i]);
                Assert.AreSame(token, type.GetMethod("BestMove", Any).Invoke(game, new object[] { 0 }), "going home comes first");
                progress.SetValue(token, 56);
                type.GetField("moving", Any).SetValue(game, token);
                type.GetMethod("Land", Any).Invoke(game, null);
                var over = type.GetField("phase", Any).GetValue(game).ToString() == "Over";
                Assert.AreEqual(home == goal, over, home + " home of " + goal);
            }
            Round.Abandon();
        }

        /// <summary>Snakes & Ladders: each theme has its backdrop, the two dice games have icons, and the winner is crowned on 100 before the match reports.</summary>
        [UnityTest, Timeout(60000)]
        public IEnumerator SnakesWinnerIsCrowned()
        {
            foreach (var art in new[] { "snakes_bg_jungle", "snakes_bg_candy", "snakes_bg_space", "snakes_bg_desert", "tile_snakes_ladders", "tile_ludo" })
                Assert.IsTrue(Tapzy.UI.Art.Has(art), art);
            const BindingFlags Any = BindingFlags.NonPublic | BindingFlags.Instance;
            GameResult? result = null;
            Round.Begin("snakes_ladders", 4242, RoundMode.SamePhone(2, 0), r => result = r, () => { });
            SceneManager.LoadScene("Game_SnakesLadders");
            yield return null;
            yield return null;
            var game = UnityEngine.Object.FindFirstObjectByType<MiniGameBase>();
            typeof(MiniGameBase).GetMethod("CloseOverlay", Any).Invoke(game, null);
            var state = typeof(MiniGameBase).GetField("state", Any);
            state.SetValue(game, Enum.ToObject(state.FieldType, 1));
            var type = game.GetType();
            type.GetMethod("DevFinish", Any).Invoke(game, null);
            Assert.AreEqual(0, (int)type.GetField("champion", Any).GetValue(game));
            var tokens = (UnityEngine.UI.Image[])type.GetField("tokens", Any).GetValue(game);
            Assert.IsNotNull(tokens[0].transform.Find("Crown"), "the winner wears the crown");
            Assert.IsNull(tokens[1].transform.Find("Crown"));
            for (var t = 0f; t < 10f && result == null; t += Time.unscaledDeltaTime) yield return null;
            Assert.IsNotNull(result, "the match then ends on its own");
            Assert.IsTrue(result.Value.won);
        }

        /// <param name="seconds">Real seconds to play (at 3x speed). Physics games need longer: every shot rolls out.</param>
        static IEnumerator Play(string gameId, string scene, int seats, int variant, float seconds = 15f)
        {
            GameResult? result = null;
            Round.Begin(gameId, 4242, RoundMode.SamePhone(seats, variant), r => result = r, () => { });
            SceneManager.LoadScene(scene);
            yield return null;
            yield return null;

            var game = UnityEngine.Object.FindFirstObjectByType<MiniGameBase>();
            Assert.IsNotNull(game, scene + " has its game");
            typeof(MiniGameBase).GetMethod("CloseOverlay", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(game, null);
            var state = typeof(MiniGameBase).GetField("state", BindingFlags.NonPublic | BindingFlags.Instance);
            state.SetValue(game, Enum.ToObject(state.FieldType, 1));

            var match = game.GetType().GetField("match", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(game);
            Assert.IsNotNull(match, "the game runs on a TurnManager");
            var type = match.GetType();
            Assert.AreEqual(seats, (int)type.GetProperty("Count").GetValue(match), "one seat per player");
            type.GetProperty("TurnSeconds").SetValue(match, 0.1f);
            var timer = type.GetProperty("Timer").GetValue(match); // the turn already running restarts on the short clock too
            timer.GetType().GetMethod("Start").Invoke(timer, new object[] { 0.1f });

            Time.timeScale = 3f;
            try
            {
                var t = 0f;
                while (t < seconds && result == null)
                {
                    t += Time.unscaledDeltaTime;
                    yield return null;
                }
            }
            finally
            {
                Time.timeScale = 1f;
            }

            var turns = (int)type.GetProperty("TurnNumber").GetValue(match);
            Assert.GreaterOrEqual(turns, 8, gameId + ": turns keep coming");
            if (result != null) Assert.AreEqual(GameMode.PassAndPlay, result.Value.mode);
            if (Round.Active) Round.Abandon();
        }
    }
}
