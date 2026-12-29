using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using Tapzy.Contract;
using Tapzy.GameKit;
using Tapzy.Games.BladeSpin;
using Tapzy.UI;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Tapzy.Tests
{
    /// <summary>Blade Spin: six bosses that each turn their own way, and what the stages after 10 add.</summary>
    public class BladeSpinTests
    {
        const BindingFlags Any = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static;
        const float Dt = 1f / 60f;

        MiniGameBase game;

        T Get<T>(string field) => (T)game.GetType().GetField(field, Any).GetValue(game);
        void Set(string field, object value) => game.GetType().GetField(field, Any).SetValue(game, value);
        object Call(string method, params object[] args) => game.GetType().GetMethod(method, Any).Invoke(game, args);
        string Phase => game.GetType().GetField("phase", Any).GetValue(game).ToString();
        static float AngleOf(object thing) => (float)thing.GetType().GetField("angle", Any).GetValue(thing);
        IEnumerable<object> List(string field) => ((IEnumerable)game.GetType().GetField(field, Any).GetValue(game)).Cast<object>();

        /// <summary>The game, built but not running: the test moves it by hand.</summary>
        IEnumerator Open()
        {
            Round.Begin("blade_spin", 777, RoundMode.Solo, r => { }, () => { });
            SceneManager.LoadScene("Game_BladeSpin");
            yield return null;
            yield return null;
            game = UnityEngine.Object.FindFirstObjectByType<MiniGameBase>();
            typeof(MiniGameBase).GetMethod("Build", Any).Invoke(game, new object[] { 0 });
        }

        /// <summary>A stage with the next blade ready in the hand.</summary>
        void Stage(int n, int thrown = 0)
        {
            Call("DevStage", n, thrown);
            for (var i = 0; i < 60 && Phase != "Idle"; i++) Call("OnTick", Dt);
            Assert.AreEqual("Idle", Phase);
        }

        /// <summary>The blade in the hand arrives at this place on the log.</summary>
        void LandAt(float angle)
        {
            Set("rot", Mathf.Repeat(-90f - angle, 360f));
            Call("Impact");
        }

        [TearDown]
        public void Close()
        {
            Time.timeScale = 1f;
            if (Round.Active) Round.Abandon();
        }

        [Test]
        public void ArtIsThere()
        {
            for (var i = 1; i <= 6; i++)
            {
                Assert.IsTrue(Art.Has("blade_boss_" + i), "boss " + i);
                Assert.IsTrue(Art.Has("blade_boss_" + i + "_hurt"), "boss " + i + " hurt");
            }
            foreach (var art in new[] { "blade_cracks_1", "blade_cracks_2", "blade_plate", "blade_thorn", "blade_guard" }) Assert.IsTrue(Art.Has(art), art);
        }

        // ----- how the logs turn -----

        /// <summary>Speeds over some seconds, a blade landing every now and then.</summary>
        static List<float> Speeds(Turn turn, float seconds, float hitEvery = 0f, int seed = 5)
        {
            var log = new LogMotion(turn, 200f, false, new System.Random(seed));
            var all = new List<float>();
            for (var t = 0f; t < seconds; t += Dt) all.Add(log.Step(Dt, hitEvery > 0f ? Mathf.Min(12, (int)(t / hitEvery)) : 0, 12));
            return all;
        }

        [Test]
        public void EachBossTurnsItsOwnWay()
        {
            var windUp = Speeds(Turn.WindUp, 12f).Skip(60).ToList();
            Assert.IsTrue(windUp.All(v => v > 0f), "the Grinder never turns back");
            Assert.Greater(windUp.Max(), windUp.Min() * 3f, "it winds up and brakes");

            var rock = Speeds(Turn.Rock, 12f);
            Assert.IsTrue(rock.Any(v => v > 150f) && rock.Any(v => v < -150f), "Old Knotty rocks both ways");

            var ticks = Speeds(Turn.Ticks, 20f);
            Assert.Greater(ticks.Count(v => Mathf.Abs(v) < 1f) / (float)ticks.Count, 0.5f, "Sawtooth rests more than it jumps");
            Assert.Greater(ticks.Max(v => Mathf.Abs(v)), 200f);

            var stump = new LogMotion(Turn.TurnsOnHit, 200f, false, new System.Random(5));
            for (var hit = 0; hit < 6; hit++)
            {
                for (var i = 0; i < 40; i++) stump.Step(Dt, hit, 12);
                Assert.AreEqual(hit % 2 == 0 ? 1f : -1f, Mathf.Sign(stump.Spin), "the Stump after hit " + hit);
            }

            var iron = Speeds(Turn.Faster, 13f, 1f);
            Assert.Greater(iron.Last(), iron[50] * 2f, "Iron Bark ends more than twice as fast as it began");

            var king = new LogMotion(Turn.EveryTrick, 200f, false, new System.Random(5));
            var tricks = new HashSet<Turn>();
            for (var hit = 0; hit < 12; hit++)
                for (var i = 0; i < 30; i++)
                {
                    king.Step(Dt, hit, 12);
                    tricks.Add(king.Now);
                }
            Assert.AreEqual(4, tricks.Count, "a new trick after every three blades");
            Assert.IsFalse(tricks.Contains(Turn.EveryTrick));
        }

        /// <summary>However a log turns, all of its rim comes past the blade, so no stage can become impossible.</summary>
        [Test]
        public void EveryPartOfTheRimComesRound([Values] Turn turn)
        {
            for (var seed = 0; seed < 10; seed++)
            {
                var seen = new bool[36];
                var rot = 0f;
                foreach (var v in Speeds(turn, 40f, 3f, seed))
                {
                    rot = Mathf.Repeat(rot + v * Dt, 360f);
                    seen[Mathf.Min(35, (int)(rot / 10f))] = true;
                }
                Assert.IsTrue(seen.All(x => x), turn + " seed " + seed);
            }
        }

        /// <summary>
        /// The first two bosses pay a diamond each, so how often they are beaten must stay where it was with the old shared
        /// movement: about 25 % and 13 % for this simple player, who aims at a gap by the speed it saw a moment ago.
        /// </summary>
        [TestCase(Turn.WindUp, 5, 8, 185f, 0.20f, 0.31f)]
        [TestCase(Turn.Rock, 10, 9, 260f, 0.08f, 0.18f)]
        public void PayingBossesStayAsHardAsBefore(Turn turn, int stage, int quota, float speed, float low, float high)
        {
            const int runs = 3000;
            var rng = new System.Random(stage);
            var won = Enumerable.Range(0, runs).Count(_ => Beats(turn, stage, quota, speed, rng));
            Debug.Log($"{turn}: beaten {100f * won / runs:0.0} %");
            Assert.That(won / (float)runs, Is.InRange(low, high));
        }

        static bool Beats(Turn turn, int stage, int quota, float speed, System.Random rng)
        {
            const float look = 0.15f, flight = 0.158f, gap = 9f, patience = 1.6f, shake = 0.035f;
            float Between(float a, float b) => a + (float)rng.NextDouble() * (b - a);
            var blades = new List<float>();
            for (var i = rng.Next(1, (quota >= 9 ? 2 : 3) + 1); i > 0; i--)
                for (var tries = 0; tries < 30; tries++)
                {
                    var a = Between(-180f, 180f);
                    if (blades.Any(b => Mathf.Abs(Mathf.DeltaAngle(a, b)) < gap * 2f)) continue;
                    blades.Add(a);
                    break;
                }
            var log = new LogMotion(turn, Mathf.Clamp(speed + Between(-15f, 15f), 110f, 260f), rng.NextDouble() < 0.5, rng);
            var past = new List<Vector2>();
            float rot = Between(0f, 360f), lands = -1f, ready = 0.3f, waited = 0f;
            var hits = 0;
            for (var t = Dt; t < 90f; t += Dt)
            {
                var v = log.Step(Dt, hits, quota);
                rot += v * Dt;
                past.Add(new Vector2(rot, v));
                if (lands >= 0f)
                {
                    if (t < lands) continue;
                    if (blades.Any(b => Mathf.Abs(Mathf.DeltaAngle(-90f - rot, b)) < gap)) return false;
                    blades.Add(-90f - rot);
                    if (++hits == quota) return true;
                    lands = -1f;
                    ready = t + 0.2f + Between(0.05f, 0.25f);
                    waited = 0f;
                    continue;
                }
                var seen = past.Count - 1 - Mathf.RoundToInt(look / Dt);
                if (t < ready || seen < 0) continue;
                waited += Dt;
                var aim = -90f - (past[seen].x + past[seen].y * (look + flight));
                var room = blades.Min(b => Mathf.Abs(Mathf.DeltaAngle(aim, b))) - gap;
                var sorted = blades.Select(b => Mathf.Repeat(b, 360f)).OrderBy(b => b).ToList();
                var widest = sorted.Count == 1 ? 360f : Enumerable.Range(0, sorted.Count).Max(i => Mathf.Repeat(sorted[(i + 1) % sorted.Count] - sorted[i], 360f));
                if (room < Mathf.Min(31f, Mathf.Max(0f, widest * 0.5f - gap)) * Mathf.Max(0.25f, 0.8f - 0.35f * waited / patience)) continue;
                var error = shake * Mathf.Sqrt(-2f * Mathf.Log(1f - (float)rng.NextDouble())) * Mathf.Cos(Between(0f, Mathf.PI * 2f));
                lands = t + Mathf.Max(0.05f, flight + error);
            }
            return false;
        }

        // ----- the bosses in the game -----

        [UnityTest, Timeout(60000)]
        public IEnumerator EveryBossHasItsOwnFaceAndHealth()
        {
            yield return Open();
            var turns = new HashSet<Turn>();
            for (var i = 0; i < 6; i++)
            {
                Stage(5 * (i + 1));
                var face = Get<Image>("face");
                Assert.AreEqual("blade_boss_" + (i + 1), face.sprite.name);
                turns.Add(Get<LogMotion>("motion").Kind);
                Assert.IsTrue(Get<RectTransform>("bossRow").gameObject.activeSelf && !Get<RectTransform>("stageRow").gameObject.activeSelf, "its health instead of the stage dots");

                var spot = Enumerable.Range(0, 360).Select(a => (float)a).First(a => (bool)Call("Free", a, 20f));
                LandAt(spot);
                Assert.AreEqual("blade_boss_" + (i + 1) + "_hurt", face.sprite.name, "it feels the hit");
                for (var k = 0; k < 40; k++) Call("OnTick", Dt);
                Assert.AreEqual("blade_boss_" + (i + 1), face.sprite.name, "and is angry again");
                Assert.AreEqual(400f * (1f - 1f / Get<int>("quota")), Get<Image>("health").GetSize().x, 1f);
            }
            Assert.AreEqual(6, turns.Count, "six different movements");

            Stage(35);
            Assert.AreEqual("The Grinder 2", Get<string>("bossName"), "after the king they come back");
            Stage(6);
            Assert.IsTrue(Get<RectTransform>("stageRow").gameObject.activeSelf && !Get<RectTransform>("bossRow").gameObject.activeSelf);
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator LogsCrackAsTheyFill()
        {
            yield return Open();
            var cracks = Get<Image[]>("cracks");
            Stage(4);
            Assert.IsFalse(cracks[0].gameObject.activeSelf || cracks[1].gameObject.activeSelf);
            var quota = Get<int>("quota");
            Stage(4, Mathf.CeilToInt(quota * 0.5f));
            Assert.IsTrue(cracks[0].gameObject.activeSelf && !cracks[1].gameObject.activeSelf);
            Stage(4, quota - 1);
            Assert.IsTrue(!cracks[0].gameObject.activeSelf && cracks[1].gameObject.activeSelf);
        }

        // ----- what the later stages add -----

        [UnityTest, Timeout(60000)]
        public IEnumerator TwistsComeAfterStageTen()
        {
            yield return Open();
            for (var n = 1; n < 60; n++)
            {
                var extras = Call("ExtrasOf", n).ToString();
                var want = n % 5 == 0 ? (n / 5 - 1) % 6 == 4 ? "Plate" : "None" : n <= 10 ? "None" : n < 15 ? "Plate" : n < 20 ? "Thorns" : n < 25 ? "Guard" : null;
                if (want != null) Assert.AreEqual(want, extras, "stage " + n);
                else Assert.AreEqual(2, extras.Split(',').Length, "stage " + n + " has two: " + extras);
            }

            // whatever the stage puts on the log itself keeps clear of the iron and the thorns
            for (var i = 0; i < 80; i++)
            {
                Call("DevStage", 11 + i % 19, 0);
                foreach (var a in Get<List<float>>("angles").Concat(List("apples").Select(AngleOf)))
                {
                    Assert.IsFalse((bool)Call("OnPlate", a, 10f), "on the plate");
                    Assert.IsFalse((bool)Call("NearThorn", a, 10f), "on a thorn");
                }
                foreach (var t in List("thorns")) Assert.IsFalse((bool)Call("OnPlate", AngleOf(t), 10f), "a thorn under the plate");
                if (i % 10 == 9) yield return null;
            }
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator IronStopsABlade()
        {
            yield return Open();
            Stage(11);
            var middle = Get<float>("plateAngle");
            Get<List<float>>("angles").Clear(); // only the plate is in question
            LandAt(middle + 25f);
            Assert.AreEqual("Rearm", Phase, "beside the plate is fine");

            Stage(11);
            Get<List<float>>("angles").Clear();
            LandAt(Get<float>("plateAngle") + 19f);
            Assert.AreEqual("Bounce", Phase, "the edge of the plate ends the run");
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator ThornsStopABladeOnlyWhileTheyAreOut()
        {
            yield return Open();
            Stage(16);
            Assert.AreEqual(3, List("thorns").Count());
            Get<List<float>>("angles").Clear();
            Set("thornOut", 0f);
            LandAt(AngleOf(List("thorns").First()));
            Assert.AreEqual("Rearm", Phase, "a hidden thorn does nothing");
            Assert.AreEqual(2, List("thorns").Count(), "and is broken by the blade");

            Stage(16);
            Get<List<float>>("angles").Clear();
            Set("thornOut", 1f);
            LandAt(AngleOf(List("thorns").First()));
            Assert.AreEqual("Bounce", Phase);

            // out and in again, all by themselves
            Stage(16);
            var wasOut = false;
            var wasIn = false;
            for (var t = 0f; t < 3f; t += Dt)
            {
                Call("TickExtras", Dt);
                wasOut |= Get<float>("thornOut") > 0.99f;
                wasIn |= Get<float>("thornOut") < 0.01f;
            }
            Assert.IsTrue(wasOut && wasIn);
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator TheGuardStopsABladeOnlyWhenItIsInTheWay()
        {
            yield return Open();
            Stage(21);
            Set("dropIn", 0f);
            Call("Spin", 0f);
            var line = 330f - 384f;
            Set("guardClock", 0f); // right below the log
            Call("PlaceGuard");
            Assert.IsTrue((bool)Call("GuardStops", line - 30f, line + 30f));
            Assert.IsFalse((bool)Call("GuardStops", line - 90f, line - 30f), "not there yet");
            Assert.IsFalse((bool)Call("GuardStops", line + 30f, line + 90f), "already past");

            var clear = 0;
            const int steps = 600;
            for (var i = 0; i < steps; i++)
            {
                Call("TickExtras", Dt);
                if (!(bool)Call("GuardStops", line - 30f, line + 30f)) clear++;
            }
            Assert.That(clear / (float)steps, Is.InRange(0.75f, 0.95f), "most of the time the way is free");
        }

        /// <summary>A late stage plays through to the next one, with nothing of the old log left behind.</summary>
        [UnityTest, Timeout(60000)]
        public IEnumerator ALateStageEndsCleanly()
        {
            yield return Open();
            foreach (var n in new[] { 11, 16, 21, 25, 26 })
            {
                Stage(n, 2);
                Call("ClearStage");
                Assert.AreEqual(0, List("thorns").Count());
                Assert.IsTrue(Get<Image>("plate") == null && Get<Image>("guard") == null);
                for (var i = 0; i < 200; i++) Call("OnTick", Dt);
                yield return null;
                Assert.AreEqual(n + 1, Get<int>("stage"));
                var wants = Call("ExtrasOf", n + 1) != null ? game.GetType().GetField("extras", Any).GetValue(game).ToString() : "";
                Assert.AreEqual(wants.Contains("Plate") ? 1 : 0, UnityEngine.Object.FindObjectsByType<Image>(FindObjectsSortMode.None).Count(x => x.name == "Plate" && x.transform.parent == (Transform)Get<RectTransform>("target")));
                Assert.AreEqual(wants.Contains("Guard") ? 1 : 0, UnityEngine.Object.FindObjectsByType<Image>(FindObjectsSortMode.None).Count(x => x.name == "Guard"));
            }
        }
    }
}
