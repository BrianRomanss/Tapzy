using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using Tapzy.Contract;
using Tapzy.Core;
using Tapzy.GameKit;
using Tapzy.UI;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Tapzy.Tests
{
    /// <summary>What all games share: the VS intro, the clock, one message at a time, the teaching hand and the pause menu.</summary>
    public class GameScreenTests
    {
        const BindingFlags Any = BindingFlags.NonPublic | BindingFlags.Instance;
        const int Ready = 0, Playing = 1;
        MiniGameBase game;

        IEnumerator Open(string id, RoundMode mode)
        {
            var def = Resources.Load<GameCatalogue>(GameCatalogue.ResourcePath).Find(id);
            Round.PlayerName = "Tester";
            Round.Begin(id, 7, mode, r => { }, () => { });
            SceneManager.LoadScene(def.sceneName);
            yield return null;
            yield return null;
            game = Object.FindFirstObjectByType<MiniGameBase>();
            Assert.IsNotNull(game, def.sceneName + " has its game");
        }

        object Get(string field) => typeof(MiniGameBase).GetField(field, Any).GetValue(game);
        object Call(string method, params object[] args) => typeof(MiniGameBase).GetMethod(method, Any).Invoke(game, args);
        int State => (int)Get("state");

        /// <summary>Straight into the round, as if the player had tapped through the first screen.</summary>
        void Begin()
        {
            Call("Build", 0); // solo games wait for a variant
            Call("BeginPlay");
        }

        [UnityTest, Timeout(90000)]
        public IEnumerator TheIntroShowsEveryoneAndStartsTheMatchByItself()
        {
            foreach (var (id, mode, seats) in new[]
            {
                ("carrom", RoundMode.VsBot(BotLevel.Easy), 2), ("snakes_ladders", RoundMode.VsBot(BotLevel.Medium, 2), 3), ("ludo", RoundMode.SamePhone(4), 4)
            })
            {
                yield return Open(id, mode);
                Assert.AreEqual(Ready, State, id + " opens on the intro");
                var faces = (Sprite[])Get("seatFaces");
                Assert.AreEqual(seats, faces.Length);
                Assert.IsTrue(faces.All(f => f != null), id + ": everyone has a face");
                Assert.AreEqual(seats, faces.Distinct().Count(), id + ": nobody shares a face");
                if (mode.play != GameMode.PassAndPlay) Assert.AreEqual(Faces.For("Tester"), faces[0], "the player keeps the face they have in the hub");
                for (var p = 0; p < seats; p++) Assert.IsNotNull(GameObject.Find("Side " + p), id + " shows seat " + p);
                for (var t = 0f; State != Playing; t += Time.unscaledDeltaTime)
                {
                    Assert.Less(t, 6f, id + " starts by itself");
                    yield return null;
                }
                yield return null;
                Assert.IsNull(GameObject.Find("Overlay"), id + ": the intro is gone");
                Round.Abandon();
            }
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator LongClocksReadInMinutes()
        {
            yield return Open("carrom", RoundMode.VsBot(BotLevel.Easy));
            string Clock(int seconds) => (string)Call("ClockText", seconds);
            Assert.AreEqual("4:57", Clock(297));
            Assert.AreEqual("1:00", Clock(60));
            Assert.AreEqual("0:09", Clock(9));
            StringAssert.IsMatch("^[45]:[0-9][0-9]$", ((Text)Get("timeText")).text);
            Round.Abandon();
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator OnlyOneMessageShowsAtATime()
        {
            yield return Open("blade_spin", RoundMode.Solo);
            Begin();
            yield return new WaitForSecondsRealtime(1.2f); // "GO!" has gone
            // everything at once: the worst moment a game can have
            Call("Say", "first word", Vector2.zero, Color.white, 80, 0.9f, false);
            Call("Banner", "BANNER ONE", BannerKind.Info, null, 200f, 0.6f, false);
            Call("Toast", "a toast", -760f, 0.8f);
            Call("Say", "must see", new Vector2(0f, 100f), Color.white, 80, 0.9f, true);
            Call("Banner", "BANNER TWO", BannerKind.Foul, "why", 0f, 0.6f, false);
            var seen = new List<string>();
            for (var t = 0f; t < 8f; t += Time.unscaledDeltaTime)
            {
                var layer = GameObject.Find("Pops").transform;
                var shown = new List<string>();
                foreach (Transform c in layer)
                    if (!c.gameObject.activeSelf) continue; // already gone, only not cleared away yet
                    else if (c.name == "Word") shown.Add(c.GetComponent<Text>().text);
                    else if (c.name == "Banner") shown.Add(c.GetComponentInChildren<Text>().text);
                Assert.LessOrEqual(shown.Count, 1, "at once: " + string.Join(", ", shown));
                var toast = (RectTransform)Get("toast");
                if (toast != null) shown.Add(toast.GetComponentInChildren<Text>().text);
                foreach (var s in shown)
                    if (!seen.Contains(s)) seen.Add(s);
                if (seen.Contains("a toast") && seen.Contains("must see")) break;
                yield return null;
            }
            CollectionAssert.IsSubsetOf(new[] { "BANNER ONE", "BANNER TWO", "must see", "a toast" }, seen, "nothing important is lost: " + string.Join(", ", seen));
            Assert.Greater(seen.IndexOf("must see"), seen.IndexOf("BANNER TWO"), "words wait for the banners");
            Round.Abandon();
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator TheHandTeachesEveryGameUntilItIsLearned()
        {
            foreach (var g in Resources.Load<GameCatalogue>(GameCatalogue.ResourcePath).games)
            {
                var key = "tapzy_taught_" + g.id;
                var before = PlayerPrefs.GetInt(key, 0);
                PlayerPrefs.SetInt(key, 0);
                try
                {
                    yield return Open(g.id, g.IsBoard ? RoundMode.VsBot(BotLevel.Easy) : RoundMode.Solo);
                    Begin();
                    bool Showing() => Get("coach") is RectTransform c && c != null && c.gameObject.activeSelf;
                    for (var t = 0f; !Showing(); t += Time.unscaledDeltaTime)
                    {
                        Assert.Less(t, 12f, g.id + ": the hand appears");
                        Assert.AreEqual(Playing, State, g.id + " is still going");
                        yield return null;
                    }
                    yield return new WaitForSecondsRealtime(0.6f);
                    if (Get("hand") is RectTransform hand)
                    {
                        Assert.Less(Mathf.Abs(hand.anchoredPosition.x), 540f, g.id + ": the hand is on the screen");
                        Assert.Less(Mathf.Abs(hand.anchoredPosition.y), 960f, g.id + ": the hand is on the screen");
                    }
                    Assert.IsNotEmpty(((Text)Get("coachText")).text, g.id + " says what to do");
                    Call("Learned", 0);
                    Call("Learned", 0);
                    Assert.AreEqual(2, PlayerPrefs.GetInt(key), g.id + " remembers");
                    yield return new WaitForSecondsRealtime(0.5f);
                    Assert.IsFalse(Showing(), g.id + ": the hand leaves");
                    yield return new WaitForSecondsRealtime(1f);
                    Assert.IsFalse(Showing(), g.id + ": and stays away");
                }
                finally
                {
                    PlayerPrefs.SetInt(key, before);
                    Round.Abandon();
                }
            }
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator ThePauseMenuHasTheHubsSwitches()
        {
            bool sound = Sfx.Enabled, music = Music.Enabled, haptics = Haptics.Enabled;
            yield return Open("pool", RoundMode.VsBot(BotLevel.Easy));
            try
            {
                Begin();
                yield return null;
                Call("TogglePause");
                yield return null;
                foreach (var (label, value) in new (string, System.Func<bool>)[] { ("Sound", () => Sfx.Enabled), ("Music", () => Music.Enabled), ("Vibration", () => Haptics.Enabled) })
                {
                    var before = value();
                    GameObject.Find("Switch " + label).GetComponent<Button>().onClick.Invoke();
                    Assert.AreEqual(!before, value(), label);
                }
                GameObject.Find("Btn Resume").GetComponent<Button>().onClick.Invoke();
                yield return null;
                Assert.IsNull(GameObject.Find("Overlay"));
                Assert.AreEqual(false, Get("paused"));
            }
            finally
            {
                Sfx.Enabled = sound;
                Music.Enabled = music;
                Haptics.Enabled = haptics;
                Round.Abandon();
            }
        }
    }
}
