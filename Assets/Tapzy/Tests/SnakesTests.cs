using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using Tapzy.Contract;
using Tapzy.GameKit;
using Tapzy.UI;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Tapzy.Tests
{
    /// <summary>Snakes &amp; Ladders: tidy boards, the shared table, and Power mode's shield and re-roll.</summary>
    public class SnakesTests
    {
        const BindingFlags Any = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static;

        MiniGameBase game;

        object Get(string field) => game.GetType().GetField(field, Any).GetValue(game);
        void Set(string field, object value) => game.GetType().GetField(field, Any).SetValue(game, value);
        object Call(string method, params object[] args) => game.GetType().GetMethod(method, Any).Invoke(game, args);
        static object Get(object o, string field) => o.GetType().GetField(field, Any).GetValue(o);
        string Phase => Get("phase").ToString();
        int Score => (int)typeof(MiniGameBase).GetProperty("Score", Any).GetValue(game);
        int[] Squares => (int[])Get("square");
        int[] Shields => (int[])Get("shields");
        int[] Rerolls => (int[])Get("rerolls");
        bool Asked => Get("buttons") as RectTransform != null;

        IEnumerator Open(RoundMode mode, Action<GameResult> result = null)
        {
            Round.Begin("snakes_ladders", 4242, mode, r => result?.Invoke(r), () => { });
            SceneManager.LoadScene("Game_SnakesLadders");
            yield return null;
            yield return null;
            game = UnityEngine.Object.FindFirstObjectByType<MiniGameBase>();
            typeof(MiniGameBase).GetMethod("BeginPlay", Any).Invoke(game, null);
            yield return null;
        }

        /// <summary>Puts the player to move this many squares before a snake's head, with that roll on the dice.</summary>
        int BeforeASnake(int roll)
        {
            var jump = (int[])Get("jump");
            var head = Enumerable.Range(8, 92).First(n => jump[n] != 0 && jump[n] < n && Enumerable.Range(n - roll, roll).All(k => k > 0));
            Squares[(int)Get("turn")] = head - roll;
            Set("roll", roll);
            return head;
        }

        IEnumerator Until(Func<bool> done, float seconds, string what)
        {
            for (var t = 0f; !done(); t += Time.unscaledDeltaTime)
            {
                Assert.Less(t, seconds, what);
                yield return null;
            }
        }

        [TearDown]
        public void Close()
        {
            Time.timeScale = 1f;
            if (Round.Active) Round.Abandon();
            MatchLink.End();
        }

        [Test]
        public void ArtIsThere()
        {
            foreach (var art in new[] { "snake_body", "snake_head", "snake_face", "snake_mouth", "snake_tongue", "snakes_ladder", "snake_token", "snake_token_shine", "power_shield", "power_reroll" })
                Assert.IsTrue(Art.Has(art), art);
        }

        [Test]
        public void TheModePageKnowsEveryWayToPlay()
        {
            var type = AppDomain.CurrentDomain.GetAssemblies().Select(x => x.GetType("Tapzy.Games.SnakesLadders.SnakesLaddersGame")).First(t => t != null);
            var info = type.GetCustomAttribute<MiniGameAttribute>();
            var def = Tapzy.Core.Services.Games.Find(g => g.id == "snakes_ladders");
            CollectionAssert.AreEqual(new[] { "Classic", "Power" }, def.variants, "Classic comes first: it is the normal way");
            CollectionAssert.AreEqual(info.Variants.Split(','), def.variants);
            CollectionAssert.AreEqual(info.VariantNotes.Split('|'), def.variantNotes);
        }

        // ---------- the board ----------

        static Vector2 Grid(int n)
        {
            int row = (n - 1) / 10, i = (n - 1) % 10;
            return new Vector2(row % 2 == 0 ? i : 9 - i, row);
        }

        /// <summary>The shortest way between two lines, measured the plain way: many points on one against the other.</summary>
        static float Gap(Vector2 a, Vector2 b, Vector2 c, Vector2 d)
        {
            var best = 99f;
            for (var i = 0; i <= 40; i++)
            {
                var p = Vector2.Lerp(a, b, i / 40f);
                var t = Mathf.Clamp01(Vector2.Dot(p - c, d - c) / (d - c).sqrMagnitude);
                best = Mathf.Min(best, Vector2.Distance(p, c + (d - c) * t));
            }
            return best;
        }

        [Test]
        public void NothingCrossesOnAnyBoardAndTheSameSeedGivesTheSameBoard()
        {
            var type = AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType("Tapzy.Games.SnakesLadders.SnakesLaddersGame")).First(t => t != null);
            var layout = type.GetMethod("Layout", Any);
            foreach (var (ladders, snakes) in new[] { (6, 6), (5, 8) })
                for (var seed = 0; seed < 400; seed++)
                {
                    (List<Vector2Int> up, List<Vector2Int> down) Board()
                    {
                        var rng = new System.Random(seed);
                        var args = new object[] { (Func<int, int, int>)rng.Next, ladders, snakes, null, null };
                        layout.Invoke(null, args);
                        return ((List<Vector2Int>)args[3], (List<Vector2Int>)args[4]);
                    }

                    var (up, down) = Board();
                    var again = Board();
                    var name = ladders + "+" + snakes + " board " + seed;
                    CollectionAssert.AreEqual(up, again.up, name);
                    CollectionAssert.AreEqual(down, again.down, name);
                    Assert.AreEqual(ladders, up.Count, name);
                    Assert.AreEqual(snakes, down.Count, name);
                    Assert.IsTrue(up.All(l => l.y > l.x) && down.All(s => s.y < s.x), name + ": ladders go up, snakes go down");
                    var all = up.Concat(down).ToList();
                    var ends = all.SelectMany(l => new[] { l.x, l.y }).ToList();
                    Assert.AreEqual(ends.Count, ends.Distinct().Count(), name + ": no square has two");
                    Assert.IsFalse(ends.Contains(1) || ends.Contains(100), name + ": start and finish are free");
                    for (var i = 0; i < all.Count; i++)
                    for (var j = 0; j < i; j++)
                        Assert.Greater(Gap(Grid(all[i].x), Grid(all[i].y), Grid(all[j].x), Grid(all[j].y)), 0.85f, name + ": " + all[i] + " and " + all[j] + " keep apart");
                }
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator EveryPlayerHasACardWithTheirSquareAndTheirOwnDice()
        {
            for (var n = 2; n <= 4; n++)
            {
                yield return Open(RoundMode.SamePhone(n, 0));
                var cards = (Array)Get("seatCards");
                Assert.AreEqual(n, cards.Length);
                Assert.AreEqual(n, cards.Cast<object>().Select(c => (Vector2)Get(c, "die")).Distinct().Count());
                foreach (var c in cards) Assert.AreEqual("1", ((UnityEngine.UI.Text)Get(c, "info")).text, "everyone starts on square 1");
                Round.Abandon();
            }
        }

        // ---------- Power ----------

        [UnityTest, Timeout(60000)]
        public IEnumerator ClassicAndOnlineNeverAsk()
        {
            MatchLink.Begin("test-match", 0, new[] { "Asha", "Bilal" });
            var online = RoundMode.OnlineMatch("test-match", 0, 2, false);
            online.variant = 1; // even if something asked for it
            foreach (var mode in new[] { RoundMode.VsBot(BotLevel.Medium, 1), online })
            {
                yield return Open(mode);
                Assert.IsTrue(Shields.All(s => s == 0) && Rerolls.All(r => r == 0));
                var head = BeforeASnake(1);
                Call("Walk");
                yield return Until(() => Phase == "Swallow", 3f, "the snake bites at once");
                Assert.AreEqual(head, Squares[0]);
                Assert.IsFalse(Asked);
                Round.Abandon();
            }
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator TheReRollWorksOnce()
        {
            yield return Open(RoundMode.VsBot(BotLevel.Medium, 1, 1));
            CollectionAssert.AreEqual(new[] { 1, 1 }, Rerolls);
            CollectionAssert.AreEqual(new[] { 1, 1 }, Shields);
            Call("StartRoll");
            yield return Until(() => Asked, 3f, "the player is asked after the roll");
            Assert.AreEqual(1, Squares[0], "nothing moves yet");
            var bar = (RectTransform)typeof(MiniGameBase).GetField("emoteBar", Any).GetValue(game);
            Assert.IsFalse(bar.gameObject.activeSelf, "the buttons have the emotes' place");

            GameObject.Find("Btn Roll again").GetComponent<UnityEngine.UI.Button>().onClick.Invoke();
            Assert.AreEqual("Rolling", Phase);
            Assert.AreEqual(0, Rerolls[0]);
            Assert.AreEqual(1, Rerolls[1], "the bot still has its own");
            Assert.IsTrue(bar.gameObject.activeSelf);
            yield return Until(() => Phase == "Hopping", 3f, "the second roll counts, without another question");
            Assert.IsFalse(Asked);
            Assert.AreEqual(1, Shields[0], "the shield is still there");
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator TheShieldStopsOneSnake()
        {
            yield return Open(RoundMode.VsBot(BotLevel.Medium, 1, 1));
            var head = BeforeASnake(2);
            var score = Score;
            Call("Walk");
            yield return Until(() => Asked, 3f, "the player is asked before the snake bites");
            GameObject.Find("Btn Block it").GetComponent<UnityEngine.UI.Button>().onClick.Invoke();
            Assert.AreEqual(0, Shields[0]);
            yield return Until(() => (int)Get("turn") == 1, 4f, "then it is the next player's turn");
            Assert.AreEqual(head, Squares[0], "the token stayed on the snake's head");
            Assert.AreEqual(score + 10, Score, "two squares, as ever");

            // without a shield the next one gets them
            Call("StartTurn", 0);
            head = BeforeASnake(1);
            Call("Walk");
            yield return Until(() => Phase == "Swallow", 3f, "the shield is spent");
            yield return Until(() => Phase == "Pause" || Phase == "Roll", 4f, "down it goes");
            Assert.AreEqual(((int[])Get("jump"))[head], Squares[0]);
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator WhoeverDoesNotChooseMovesOnAndIsShielded()
        {
            yield return Open(RoundMode.VsBot(BotLevel.Medium, 1, 1));
            var head = BeforeASnake(1);
            var ask = game.GetType().GetMethod("Ask", Any);
            ask.Invoke(game, new[] { Enum.Parse(ask.GetParameters()[0].ParameterType, "Reroll") });
            Set("timer", 0.05f);
            yield return Until(() => Phase == "Choose" && Get("choice").ToString() == "Shield", 3f, "no answer: the roll stands");
            Assert.AreEqual(1, Rerolls[0], "and the re-roll is kept");
            Assert.AreEqual(head, Squares[0]);
            Set("timer", 0.05f);
            yield return Until(() => Shields[0] == 0, 3f, "no answer to a snake: the shield is used");
            Assert.AreEqual(head, Squares[0]);

            // choosing the slide keeps the shield
            yield return Until(() => (int)Get("turn") == 1, 4f, "next player");
            Shields[0] = 1;
            Call("StartTurn", 0);
            head = BeforeASnake(1);
            Rerolls[0] = 0;
            Call("Walk");
            yield return Until(() => Asked, 3f, "asked again");
            Call("Decide", false);
            Assert.AreEqual("Swallow", Phase);
            Assert.AreEqual(1, Shields[0]);
        }

        [UnityTest, Timeout(90000)]
        public IEnumerator APowerMatchPlaysToItsEnd()
        {
            GameResult? result = null;
            yield return Open(RoundMode.SamePhone(2, 1), r => result = r);
            var match = Get("match");
            match.GetType().GetProperty("TurnSeconds").SetValue(match, 0.1f);
            var timer = match.GetType().GetProperty("Timer").GetValue(match);
            timer.GetType().GetMethod("Start").Invoke(timer, new object[] { 0.1f });
            var asked = 0;
            Time.timeScale = 8f;
            for (var t = 0f; result == null; t += Time.unscaledDeltaTime)
            {
                Assert.Less(t, 70f, "somebody wins");
                if (Asked)
                {
                    asked++;
                    Call("Decide", asked % 3 == 0);
                }
                yield return null;
            }
            Assert.Greater(asked, 0);
            Assert.IsTrue(Shields.Concat(Rerolls).All(n => n == 0 || n == 1), "nobody used more than they had");
        }
    }
}
