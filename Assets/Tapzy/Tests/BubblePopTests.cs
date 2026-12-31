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
    /// <summary>Bubble Pop's reference-video rules (Dec 2026): random levels, stone bubbles, the shot limit and the level ending.</summary>
    public class BubblePopTests
    {
        const BindingFlags Any = BindingFlags.NonPublic | BindingFlags.Instance;
        const int Stone = -5;

        MiniGameBase game;
        Type type;
        GameResult? result;

        /// <summary>Opens the game the way the hub does and touches nothing else.</summary>
        IEnumerator Load(long seed = 31)
        {
            result = null;
            Round.Begin("bubble_burst", seed, RoundMode.Solo, r => result = r, () => { }, diamondsLeft: 5);
            SceneManager.LoadScene("Game_BubbleBurst");
            yield return null;
            yield return null;
            game = UnityEngine.Object.FindFirstObjectByType<MiniGameBase>();
            type = game.GetType();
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
        public IEnumerator TheGameOpensStraightIntoARandomLevel()
        {
            var boards = new HashSet<string>();
            for (var seed = 1; seed <= 5; seed++)
            {
                yield return Load(seed);
                Assert.AreEqual(1, State, "the round runs at once, with nothing to pick first");
                Assert.IsNull(typeof(MiniGameBase).GetField("overlay", Any).GetValue(game), "no start screen in the way");
                boards.Add(Cells(out _));
                Round.Abandon();
            }
            Assert.AreEqual(5, boards.Count, "another level every time");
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

        /// <summary>Every shape, colour pattern and difficulty a random level can have: nothing hanging loose and room above the danger line.</summary>
        [UnityTest, Timeout(60000)]
        public IEnumerator EveryRandomLevelIsPlayable()
        {
            yield return Load();
            var plan = type.Assembly.GetType("Tapzy.Games.BubbleBurst.LevelPlan");
            int Const(string name) => (int)plan.GetField(name).GetRawConstantValue();
            var shapes = new HashSet<string>();
            var rng = new System.Random(5);
            for (var n = Const("Easiest"); n <= Const("Hardest"); n++)
            {
                for (var layout = 0; layout < Const("Layouts"); layout++)
                {
                    Board();
                    Call("BuildLevel", Activator.CreateInstance(plan, rng, n, layout, (n + layout) % Const("Patterns")));
                    var what = "difficulty " + n + ", shape " + layout;
                    Assert.AreEqual(0, ((ICollection)Call("Loose")).Count, what + " has loose bubbles");
                    Assert.LessOrEqual(((IList)Get("rows")).Count, 10, what + " starts too close to the danger line");
                    Assert.GreaterOrEqual((int)Call("BubbleCount"), 20, what + " is nearly empty");
                    Assert.Greater((int)Get("shotLimit"), 0, what);
                    foreach (var b in (Array)((IList)Get("rows"))[0])
                        if (b != null) Assert.AreNotEqual(Stone, (int)b.GetType().GetField("color").GetValue(b), what + " has a stone that can never fall");
                    Cells(out var shape);
                    shapes.Add(shape);
                }
                yield return null;
            }
            Assert.GreaterOrEqual(shapes.Count, 15);
            Round.Abandon();
        }

        /// <summary>The board as text: its colours, and its shape alone.</summary>
        string Cells(out string shape)
        {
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
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator ASlowClearEarnsOneStarAndNoDiamonds()
        {
            yield return Load();
            Board();
            Set("shots", (int)Get("shotLimit") - 1);
            Call("AfterShot", true); // cleared with the very last shot
            for (var t = 0f; result == null && t < 30f; t += Time.unscaledDeltaTime) yield return null;
            Assert.IsNotNull(result, "the level ends on its own");
            Assert.AreEqual(0, result.Value.tier);
        }
    }
}
