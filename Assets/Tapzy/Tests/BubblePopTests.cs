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
using UnityEngine.UI;

namespace Tapzy.Tests
{
    /// <summary>Bubble Pop's reference-video rules (Dec 2026): boosters, stone bubbles, the shot limit and the level ending.</summary>
    public class BubblePopTests
    {
        const BindingFlags Any = BindingFlags.NonPublic | BindingFlags.Instance;
        const int Bomb = -2, Stone = -5;

        static readonly string[] Keys = { "tapzy_bubble_level", "tapzy_bubble_stars", "tapzy_bubble_paid", "tapzy_bubble_shown", "tapzy_variant_bubble_burst" };

        MiniGameBase game;
        Type type;
        GameResult? result;

        [SetUp, TearDown]
        public void Forget()
        {
            foreach (var key in Keys) PlayerPrefs.DeleteKey(key);
        }

        /// <summary>Opens the game on its map, with level 5 as the furthest one and room for five diamonds today.</summary>
        IEnumerator OpenMap(int next = 5, int diamondsLeft = 5)
        {
            result = null;
            PlayerPrefs.SetInt("tapzy_bubble_level", next);
            Round.Begin("bubble_burst", 31, RoundMode.Solo, r => result = r, () => { }, diamondsLeft: diamondsLeft);
            SceneManager.LoadScene("Game_BubbleBurst");
            yield return null;
            yield return null;
            game = UnityEngine.Object.FindFirstObjectByType<MiniGameBase>();
            type = game.GetType();
        }

        IEnumerator Load()
        {
            yield return OpenMap();
            typeof(MiniGameBase).GetMethod("Build", Any).Invoke(game, new object[] { 0 }); // Levels
            typeof(MiniGameBase).GetMethod("CloseOverlay", Any).Invoke(game, null);
            var state = typeof(MiniGameBase).GetField("state", Any);
            state.SetValue(game, Enum.ToObject(state.FieldType, 1));
        }

        object Get(string field) => type.GetField(field, Any).GetValue(game);
        void Set(string field, object value) => type.GetField(field, Any).SetValue(game, value);
        object Call(string method, params object[] args) => type.GetMethod(method, Any).Invoke(game, args);
        int State => (int)typeof(MiniGameBase).GetField("state", Any).GetValue(game);

