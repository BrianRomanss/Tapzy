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

        /// <summary>Block Burst never deals an impossible hand, however crowded the board: checked with a plain solver of the test's own.</summary>
        [UnityTest, Timeout(60000)]
        public IEnumerator BlockBurstDealsCanAlwaysBePlaced()
        {
            Round.Begin("block_fit", 99, RoundMode.Solo, r => { }, () => { });
            SceneManager.LoadScene("Game_BlockFit");
            yield return null;
            yield return null;
            var game = UnityEngine.Object.FindFirstObjectByType<MiniGameBase>();
            typeof(MiniGameBase).GetMethod("Build", Hidden).Invoke(game, new object[] { 0 });
            var filled = Read<bool[,]>(game, "filled");
            var tray = Read<Array>(game, "tray");
            var rnd = new System.Random(5);
            for (var round = 0; round < 60; round++)
            {
                // from half full to nearly packed; every row and column keeps at least one hole
                var density = 0.5 + 0.5 * round / 59;
                for (var x = 0; x < 8; x++)
                for (var y = 0; y < 8; y++)
                    filled[x, y] = (x + round) % 8 != y && rnd.NextDouble() < density;
                Call(game, "Deal");
                var hand = new System.Collections.Generic.List<Vector2Int[]>();
                foreach (var p in tray)
                {
                    hand.Add((Vector2Int[])Part(p, "cells"));
                    UnityEngine.Object.Destroy(((Component)Part(p, "node")).gameObject);
                }
                Assert.AreEqual(3, hand.Count);
                Assert.IsTrue(Placeable((bool[,])filled.Clone(), hand), "board " + round + " got a hand that can't be placed");
                if (round % 10 == 0) yield return null;
            }
            Round.Abandon();
        }

        static bool Placeable(bool[,] board, System.Collections.Generic.List<Vector2Int[]> hand)
        {
            if (hand.Count == 0) return true;
            foreach (var piece in hand)
            {
                var rest = new System.Collections.Generic.List<Vector2Int[]>(hand);
                rest.Remove(piece);
                for (var ox = 0; ox < 8; ox++)
                for (var oy = 0; oy < 8; oy++)
                {
                    if (Array.Exists(piece, c => ox + c.x > 7 || oy + c.y > 7 || board[ox + c.x, oy + c.y])) continue;
                    var next = (bool[,])board.Clone();
                    foreach (var c in piece) next[ox + c.x, oy + c.y] = true;
                    var clear = new bool[8, 8];
                    for (var i = 0; i < 8; i++)
                    {
                        bool row = true, col = true;
                        for (var j = 0; j < 8; j++) { row &= next[j, i]; col &= next[i, j]; }
                        for (var j = 0; j < 8; j++) { clear[j, i] |= row; clear[i, j] |= col; }
                    }
                    for (var x = 0; x < 8; x++)
                    for (var y = 0; y < 8; y++)
                        next[x, y] &= !clear[x, y];
                    if (Placeable(next, rest)) return true;
                }
            }
            return false;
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

        const BindingFlags Hidden = BindingFlags.NonPublic | BindingFlags.Instance;

        static object Call(object target, string method, params object[] args) => target.GetType().GetMethod(method, Hidden).Invoke(target, args);
        static T Read<T>(object target, string field) => (T)target.GetType().GetField(field, Hidden).GetValue(target);
        static void Set(object target, string field, object value) => target.GetType().GetField(field, Hidden).SetValue(target, value);
        static object Part(object thing, string field) => thing.GetType().GetField(field).GetValue(thing);
        static int ScoreOf(MiniGameBase game) => (int)typeof(MiniGameBase).GetProperty("Score", Hidden).GetValue(game);

        /// <summary>Juice Slash, built but not running, so a test can drive it by hand. No wave comes on its own.</summary>
        static IEnumerator OpenJuice(int variant, Action<MiniGameBase> ready)
        {
            Round.Begin("juice_slash", 777, RoundMode.Solo, r => { }, () => { });
            SceneManager.LoadScene("Game_JuiceSlash");
            yield return null;
            yield return null;
            var game = UnityEngine.Object.FindFirstObjectByType<MiniGameBase>();
            typeof(MiniGameBase).GetMethod("Build", Hidden).Invoke(game, new object[] { variant });
            typeof(MiniGameBase).GetMethod("CloseOverlay", Hidden).Invoke(game, null);
            var state = typeof(MiniGameBase).GetField("state", Hidden);
            state.SetValue(game, Enum.ToObject(state.FieldType, 1));
            Set(game, "untilWave", 1000f);
            ready(game);
        }

        static object SpawnJuice(MiniGameBase game, string kind, Vector2 pos, Vector2 vel, bool free = false)
        {
            var spawn = game.GetType().GetMethod("Spawn", Hidden);
            spawn.Invoke(game, new[] { pos, vel, Enum.Parse(spawn.GetParameters()[2].ParameterType, kind), free });
            var things = Read<IList>(game, "things");
            return things[things.Count - 1];
        }

        /// <summary>Fruit thrown up in a frenzy never costs a life, even when it lands after the frenzy; ordinary fruit still does.</summary>
        [UnityTest, Timeout(60000)]
        public IEnumerator JuiceSlashFrenzyFruitIsNeverAMiss()
        {
            MiniGameBase game = null;
            yield return OpenJuice(0, g => game = g);
            Set(game, "frenzy", 1f);
            for (var i = 0; i < 5; i++) Call(game, "StormFruit");
            SpawnJuice(game, "Apple", Vector2.zero, Vector2.zero); // a wave fruit during the frenzy
            Set(game, "frenzy", 0f);
            for (var i = 0; i < 300; i++) Call(game, "MoveThings", 0.02f);
            Assert.AreEqual(0, Read<IList>(game, "things").Count, "all of it fell away");
            Assert.AreEqual(0, Read<int>(game, "misses"), "and no life was lost");

            SpawnJuice(game, "Apple", Vector2.zero, Vector2.zero);
            for (var i = 0; i < 300; i++) Call(game, "MoveThings", 0.02f);
            Assert.AreEqual(1, Read<int>(game, "misses"), "an ordinary fruit is still a miss");
            Round.Abandon();
        }

        /// <summary>A frenzy has no bombs: one in the air can't be cut and fizzles, and no wave brings another.</summary>
        [UnityTest, Timeout(60000)]
        public IEnumerator JuiceSlashFrenzyHasNoBombs()
        {
            MiniGameBase game = null;
            yield return OpenJuice(0, g => game = g);
            SpawnJuice(game, "Bomb", Vector2.zero, Vector2.zero);
            Set(game, "frenzy", 4f);
            Call(game, "Cut", new Vector2(-300f, 0f), new Vector2(300f, 0f));
            Assert.AreEqual(0, Read<int>(game, "misses"), "cutting it does nothing");
            typeof(MiniGameBase).GetProperty("Elapsed", Hidden).SetValue(game, 100f); // when bombs are most common
            Call(game, "DefuseBombs");
            Assert.AreEqual(0, Read<IList>(game, "things").Count, "it fizzled");
            for (var i = 0; i < 60; i++) Call(game, "SpawnWave");
            foreach (var t in Read<IList>(game, "things")) Assert.AreNotEqual("Bomb", Part(t, "kind").ToString());
            Round.Abandon();
        }

        /// <summary>A stroke across a golden fruit is one hit at any frame rate; turning back across it is another.</summary>
        [UnityTest, Timeout(60000)]
        public IEnumerator JuiceSlashGoldenHitsDontDependOnFrameRate()
        {
            MiniGameBase game = null;
            yield return OpenJuice(0, g => game = g);
            foreach (var step in new[] { 12f, 25f, 50f, 100f, 200f })
            {
                Read<IList>(game, "things").Clear();
                var gold = SpawnJuice(game, "Golden", Vector2.zero, Vector2.zero);
                for (var x = -400f; x < 400f; x += step) Call(game, "Cut", new Vector2(x, 0f), new Vector2(x + step, 0f));
                Assert.AreEqual(1, (int)Part(gold, "hits"), "one stroke, " + step + " px a frame");
                for (var x = 400f; x > -400f; x -= step) Call(game, "Cut", new Vector2(x, 0f), new Vector2(x - step, 0f));
                Assert.AreEqual(2, (int)Part(gold, "hits"), "and back again, " + step + " px a frame");
            }
            // a scribble that never leaves the fruit counts each turn, but a trembling finger doesn't
            Read<IList>(game, "things").Clear();
            var g2 = SpawnJuice(game, "Golden", Vector2.zero, Vector2.zero);
            for (var i = 0; i < 4; i++) Call(game, "Cut", new Vector2(i % 2 == 0 ? -90f : 90f, 0f), new Vector2(i % 2 == 0 ? 90f : -90f, 0f));
            Assert.AreEqual(4, (int)Part(g2, "hits"));
            for (var i = 0; i < 8; i++) Call(game, "Cut", new Vector2(i % 2 * 5f, 0f), new Vector2((i + 1) % 2 * 5f, 0f));
            Assert.AreEqual(4, (int)Part(g2, "hits"));
            Round.Abandon();
        }

        /// <summary>A combo pays once its time is up, finger down or not, and one still running is paid when the clock ends.</summary>
        [UnityTest, Timeout(60000)]
        public IEnumerator JuiceSlashCombosExpireAndArePaid()
        {
            MiniGameBase game = null;
            yield return OpenJuice(1, g => game = g);
            Set(game, "luck", 0f); // no criticals
            void Slice(int count)
            {
                for (var i = 0; i < count; i++) SpawnJuice(game, "Apple", new Vector2(-200f + i * 200f, 0f), Vector2.zero);
                Call(game, "Cut", new Vector2(-400f, 0f), new Vector2(400f, 0f));
            }

            Slice(3);
            Assert.AreEqual(3, ScoreOf(game), "a point each");
            Call(game, "OnTick", 0.1f);
            Assert.AreEqual(3, Read<int>(game, "swipeCount"), "still running");
            Call(game, "OnTick", 0.25f);
            Assert.AreEqual(6, ScoreOf(game), "then the combo pays");
            Assert.AreEqual(0, Read<int>(game, "swipeCount"));

            Slice(2);
            Call(game, "OnTick", 0.35f);
            Slice(2);
            Call(game, "OnTick", 0.35f);
            Assert.AreEqual(10, ScoreOf(game), "two slow pairs are not a combo of four");

            Slice(3);
            Call(game, "OnTimeUp");
            Assert.AreEqual(16, ScoreOf(game), "a combo is not lost to the clock");
            if (Round.Active) Round.Abandon();
        }

        /// <summary>Every fruit is dressed in full: whole, two halves, skin and flesh; and the board, splashes and rays are there.</summary>
        [Test]
        public void JuiceSlashHasAllItsFruitAndArt()
        {
            var models = ModelSet.Load("JuiceSlash");
            Assert.IsNotNull(models);
            var kinds = Type.GetType("Tapzy.Games.JuiceSlash.JuiceSlashGame, Tapzy.Games.JuiceSlash").GetNestedType("Kind", BindingFlags.NonPublic);
            foreach (var kind in Enum.GetNames(kinds))
            {
                if (kind == "Bomb") continue;
                foreach (var part in new[] { "", "_HalfA", "_HalfB" }) Assert.Greater(models.Slots(kind + part).Length, 0, kind + part);
                foreach (var part in new[] { "_skin", "_flesh" }) Assert.IsNotNull(models.Texture("juice_" + kind.ToLowerInvariant() + part), kind + part);
            }
            foreach (var art in new[] { "bg_juice_slash", "juice_splat_1", "juice_splat_2", "juice_splat_3", "juice_ray", "juice_ring" })
                Assert.IsNotNull(Tapzy.UI.Art.Get(art), art);
        }

        /// <summary>A critical pays 10 on top of the fruit; frenzy fruit and special fruit never give one.</summary>
        [UnityTest, Timeout(60000)]
        public IEnumerator JuiceSlashCriticalsPayTen()
        {
            MiniGameBase game = null;
            yield return OpenJuice(1, g => game = g);
            int Slice(string kind, float luck, bool free = false)
            {
                Set(game, "luck", luck);
                var before = ScoreOf(game);
                SpawnJuice(game, kind, Vector2.zero, Vector2.zero, free);
                Call(game, "Cut", new Vector2(-300f, 0f), new Vector2(300f, 0f));
                Set(game, "swipeCount", 0);
                return ScoreOf(game) - before;
            }

            foreach (var fruit in new[] { "Kiwi", "Lemon", "Lime", "Strawberry", "Pear", "Peach", "Pineapple" }) Assert.AreEqual(1, Slice(fruit, 0f), fruit);
            Assert.AreEqual(11, Slice("Pineapple", 1000f), "one for the fruit, ten for the critical");
            Assert.AreEqual(1, Slice("Kiwi", 1000f, true), "not in a frenzy");
            Assert.AreEqual(1, Slice("Frost", 1000f), "not on special fruit");
            Round.Abandon();
        }

        /// <summary>The giant waits for a clear board, hangs in the air once cut, pays per hit and for its burst, and is never a miss.</summary>
        [UnityTest, Timeout(60000)]
        public IEnumerator JuiceSlashGiantFruitCountsHitsAndBursts()
        {
            MiniGameBase game = null;
            yield return OpenJuice(0, g => game = g);
            Set(game, "luck", 0f);
            Set(game, "giantAt", -1f); // due at once
            var apple = SpawnJuice(game, "Apple", Vector2.zero, Vector2.zero);
            Call(game, "OnTick", 0.02f);
            Assert.IsNull(Read<object>(game, "giant"), "not while other fruit is up");
            Read<IList>(game, "things").Remove(apple);
            Call(game, "Clear", apple);
            Call(game, "OnTick", 0.02f);
            var giant = Read<object>(game, "giant");
            Assert.IsNotNull(giant, "then it comes");

            // never touched: it falls away, costs nothing, and the next one is booked
            for (var i = 0; i < 400 && Read<object>(game, "giant") != null; i++) Call(game, "MoveThings", 0.02f);
            Assert.IsNull(Read<object>(game, "giant"));
            Assert.AreEqual(0, Read<int>(game, "misses"));
            Assert.Greater(Read<float>(game, "giantAt"), 30f);

            Call(game, "LaunchGiant");
            giant = Read<object>(game, "giant");
            for (var i = 0; i < 60; i++) Call(game, "MoveThings", 0.02f);
            void Stroke(bool right)
            {
                var pos = (Vector2)Part(giant, "pos");
                var way = new Vector2(right ? 400f : -400f, 0f);
                Call(game, "Cut", pos - way, pos + way);
            }

            for (var i = 0; i < 5; i++)
            {
                Stroke(i % 2 == 0);
                Call(game, "MoveThings", 0.02f);
            }
            Assert.AreEqual(5, (int)Part(giant, "hits"));
            Assert.AreEqual(5, ScoreOf(game));
            for (var i = 0; i < 40; i++) Call(game, "MoveThings", 0.02f);
            Assert.Greater(((Vector2)Part(giant, "pos")).y, -200f, "it hangs in the air");
            for (var i = 0; i < 200 && Read<object>(game, "giant") != null; i++) Call(game, "TickGiant", 0.02f);
            Assert.IsNull(Read<object>(game, "giant"), "it bursts when its time is up");
            Assert.AreEqual(15, ScoreOf(game), "and pays 10");
            Assert.AreEqual(2, Read<IList>(game, "halves").Count);

            Call(game, "LaunchGiant");
            giant = Read<object>(game, "giant");
            for (var i = 0; i < 60; i++) Call(game, "MoveThings", 0.02f);
            for (var i = 0; i < 40 && Read<object>(game, "giant") != null; i++) Stroke(i % 2 == 0);
            Assert.AreEqual(15 + 30 + 10, ScoreOf(game), "30 hits at most");
            Round.Abandon();
        }

        /// <summary>Classic: a cut bomb shoots out its rays, goes off, and then ends the round. Timed: it costs 10 seconds and play goes on.</summary>
        [UnityTest, Timeout(60000)]
        public IEnumerator JuiceSlashBombsGoOff()
        {
            var state = typeof(MiniGameBase).GetField("state", Hidden);
            MiniGameBase game = null;
            yield return OpenJuice(0, g => game = g);
            SpawnJuice(game, "Bomb", Vector2.zero, Vector2.zero);
            var apple = SpawnJuice(game, "Apple", new Vector2(300f, 0f), Vector2.zero);
            Call(game, "Cut", new Vector2(-200f, 0f), new Vector2(150f, 0f));
            Assert.Greater(Read<IList>(game, "rays").Count, 5, "white rays");
            Assert.AreEqual(1, (int)state.GetValue(game), "still going while it goes off");
            for (var i = 0; i < 80 && (int)state.GetValue(game) == 1; i++) Call(game, "OnTick", 0.02f);
            Assert.AreEqual(2, (int)state.GetValue(game), "then the round is over");
            Assert.AreEqual(3, Read<int>(game, "misses"));
            Assert.Greater(((Vector2)Part(apple, "pos")).x, 350f, "the blast throws the fruit aside");
            if (Round.Active) Round.Abandon();

            yield return OpenJuice(1, g => game = g);
            var time = typeof(MiniGameBase).GetProperty("TimeLeft", Hidden);
            time.SetValue(game, 40f);
            SpawnJuice(game, "Bomb", Vector2.zero, Vector2.zero);
            Call(game, "Cut", new Vector2(-200f, 0f), new Vector2(200f, 0f));
            Assert.AreEqual(30f, (float)time.GetValue(game), 0.01f);
            Call(game, "OnTick", 0.02f);
            Assert.AreEqual(1, (int)state.GetValue(game));
            Round.Abandon();
        }

        /// <summary>Blade Spin: every picture is there, stage 5 is a boss, and a beaten log breaks into its eight wedges before the next stage.</summary>
        [UnityTest, Timeout(60000)]
        public IEnumerator BladeSpinBossBreaksApartAndPlayGoesOn()
        {
            foreach (var art in new[] { "blade_log_oak", "blade_log_birch", "blade_log_stone", "blade_log_boss", "blade_metal", "blade_grip",
                "blade_apple", "blade_apple_half", "blade_glow", "bg_blade_spin", "tile_blade_spin" })
                Assert.IsTrue(Tapzy.UI.Art.Has(art), art);

            Round.Begin("blade_spin", 777, RoundMode.Solo, r => { }, () => { });
            SceneManager.LoadScene("Game_BladeSpin");
            yield return null;
            yield return null;
            var game = UnityEngine.Object.FindFirstObjectByType<MiniGameBase>();
            typeof(MiniGameBase).GetMethod("Build", Hidden).Invoke(game, new object[] { 0 });
            typeof(MiniGameBase).GetMethod("CloseOverlay", Hidden).Invoke(game, null);
            var state = typeof(MiniGameBase).GetField("state", Hidden);
            state.SetValue(game, Enum.ToObject(state.FieldType, 1));

            Call(game, "DevStage", 5, 3);
            Assert.IsTrue(Read<bool>(game, "boss"));
            var face = Read<UnityEngine.UI.Image>(game, "face");
            Assert.AreEqual("blade_log_boss", face.sprite.name);

            var before = ScoreOf(game);
            Call(game, "ClearStage");
            Assert.AreEqual(before + 20, ScoreOf(game), "a boss pays 20");
            var pieces = 0;
            foreach (var img in UnityEngine.Object.FindObjectsByType<UnityEngine.UI.Image>(FindObjectsSortMode.None)) if (img.name == "LogPiece") pieces++;
            Assert.AreEqual(8, pieces);
            Assert.IsFalse(face.gameObject.activeSelf, "the whole log is gone");

            for (var t = 0f; t < 3f && Read<int>(game, "stage") == 5; t += Time.unscaledDeltaTime) yield return null;
            Assert.AreEqual(6, Read<int>(game, "stage"));
            Assert.IsTrue(face.gameObject.activeSelf);
            Assert.AreEqual("blade_log_oak", face.sprite.name, "back to the ordinary log");
            Round.Abandon();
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
