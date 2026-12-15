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
    /// Boots each solo game in each of its modes (Bubble Pop Levels and Endless, Juice Slash Classic
    /// and Timed) and lets it run untouched for a few seconds. Any error logged fails the test.
    /// </summary>
    public class SoloGameTests
    {
        [UnityTest, Timeout(60000)] public IEnumerator BlockBurst() => Run("block_fit", "Game_BlockFit", 0);
        [UnityTest, Timeout(60000)] public IEnumerator BubblePopLevels() => Run("bubble_burst", "Game_BubbleBurst", 0);
        [UnityTest, Timeout(60000)] public IEnumerator BubblePopEndless() => Run("bubble_burst", "Game_BubbleBurst", 1);
        [UnityTest, Timeout(60000)] public IEnumerator BladeSpin() => Run("blade_spin", "Game_BladeSpin", 0);
        [UnityTest, Timeout(60000)] public IEnumerator JuiceSlashClassic() => Run("juice_slash", "Game_JuiceSlash", 0);
        [UnityTest, Timeout(60000)] public IEnumerator JuiceSlashTimed() => Run("juice_slash", "Game_JuiceSlash", 1);

        static IEnumerator Run(string gameId, string scene, int variant)
        {
            GameResult? result = null;
            Round.Begin(gameId, 777, RoundMode.Solo, r => result = r, () => { });
            SceneManager.LoadScene(scene);
            yield return null;
            yield return null;

            const BindingFlags Any = BindingFlags.NonPublic | BindingFlags.Instance;
            var game = UnityEngine.Object.FindFirstObjectByType<MiniGameBase>();
            Assert.IsNotNull(game, scene + " has its game");
            typeof(MiniGameBase).GetMethod("Build", Any).Invoke(game, new object[] { variant });
            Assert.AreEqual(variant, (int)typeof(MiniGameBase).GetProperty("Variant", Any).GetValue(game), "variant chosen");
            typeof(MiniGameBase).GetMethod("CloseOverlay", Any).Invoke(game, null);
            var state = typeof(MiniGameBase).GetField("state", Any);
            state.SetValue(game, Enum.ToObject(state.FieldType, 1));

            var t = 0f;
            while (t < 4f && result == null)
            {
                t += Time.unscaledDeltaTime;
                yield return null;
            }
            if (result != null) Assert.AreEqual(GameMode.Solo, result.Value.mode);
            if (gameId == "bubble_burst" && result != null) Assert.AreEqual(variant == 0, result.Value.ownWin, "Levels judge their own win");
            if (Round.Active) Round.Abandon();
            Time.timeScale = 1f;
        }
    }
}
