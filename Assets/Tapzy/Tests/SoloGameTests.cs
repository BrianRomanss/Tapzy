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

        /// <summary>
        /// The next-diamond bar fills with the score, and each target is cheered once: as a diamond while the
        /// game still has diamonds left today, plainly once it has none.
        /// </summary>
        [UnityTest, Timeout(60000)]
        public IEnumerator DiamondTargetsAreCheeredOnce()
        {
            Round.Begin("block_fit", 4242, RoundMode.Solo, r => { }, () => { }, 0, null, 100, 300, 1);
            SceneManager.LoadScene("Game_BlockFit");
            yield return null;
            yield return null;
            const BindingFlags Any = BindingFlags.NonPublic | BindingFlags.Instance;
            var game = UnityEngine.Object.FindFirstObjectByType<MiniGameBase>();
            typeof(MiniGameBase).GetMethod("Build", Any).Invoke(game, new object[] { 0 });
            typeof(MiniGameBase).GetMethod("CloseOverlay", Any).Invoke(game, null);
            var state = typeof(MiniGameBase).GetField("state", Any);
            state.SetValue(game, Enum.ToObject(state.FieldType, 1));

            var score = typeof(MiniGameBase).GetProperty("Score", Any);
            var hit = typeof(MiniGameBase).GetField("targetsHit", Any);
            var label = (UnityEngine.UI.Text)typeof(MiniGameBase).GetField("targetText", Any).GetValue(game);
            Assert.IsNotNull(label, "score-target games show the next diamond");
            Assert.AreEqual("100", label.text);

            score.SetValue(game, 50);
            Assert.AreEqual(0, (int)hit.GetValue(game));
            score.SetValue(game, 120);
            Assert.AreEqual(1, (int)hit.GetValue(game), "first target reached");
            Assert.AreEqual("300", label.text, "then the bar aims at the second");
            score.SetValue(game, 130);
            Assert.AreEqual(1, (int)hit.GetValue(game), "a target is cheered only once");
            score.SetValue(game, 400);
            Assert.AreEqual(2, (int)hit.GetValue(game), "second target reached, without a diamond left to pay");
            Assert.AreEqual("Done!", label.text);
            yield return null;
            Round.Abandon();
        }

        /// <summary>Block Burst's revive clears the three fullest rows, lifts the game over, and leaves a piece that fits.</summary>
        [UnityTest, Timeout(60000)]
        public IEnumerator BlockBurstReviveClearsThreeRows()
        {
            Round.Begin("block_fit", 99, RoundMode.Solo, r => { }, () => { });
            SceneManager.LoadScene("Game_BlockFit");
            yield return null;
            yield return null;
            const BindingFlags Any = BindingFlags.NonPublic | BindingFlags.Instance;
            var game = UnityEngine.Object.FindFirstObjectByType<MiniGameBase>();
            typeof(MiniGameBase).GetMethod("Build", Any).Invoke(game, new object[] { 0 });
            var t = game.GetType();
            var filled = (bool[,])t.GetField("filled", Any).GetValue(game);
            // a full board but one hole per row, so nothing clears by itself
            for (var x = 0; x < 8; x++)
            for (var y = 0; y < 8; y++)
                filled[x, y] = x != y;
            t.GetField("gameOver", Any).SetValue(game, true);

            t.GetMethod("OnContinue", Any).Invoke(game, null);

            var emptyRows = 0;
            var anyFits = false;
            for (var y = 0; y < 8; y++)
            {
                var empty = true;
                for (var x = 0; x < 8; x++) empty &= !filled[x, y];
                if (empty) emptyRows++;
            }
            Assert.AreEqual(3, emptyRows, "the three fullest rows are cleared");
            Assert.IsFalse((bool)t.GetField("gameOver", Any).GetValue(game), "play goes on");
            var tray = (Array)t.GetField("tray", Any).GetValue(game);
            var fits = t.GetMethod("FitsAnywhere", Any);
            foreach (var p in tray)
                if (p != null) anyFits |= (bool)fits.Invoke(game, new[] { p.GetType().GetField("cells").GetValue(p) });
            Assert.IsTrue(anyFits, "at least one offered piece fits after the revive");
            yield return null;
            Round.Abandon();
        }

        /// <summary>A slice swaps the 3D fruit for its two pre-cut halves, fully dressed, which fly apart.</summary>
        [UnityTest, Timeout(60000)]
        public IEnumerator JuiceSlashSlicesFruitIntoTwoHalves()
        {
            Round.Begin("juice_slash", 777, RoundMode.Solo, r => { }, () => { });
            SceneManager.LoadScene("Game_JuiceSlash");
            yield return null;
            yield return null;
            const BindingFlags Any = BindingFlags.NonPublic | BindingFlags.Instance;
            var game = UnityEngine.Object.FindFirstObjectByType<MiniGameBase>();
            typeof(MiniGameBase).GetMethod("Build", Any).Invoke(game, new object[] { 0 });
            typeof(MiniGameBase).GetMethod("CloseOverlay", Any).Invoke(game, null);
            var state = typeof(MiniGameBase).GetField("state", Any);
            state.SetValue(game, Enum.ToObject(state.FieldType, 1));

            var things = (IList)game.GetType().GetField("things", Any).GetValue(game);
            object fruit = null;
            for (var t = 0f; t < 10f && fruit == null; t += Time.deltaTime)
            {
                foreach (var thing in things)
                {
                    var kind = thing.GetType().GetField("kind").GetValue(thing).ToString();
                    if (kind != "Bomb" && kind != "Golden") fruit = thing;
                }
                yield return null;
            }
            Assert.IsNotNull(fruit, "a fruit was thrown up");
            var body = (Transform)fruit.GetType().GetField("body").GetValue(fruit);
            Assert.IsNotNull(body.GetComponent<MeshFilter>().sharedMesh, "the fruit is a 3D model");

            things.Remove(fruit);
            game.GetType().GetMethod("SliceFruit", Any).Invoke(game, new object[] { fruit, Vector2.right });
            var halves = (IList)game.GetType().GetField("halves", Any).GetValue(game);
            Assert.AreEqual(2, halves.Count, "two halves replace the fruit");
            var parts = new Transform[2];
            for (var i = 0; i < 2; i++)
            {
                parts[i] = (Transform)halves[i].GetType().GetField("body").GetValue(halves[i]);
                var mesh = parts[i].GetComponent<MeshFilter>().sharedMesh;
                var mats = parts[i].GetComponent<MeshRenderer>().sharedMaterials;
                Assert.IsNotNull(mesh, "half " + i + " has its mesh");
                Assert.AreEqual(mesh.subMeshCount, mats.Length, "a material for every part of the half (skin, flesh...)");
                foreach (var m in mats) Assert.IsNotNull(m);
            }
            var gap = Vector3.Distance(parts[0].position, parts[1].position);
            for (var i = 0; i < 10; i++) yield return null;
            Assert.Greater(Vector3.Distance(parts[0].position, parts[1].position), gap + 0.3f, "the halves fly apart");
            if (Round.Active) Round.Abandon();
        }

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
