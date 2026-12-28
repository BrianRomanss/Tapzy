using System;
using System.Collections;
using System.Collections.Generic;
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
    /// <summary>The Ludo screen: a card with its own dice for every player, captured tokens that run home, and emotes, also online.</summary>
    public class LudoTests
    {
        const BindingFlags Any = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;

        MiniGameBase game;

        object Get(string field) => game.GetType().GetField(field, Any).GetValue(game);
        void Set(string field, object value) => game.GetType().GetField(field, Any).SetValue(game, value);
        static object Get(object o, string field) => o.GetType().GetField(field, Any).GetValue(o);
        static void Set(object o, string field, object value) => o.GetType().GetField(field, Any).SetValue(o, value);
        string Phase => Get("phase").ToString();
        IList Bubbles => (IList)typeof(MiniGameBase).GetField("bubbles", Any).GetValue(game);
        object Base(string method, params object[] args) => typeof(MiniGameBase).GetMethod(method, Any).Invoke(game, args);

        void Send(int feeling)
        {
            var send = typeof(MiniGameBase).GetMethod("SendEmote", Any);
            send.Invoke(game, new[] { Enum.ToObject(send.GetParameters()[0].ParameterType, feeling) });
        }

        IEnumerator Open(RoundMode mode)
        {
            Round.Begin("ludo", 4242, mode, r => { }, () => { });
            SceneManager.LoadScene("Game_Ludo");
            yield return null;
            yield return null;
            game = UnityEngine.Object.FindFirstObjectByType<MiniGameBase>();
            Base("BeginPlay");
            yield return null;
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
            foreach (var art in new[] { "bg_ludo", "ludo_star", "ludo_arrow", "ludo_wedge", "ludo_token", "ludo_token_shine", "emote_bubble",
                         "emote_laugh", "emote_love", "emote_cool", "emote_wow", "emote_cry", "emote_angry" })
                Assert.IsTrue(Art.Has(art), art);
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator EveryPlayerHasACardWithTheirOwnDice()
        {
            for (var n = 2; n <= 4; n++)
            {
                yield return Open(RoundMode.SamePhone(n, 0));
                var cards = (Array)Get("seatCards");
                Assert.AreEqual(n, cards.Length);
                var dice = new HashSet<Vector2>();
                foreach (var card in cards)
                {
                    var die = (Vector2)Get(card, "die");
                    dice.Add(die);
                    Assert.Less(Mathf.Abs(die.x), 540f - 60f, "the dice is on the screen");
                    Assert.Greater(Mathf.Abs(die.y - 58f), 510f + 60f, "and beside the board, not on it");
                }
                Assert.AreEqual(n, dice.Count, "each has a place of their own");
                Round.Abandon();
            }
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator ACapturedTokenRunsBackBeforePlayGoesOn()
        {
            yield return Open(RoundMode.SamePhone(4, 0));
            var tokens = (IList)Get("tokens");
            var mine = tokens[1];
            var theirs = tokens[4];
            Set(mine, "progress", 33);
            Set(theirs, "progress", 20); // the same square, seen from the next corner
            yield return null;
            Set("dice", 3);
            Set("moving", mine);
            ((IList)Get("movable")).Clear();
            game.GetType().GetMethod("Land", Any).Invoke(game, null);

            Assert.AreEqual(-1, Get(theirs, "progress"), "by the rules it is back in its base at once");
            Assert.IsTrue((bool)Get(theirs, "running"), "on the screen it runs there");
            var from = (Vector2)Get(theirs, "pos");
            var frames = 0;
            var farthest = 0f;
            for (var t = 0f; (bool)Get(theirs, "running") && t < 5f; t += Time.deltaTime)
            {
                Assert.AreEqual("Wait", Phase, "the next roll waits until it is home");
                farthest = Mathf.Max(farthest, Vector2.Distance(from, (Vector2)Get(theirs, "pos")));
                frames++;
                yield return null;
            }
            Assert.IsFalse((bool)Get(theirs, "running"), "it arrives");
            Assert.Greater(frames, 5);
            Assert.Greater(farthest, 200f, "it covered some ground");
            var home = (Vector2)game.GetType().GetMethod("SlotPos", Any).Invoke(game, new object[] { 1, 0, -1 });
            Assert.Less(Vector2.Distance(home, (Vector2)Get(theirs, "pos")), 20f, "in its own base");
            for (var t = 0f; Phase == "Wait" && t < 3f; t += Time.deltaTime) yield return null;
            Assert.AreEqual("Roll", Phase);
            Assert.AreEqual(0, Get("turn"), "a capture rolls again");
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator EmotesPopUpOneAtATimeAndNeverRollTheDice()
        {
            yield return Open(RoundMode.VsBot(BotLevel.Easy, 1));
            Assert.AreEqual("Roll", Phase);
            Send(0);
            Assert.AreEqual(1, Bubbles.Count, "the player's emote shows");
            Assert.AreEqual(0, Get(Bubbles[0], "seat"));
            Send(1);
            Assert.AreEqual(1, Bubbles.Count, "the next one has to wait a moment");
            Assert.AreEqual("Laugh", Get(Bubbles[0], "feeling").ToString());

            var bar = (RectTransform)typeof(MiniGameBase).GetField("emoteBar", Any).GetValue(game);
            Assert.AreEqual(6, bar.GetComponentsInChildren<UnityEngine.UI.Button>().Length);
            foreach (RectTransform face in bar)
                if (face.GetComponent<UnityEngine.UI.Button>() != null)
                    Assert.IsTrue((bool)Base("OnEmoteBar", bar.anchoredPosition + face.anchoredPosition), "a tap on a face is not a tap on the dice");
            foreach (var card in (Array)Get("seatCards"))
                Assert.IsFalse((bool)Base("OnEmoteBar", Get(card, "die")), "a tap on the dice is");

            for (var t = 0f; t < 4.5f; t += Time.deltaTime) yield return null;
            Assert.AreEqual("Roll", Phase, "still waiting for the player to roll");
            Assert.AreEqual(0, Get("turn"));
            Send(2);
            Assert.IsTrue(Shows(0, "Cool"), "after a moment another can go out");
        }

        bool Shows(int seat, string feeling)
        {
            foreach (var b in Bubbles)
                if ((int)Get(b, "seat") == seat && Get(b, "feeling").ToString() == feeling) return true;
            return false;
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator EmotesCrossToTheOtherPhoneBesideTheMoves()
        {
            foreach (var me in new[] { 0, 1 })
            {
                MatchLink.End();
                MatchLink.Begin("test-match", me, new[] { "Asha", "Bilal" });
                var moves = 0;
                var sent = new List<int>();
                MatchLink.Sender = (seat, data, roll) => moves++;
                MatchLink.EmoteSender = sent.Add;
                yield return Open(RoundMode.OnlineMatch("test-match", me, 2, false));

                Assert.Less(((Vector2)Get(((Array)Get("seatCards")).GetValue(me), "die")).y, 0f, "each phone shows its own player at the bottom");
                Send(3);
                CollectionAssert.AreEqual(new[] { 3 }, sent);
                Assert.IsTrue(Shows(me, "Wow"), "and here at once");

                MatchLink.DeliverEmote(1 - me, 4);
                Assert.IsTrue(Shows(1 - me, "Cry"), "the other player's emote shows at their place");
                MatchLink.DeliverEmote(me, 5);
                MatchLink.DeliverEmote(1 - me, 6);
                MatchLink.DeliverEmote(1 - me, -1);
                Assert.AreEqual(2, Bubbles.Count, "nothing else does");
                Assert.IsTrue(Shows(1 - me, "Cry"));
                Assert.AreEqual(0, moves, "emotes stay out of the move log");
                Round.Abandon();
            }
        }
    }
}