        /// <summary>Replaces the board with the given rows (colour per column, null = empty).</summary>
        void Board(params int?[][] layout)
        {
            var rows = (IList)Get("rows");
            foreach (var row in rows)
                foreach (var b in (Array)row)
                    if (b != null) UnityEngine.Object.Destroy(((Component)b.GetType().GetField("img").GetValue(b)).gameObject);
            rows.Clear();
            var bubbleType = type.GetNestedType("Bubble", BindingFlags.NonPublic);
            foreach (var cols in layout)
            {
                var row = Array.CreateInstance(bubbleType, 10);
                for (var c = 0; c < cols.Length; c++)
                    if (cols[c].HasValue) row.SetValue(Call("MakeBubble", cols[c].Value, Vector2.zero), c);
                rows.Add(row);
            }
            Call("Refresh");
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator BoosterSpendsOneChargeAndBringsTheBubbleBack()
        {
            yield return Load();
            var before = (int)Get("current");
            Call("TapBooster", 0);
            Assert.AreEqual(Bomb, (int)Get("current"), "the bomb is loaded");
            Call("Fire", Vector2.up);
            Assert.AreEqual(0, ((int[])Get("charges"))[0], "its one charge is spent");
            Assert.AreEqual(before, (int)Get("current"), "the bubble that was loaded comes back");
            Assert.AreEqual(-1, (int)Get("loadedBooster"));
            Round.Abandon();
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator StonesNeverMatchButFallWhenCutLoose()
        {
            yield return Load();
            // top row: two blues and a stone hanging below them; a third blue completes the group
            Board(new int?[] { 1, 1, 1, 0, null, null, null, null, null, null },
                  new int?[] { Stone, null, null, null, null, null, null, null, null, null });
            Assert.AreEqual(3, ((ICollection)Call("Group", 0, 0, 1)).Count, "the blue group is the three blues: the stone touching them never joins");
            Call("Resolve", 0, 0);
            yield return null;
            var rows = (IList)Get("rows");
            var left = 0;
            foreach (var row in rows)
                foreach (var b in (Array)row)
                    if (b != null) left++;
            Assert.AreEqual(1, left, "the blues pop and the stone, cut loose, falls; only the yellow stays");
            Round.Abandon();
        }

        /// <summary>All 60 levels: no two alike, nothing hanging loose, room above the danger line, and the same board every time.</summary>
        [UnityTest, Timeout(60000)]
        public IEnumerator EveryLevelIsItsOwnBoard()
        {
            yield return Load();
            var boards = new HashSet<string>();
            var shapes = new HashSet<string>();
            var previous = "";
            for (var n = 1; n <= 60; n++)
            {
                var board = Level(n, out var shape);
                Assert.IsTrue(boards.Add(board), "level " + n + " repeats an earlier one");
                Assert.AreNotEqual(previous, shape, "level " + n + " has the shape of the one before");
                Assert.AreEqual(0, ((ICollection)Call("Loose")).Count, "level " + n + " has loose bubbles");
                Assert.LessOrEqual(((IList)Get("rows")).Count, 10, "level " + n + " starts well above the danger line");
                Assert.GreaterOrEqual((int)Call("BubbleCount"), 20, "level " + n + " is not empty");
                shapes.Add(shape);
                previous = shape;
                if (n % 10 == 0) yield return null;
            }
            Assert.GreaterOrEqual(shapes.Count, 15);
            Assert.IsTrue(boards.Contains(Level(37, out _)), "a level is the same board every time");
            Round.Abandon();
        }

        string Level(int n, out string shape)
        {
            Board();
            Call("BuildLevel", n);
            string board = "", cells = "";
            foreach (var row in (IList)Get("rows"))
            {
                foreach (var b in (Array)row)
                {
                    board += b == null ? "." : b.GetType().GetField("color").GetValue(b) + ",";
                    cells += b == null ? "." : "o";
                }
                cells += "/";
            }
            shape = cells;
            return board;
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator RunningOutOfShotsEndsTheLevel()
        {
            yield return Load();
            Set("shots", (int)Get("shotLimit") - 1);
            Call("AfterShot", false);
            Assert.AreEqual(2, State, "the level is over (or offers its one revive)");
            Round.Abandon();
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator QuickClearEarnsThreeStars()
        {
            yield return Load();
            Board();
            Set("shots", 2);
            Call("AfterShot", true); // the last bubble went: perfect clear, bonus launch, level card
            var t = 0f;
            while (result == null && t < 30f)
            {
                t += Time.unscaledDeltaTime;
                yield return null;
            }
            Assert.IsNotNull(result, "the level ends on its own");
            Assert.IsTrue(result.Value.ownWin);
            Assert.AreEqual(2, result.Value.tier, "three stars pay two diamonds");
            Assert.AreEqual(5, PlayerPrefs.GetInt("tapzy_bubble_level") - 1, "the next level is unlocked");
        }

        // ----- the map -----

        static GameObject Find(string name)
        {
            foreach (var t in UnityEngine.Object.FindObjectsByType<RectTransform>(FindObjectsSortMode.None)) if (t.name == name) return t.gameObject;
            return null;
        }

        static void Tap(string name)
        {
            var target = Find(name);
            Assert.IsNotNull(target, name + " is on screen");
            target.GetComponent<Button>().onClick.Invoke();
        }

        /// <summary>Clears the running level with this many shots used and waits for the result.</summary>
        IEnumerator Clear(int used)
        {
            Board();
            Set("shots", used);
            Call("AfterShot", true);
            for (var t = 0f; result == null && t < 30f; t += Time.unscaledDeltaTime) yield return null;
            Assert.IsNotNull(result, "the level ends on its own");
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator TheMapOpensOnTheNextLevelAndPlaysIt()
        {
            yield return OpenMap();
            Assert.IsNotNull(Find("Level 5"), "the next level is on screen");
            Assert.IsNull(Find("Level 40"), "worlds out of sight are not built");
            Tap("Btn Play level 5");
            Assert.AreEqual(1, State, "the round runs");
            Assert.AreEqual(5, (int)Get("level"));
            yield return null;
            Assert.IsNull(Find("Level 5"), "the map is gone");
            Round.Abandon();

            yield return OpenMap();
            Tap("Btn Endless");
            Assert.AreEqual(1, State);
            Assert.IsFalse((bool)Get("levels"), "Endless");
            Round.Abandon();
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator ClearedLevelsCanBePlayedAgainLockedOnesCannot()
        {
            yield return OpenMap();
            Tap("Level 6");
            Assert.IsNull(Find("LevelCard"), "a locked level has no card");
            Tap("Level 2");
            Assert.IsNotNull(Find("LevelCard"));
            yield return null;
            Tap("Btn Cross");
            yield return null;
            Assert.IsNull(Find("LevelCard"), "closed again");
            Tap("Level 2");
            Tap("Btn Play again");
            Assert.AreEqual(2, (int)Get("level"), "level 2 runs");
            yield return Clear(0);
            Assert.AreEqual(5, PlayerPrefs.GetInt("tapzy_bubble_level"), "playing an old level again does not move the furthest one");
        }

        [UnityTest, Timeout(120000)]
        public IEnumerator AReplayPaysOnlyForNewStars()
        {
            PlayerPrefs.SetString("tapzy_bubble_stars", "0300");
            yield return OpenMap();
            Tap("Level 1"); // cleared before the stars were kept: one star
            Tap("Btn Play again");
            yield return Clear((int)Get("shotLimit"));
            Assert.AreEqual(0, result.Value.tier, "still one star: nothing new");

            yield return OpenMap(diamondsLeft: 1);
            Tap("Level 1");
            Tap("Btn Play again");
            yield return Clear(0);
            Assert.AreEqual(2, result.Value.tier, "three stars at last");
            Assert.AreEqual('3', PlayerPrefs.GetString("tapzy_bubble_stars")[0]);
            Assert.AreEqual('1', PlayerPrefs.GetString("tapzy_bubble_paid")[0], "only one diamond was left today, so the other is still to come");

            yield return OpenMap();
            Tap("Level 1");
            Tap("Btn Play again");
            yield return Clear(0);
            Assert.AreEqual(1, result.Value.tier, "the diamond that was still owed");

            yield return OpenMap();
            Tap("Level 1");
            Tap("Btn Play again");
            yield return Clear(0);
            Assert.AreEqual(0, result.Value.tier, "an easy level cannot be played again and again for diamonds");
            Assert.AreEqual("33", PlayerPrefs.GetString("tapzy_bubble_stars").Substring(0, 2), "the stars stay");
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator TheLastLevelPaysEveryTime()
        {
            PlayerPrefs.SetString("tapzy_bubble_stars", new string('3', 60));
            PlayerPrefs.SetString("tapzy_bubble_paid", new string('2', 60));
            yield return OpenMap(60);
            Tap("Btn Play level 60");
            yield return Clear(0);
            Assert.AreEqual(2, result.Value.tier, "there is no level after it, so it keeps paying as it always did");
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator AfterAClearThePlayerHopsToTheNextLevel()
        {
            PlayerPrefs.SetInt("tapzy_bubble_shown", 12);
            PlayerPrefs.SetString("tapzy_bubble_stars", "333333333332");
            yield return OpenMap(13); // into the second world
            var map = UnityEngine.Object.FindFirstObjectByType(type.Assembly.GetType("Tapzy.Games.BubbleBurst.BubbleMap"));
            int Here() => (int)map.GetType().GetField("here", Any).GetValue(map);
            Assert.AreEqual(12, Here());
            for (var t = 0f; Here() != 13 && t < 8f; t += Time.unscaledDeltaTime) yield return null;
            Assert.AreEqual(13, Here(), "the face stands on the next level");
            Round.Abandon();
            yield return OpenMap(13);
            map = UnityEngine.Object.FindFirstObjectByType(type.Assembly.GetType("Tapzy.Games.BubbleBurst.BubbleMap"));
            Assert.AreEqual(13, Here(), "and the hop is shown once");
            Round.Abandon();
        }
    }
}
