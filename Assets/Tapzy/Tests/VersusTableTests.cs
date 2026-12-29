using System;
using System.Collections;
using System.Reflection;
using NUnit.Framework;
using Tapzy.Contract;
using Tapzy.GameKit;
using Tapzy.UI;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Tapzy.Tests
{
    /// <summary>The screens round the Carrom board and the Pool table (Dec 2026): cards, slider, controls. The shots are tested elsewhere.</summary>
    public class VersusTableTests
    {
        const BindingFlags Any = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static;

        MiniGameBase game;
        Type type;

        IEnumerator Load(string id, string scene)
        {
            Round.Begin(id, 7, RoundMode.SamePhone(2), r => { }, () => { });
            SceneManager.LoadScene(scene);
            yield return null;
            yield return null;
            game = UnityEngine.Object.FindFirstObjectByType<MiniGameBase>();
            type = game.GetType();
            typeof(MiniGameBase).GetMethod("BeginPlay", Any).Invoke(game, null);
            yield return null;
        }

        object Get(string field) => type.GetField(field, Any).GetValue(game);
        static object Part(object of, string field) => of.GetType().GetField(field, Any).GetValue(of);
        void Call(string method, params object[] args) => type.GetMethod(method, Any).Invoke(game, args);
        void Pointer(string name, object value) => typeof(MiniGameBase).GetProperty(name, Any).SetValue(game, value);

        /// <summary>Where a thing stands, in the Field.</summary>
        Rect On(Component thing)
        {
            var field = (RectTransform)typeof(MiniGameBase).GetProperty("Field", Any).GetValue(game);
            var corners = new Vector3[4];
            ((RectTransform)thing.transform).GetWorldCorners(corners);
            Vector2 a = field.InverseTransformPoint(corners[0]), b = field.InverseTransformPoint(corners[2]);
            return new Rect(a, b - a);
        }

        void CardsFit(float boardTop)
        {
            var cards = (Array)Get("cards");
            var left = On((Component)Part(cards.GetValue(0), "node"));
            var right = On((Component)Part(cards.GetValue(1), "node"));
            Assert.Less(left.xMax, right.xMin, "the cards stand side by side");
            Assert.GreaterOrEqual(left.xMin, -540f, "on the screen");
            Assert.LessOrEqual(right.xMax, 540f, "on the screen");
            Assert.GreaterOrEqual(left.yMin, boardTop, "above the table");
            var pause = On((Component)typeof(MiniGameBase).GetField("pauseRect", Any).GetValue(game));
            Assert.IsFalse(right.Overlaps(pause), "clear of the pause button: " + right + " and " + pause);
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator CarromCardsCountTheCoinsAndTheSliderMovesTheStriker()
        {
            yield return Load("carrom", "Game_Carrom");
            CardsFit((float)Get("BoardFieldY") + (float)Get("BoardFieldWidth") * 0.5f);
            var table = Get("table");
            var pocketed = (int[])Part(table, "Pocketed");
            pocketed[0] = 4;
            pocketed[1] = 9;
            Call("ShowTally");
            var coins = (RectTransform[,])Get("coins");
            for (var seat = 0; seat < 2; seat++)
            {
                var shown = 0;
                for (var k = 0; k < 9; k++) if (coins[seat, k].gameObject.activeSelf) shown++;
                Assert.AreEqual(seat == 0 ? 4 : 9, shown, "coins on card " + seat);
            }
            Assert.AreEqual("4 pts", ((Text[])Get("pointsText"))[0].text);

            // the far end of the slider is the far end of the line, whatever the slider's length
            var at = new Vector2((float)Get("SliderHalf"), (float)Get("SliderY"));
            Pointer("PointerPos", at);
            Pointer("PointerDown", true);
            Pointer("PointerHeld", true);
            Call("TickInput");
            var striker = table.GetType().GetProperty("StrikerPiece", Any)?.GetValue(table) ?? Part(table, "StrikerPiece");
            Assert.AreEqual((float)table.GetType().GetField("BaseHalf", Any).GetValue(null), ((Vector2)Part(striker, "pos")).x, 0.01f);
            Round.Abandon();
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator PoolCardsShowEachGroupAndTheEight()
        {
            yield return Load("pool", "Game_Pool");
            CardsFit((float)Get("TableFieldY") + (float)Get("TableFieldHeight") * 0.5f);
            var table = Get("table");
            var slots = (Image[,])Get("slots");
            var words = (Text[])Get("tallyText");
            Assert.AreEqual("Open table", words[0].text);
            Assert.IsFalse(slots[0, 0].gameObject.activeSelf, "no balls before the groups are dealt");

            var groups = (int[])Part(table, "GroupOf");
            groups[0] = 1; // stripes
            groups[1] = 0;
            foreach (var b in (IEnumerable)Part(table, "Balls"))
            {
                var n = (int)Part(b, "number");
                if (n >= 9 || n == 2) b.GetType().GetField("active", Any).SetValue(b, false);
            }
            Call("ShowTally");
            yield return null;
            Assert.AreEqual("On the 8!", words[0].text);
            Assert.IsTrue(slots[0, 0].gameObject.activeSelf, "the black ball");
            Assert.IsFalse(slots[0, 1].gameObject.activeSelf, "and nothing beside it");
            Assert.AreEqual("", words[1].text);
            var left = 0;
            for (var k = 0; k < 7; k++) if (slots[1, k].sprite == Shapes.Ball) left++;
            Assert.AreEqual(6, left, "solids still to pocket");
            Round.Abandon();
        }
    }
}
