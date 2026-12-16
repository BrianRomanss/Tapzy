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
