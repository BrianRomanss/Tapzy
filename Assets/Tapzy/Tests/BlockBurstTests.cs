using System;
using System.Collections;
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
    /// <summary>Block Burst's tray and combo meter (Dec 2026). The meter only shows the combo: what a clear pays must stay as it was.</summary>
    public class BlockBurstTests
    {
        const BindingFlags Any = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static;

        MiniGameBase game;
        Type type;

        IEnumerator Load()
        {
            Round.Begin("block_fit", 7, RoundMode.Solo, r => { }, () => { });
            SceneManager.LoadScene("Game_BlockFit");
            yield return null;
            yield return null;
            game = UnityEngine.Object.FindFirstObjectByType<MiniGameBase>();
            type = game.GetType();
            typeof(MiniGameBase).GetMethod("BeginPlay", Any).Invoke(game, null);
            yield return null;
        }

        object Get(string field) => type.GetField(field, Any).GetValue(game);
        object Call(string method, params object[] args) => type.GetMethod(method, Any).Invoke(game, args);
        int Score => (int)typeof(MiniGameBase).GetProperty("Score", Any).GetValue(game);
        static object Part(object of, string field) => of.GetType().GetField(field, Any).GetValue(of);
        Array Tray => (Array)Get("tray");

        /// <summary>Puts a single block in the tray's first place.</summary>
        void Single()
        {
            var old = Tray.GetValue(0);
            if (old != null) UnityEngine.Object.Destroy(((Component)Part(old, "node")).gameObject);
            Tray.SetValue(Call("MakePiece", 0, Vector2.zero), 0);
        }

        void FillRow(int y, int hole)
        {
            var filled = (bool[,])Get("filled");
            for (var x = 0; x < 8; x++) filled[x, y] = x != hole;
        }

        Text Line => (Text)Part(Get("meter"), "line");
        Text Times => (Text)Part(Get("meter"), "times");

        [UnityTest, Timeout(60000)]
        public IEnumerator TheMeterFollowsTheComboAndTheScoreStaysAsItWas()
        {
            yield return Load();
            Assert.AreEqual("x1", Times.text);
            StringAssert.Contains("start a combo", Line.text);
            for (var n = 1; n <= 3; n++)
            {
                FillRow(0, 3);
                ((bool[,])Get("filled"))[0, 7] = true; // never an empty board, which pays a bonus
                Single();
                var before = Score;
                Call("Place", 0, new Vector2Int(3, 0));
                Assert.AreEqual(1 + 10 * n, Score - before, "one block and one line at step " + n);
                yield return null;
                Assert.AreEqual("x" + (n + 1), Times.text, "what the next clear pays");
            }
            Single();
            Call("Place", 0, new Vector2Int(5, 5));
            yield return null;
            Assert.AreEqual("x1", Times.text, "a piece that clears nothing ends the combo");
            Assert.AreEqual("Combo over", Line.text);
            Round.Abandon();
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator TheMeterTellsWhatADropWouldDo()
        {
            yield return Load();
            var meter = Get("meter");
            var tick = meter.GetType().GetMethod("Tick", Any);
            typeof(MiniGameBase).GetField("paused", Any).SetValue(game, true); // only this test moves the meter now
            tick.Invoke(meter, new object[] { 0.1f, 2, (int)Call("LinePay", 2, 3) });
            Assert.AreEqual("Drop it for +120", Line.text, "two lines at the third step: 10 x 4 x 3");
            tick.Invoke(meter, new object[] { 0.1f, 2, 0 });
            Assert.AreEqual("This ends the combo", Line.text);
            tick.Invoke(meter, new object[] { 0.1f, 0, 0 });
            tick.Invoke(meter, new object[] { 2f, 0, 0 });
            StringAssert.Contains("start a combo", Line.text, "no warning when there is nothing to lose");
            Round.Abandon();
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator EveryPieceFillsItsSlotAndCanBePickedUpAnywhereInIt()
        {
            yield return Load();
            var shapes = (Array)Get("Shapes");
            float pitch = (float)Get("Pitch"), w = (float)Get("SlotW"), h = (float)Get("SlotH");
            for (var i = 0; i < shapes.Length; i++)
            {
                var p = Call("MakePiece", i, Vector2.zero);
                var rest = (float)Part(p, "rest");
                float across = (int)Part(p, "w") * pitch * rest, high = (int)Part(p, "h") * pitch * rest;
                Assert.LessOrEqual(across, w, "shape " + i + " stays inside its slot");
                Assert.LessOrEqual(high, h, "shape " + i + " stays inside its slot");
                Assert.Greater(rest, 0.5f, "shape " + i + " is larger than it used to be");
                UnityEngine.Object.Destroy(((Component)Part(p, "node")).gameObject);
            }

            var down = typeof(MiniGameBase).GetProperty("PointerDownPos", Any);
            var y = (float)Get("TrayY");
            var slotX = (float[])Get("SlotX");
            for (var i = 0; i < 3; i++)
                foreach (var corner in new[] { new Vector2(-1f, -1f), new Vector2(1f, 1f), Vector2.zero })
                {
                    type.GetField("dragging", Any).SetValue(game, -1);
                    down.SetValue(game, new Vector2(slotX[i], y) + new Vector2(corner.x * (w * 0.5f - 4f), corner.y * (h * 0.5f - 4f)));
                    Call("PickUp");
                    Assert.AreEqual(i, (int)Get("dragging"), "slot " + i + " at " + corner);
                }
            type.GetField("dragging", Any).SetValue(game, -1);
            down.SetValue(game, Vector2.zero);
            Call("PickUp");
            Assert.AreEqual(-1, (int)Get("dragging"), "a touch on the board picks up nothing");
            Round.Abandon();
        }
    }
}
