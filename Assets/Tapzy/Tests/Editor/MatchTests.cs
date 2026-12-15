using System.Collections.Generic;
using NUnit.Framework;
using Tapzy.Contract;
using Tapzy.GameKit;
using Tapzy.GameKit.Match;

namespace Tapzy.Tests
{
    /// <summary>The shared match framework (turns, timer, seats) and the bot difficulty presets.</summary>
    public class MatchTests
    {
        static Bot TestBot(BotLevel level = BotLevel.Medium) => new Bot("Bolt", BotPreset.For(level));

        static BotPlayer<int> FixedBot(int move, float think = 0.5f) =>
            new BotPlayer<int>(TestBot(), _ => move, _ => think);

        // ---------- turns ----------

        [Test]
        public void LocalPlayerMovesOnlyOnTheirTurn()
        {
            var you = new LocalPlayer<int>("You");
            var bot = FixedBot(7);
            var moves = new List<(int seat, int move)>();
            var m = new TurnManager<int>(new ITurnPlayer<int>[] { you, bot }, (s, mv) => moves.Add((s, mv)));

            m.Start();
            Assert.IsTrue(you.MyTurn);
            Assert.IsTrue(you.Submit(3));
            Assert.IsFalse(you.Submit(4), "one move per turn");
            Assert.AreEqual(1, moves.Count);
            Assert.AreEqual((0, 3), moves[0]);

            m.Next();
            Assert.AreEqual(1, m.Current);
            Assert.IsFalse(you.Submit(5), "not your turn");
            Assert.AreEqual(1, moves.Count);
        }

        [Test]
        public void BotWaitsItsThinkTimeThenMoves()
        {
            var you = new LocalPlayer<int>("You");
            var moves = new List<(int seat, int move)>();
            var m = new TurnManager<int>(new ITurnPlayer<int>[] { you, FixedBot(9, 0.5f) }, (s, mv) => moves.Add((s, mv)));

            m.Start(1);
            m.Tick(0.3f);
            Assert.AreEqual(0, moves.Count, "still thinking");
            m.Tick(0.3f);
            Assert.AreEqual(1, moves.Count);
            Assert.AreEqual((1, 9), moves[0]);
            Assert.IsFalse(m.WaitingForMove);
        }

        [Test]
        public void BotDecidesWhenItMovesNotWhenTheTurnStarts()
        {
            var board = 1;
            var bot = new BotPlayer<int>(TestBot(), _ => board * 10, _ => 0.5f);
            var got = -1;
            var m = new TurnManager<int>(new ITurnPlayer<int>[] { bot }, (s, mv) => got = mv);
            m.Start();
            board = 2;
            m.Tick(1f);
            Assert.AreEqual(20, got);
        }

        [Test]
        public void AgainGivesTheSameSeatAnExtraTurn()
        {
            var you = new LocalPlayer<int>("You");
            var m = new TurnManager<int>(new ITurnPlayer<int>[] { you, FixedBot(1) }, (s, mv) => { });
            Turn<int> started = null;
            m.TurnStarted += t => started = t;

            m.Start();
            you.Submit(6);
            m.Again();
            Assert.AreEqual(0, m.Current);
            Assert.IsTrue(started.Again);
            Assert.AreEqual(2, started.Number);
            Assert.IsTrue(you.MyTurn);
        }

        [Test]
        public void TimeoutWithNoHandlerPassesTheTurn()
        {
            var you = new LocalPlayer<int>("You");
            var moved = false;
            var m = new TurnManager<int>(new ITurnPlayer<int>[] { you, FixedBot(1) }, (s, mv) => moved = true, 10f);

            m.Start();
            m.Tick(9.9f);
            Assert.AreEqual(0, m.Current);
            m.Tick(0.2f);
            Assert.AreEqual(1, m.Current, "time up passes to the bot");
            Assert.IsFalse(moved);
            Assert.IsFalse(you.MyTurn);
            Assert.AreEqual(1, m.MissedTurns(0));
        }

        [Test]
        public void TimeoutHandlerCanPlayAnAutomaticMove()
        {
            var you = new LocalPlayer<int>("You");
            var moves = new List<int>();
            var m = new TurnManager<int>(new ITurnPlayer<int>[] { you, FixedBot(1) }, (s, mv) => moves.Add(mv), 10f);
            m.TimedOut += seat => m.CurrentTurn.Submit(42);

            m.Start();
            m.Tick(11f);
            CollectionAssert.AreEqual(new[] { 42 }, moves);
            Assert.AreEqual(0, m.Current, "the game decides who goes next after the auto-move");
            Assert.AreEqual(1, m.MissedTurns(0), "an auto-move is still a missed turn");

            m.Next();
            m.Tick(1f); // the bot moves
            m.Next();
            you.Submit(5);
            Assert.AreEqual(0, m.MissedTurns(0), "a real move resets the count");
        }

        [Test]
        public void TimerWarnsOnEachOfTheLastFiveSeconds()
        {
            var t = new TurnTimer();
            var ticks = new List<int>();
            t.WarningTick += ticks.Add;
            t.Start(8f);
            var expired = 0;
            for (var i = 0; i < 100; i++) if (t.Tick(0.1f)) expired++;
            CollectionAssert.AreEqual(new[] { 5, 4, 3, 2, 1 }, ticks);
            Assert.AreEqual(1, expired);
            Assert.AreEqual(0f, t.Fraction);
        }

        [Test]
        public void NoClockMeansNoTimeout()
        {
            var you = new LocalPlayer<int>("You");
            var m = new TurnManager<int>(new ITurnPlayer<int>[] { you, FixedBot(1) }, (s, mv) => { });
            m.Start();
            m.Tick(1000f);
            Assert.AreEqual(0, m.Current);
            Assert.IsTrue(you.MyTurn);
        }

        [Test]
        public void StopDropsAPendingBotMove()
        {
            var moved = false;
            var m = new TurnManager<int>(new ITurnPlayer<int>[] { FixedBot(1, 0.5f) }, (s, mv) => moved = true);
            m.Start();
            m.Stop();
            m.Tick(1f);
            Assert.IsFalse(moved);
            Assert.IsTrue(m.Over);
        }

        [Test]
        public void RemoteMoveArrivesThroughDeliver()
        {
            var you = new LocalPlayer<int>("You");
            var them = new RemotePlayer<int>("Player 2");
            var moves = new List<(int seat, int move)>();
            var m = new TurnManager<int>(new ITurnPlayer<int>[] { you, them }, (s, mv) => moves.Add((s, mv)));

            Assert.IsFalse(them.Deliver(1), "not their turn yet");
            m.Start(1);
            Assert.IsTrue(them.Waiting);
            Assert.IsTrue(them.Deliver(8));
            Assert.AreEqual((1, 8), moves[0]);
        }

        [Test]
        public void BotTakesOverAfterThreeMissedRemoteTurns()
        {
            var you = new LocalPlayer<int>("You");
            var them = new RemotePlayer<int>("Player 2");
            var m = new TurnManager<int>(new ITurnPlayer<int>[] { you, them }, (s, mv) => { }, 10f);
            m.Takeover = seat => FixedBot(2);

            m.Start();
            for (var i = 0; i < TurnManager<int>.MaxMissedTurns; i++)
            {
                you.Submit(1);
                m.Next();
                Assert.AreEqual(SeatKind.Remote, m[1].Kind);
                m.Tick(11f); // remote lets the clock run out; the turn passes back to seat 0
            }
            Assert.AreEqual(SeatKind.Bot, m[1].Kind);
            StringAssert.EndsWith("(CPU)", m[1].Name, "a bot that takes over is labelled as a bot");
        }

        [Test]
        public void PassAndPlayAsksForAHandOffBetweenPeople()
        {
            var seats = Seats.For<int>(RoundMode.SamePhone(), 2, new System.Random(1), _ => 0);
            var m = new TurnManager<int>(seats, (s, mv) => { });

            m.Start();
            Assert.IsFalse(m.NeedsHandOff, "the first player already holds the phone");
            ((LocalPlayer<int>)seats[0]).Submit(1);
            m.Next();
            Assert.IsTrue(m.NeedsHandOff);
            ((LocalPlayer<int>)seats[1]).Submit(1);
            m.Again();
            Assert.IsFalse(m.NeedsHandOff, "an extra turn stays in the same hands");
        }

        [Test]
        public void VsBotNeverAsksForAHandOff()
        {
            var seats = Seats.For<int>(RoundMode.VsBot(BotLevel.Hard, 3), 4, new System.Random(1), _ => 0);
            var m = new TurnManager<int>(seats, (s, mv) => { });
            m.Start();
            for (var i = 0; i < 4; i++) { m.Next(); Assert.IsFalse(m.NeedsHandOff); }
        }

        // ---------- seats ----------

        [Test]
        public void SeatsFollowTheMode()
        {
            var rng = new System.Random(5);
            var bot = Seats.For<int>(RoundMode.VsBot(BotLevel.Easy, 3), 4, rng, _ => 0);
            Assert.AreEqual(SeatKind.Local, bot[0].Kind);
            Assert.AreEqual("You", bot[0].Name);
            var names = new HashSet<string>();
            for (var i = 1; i < 4; i++)
            {
                Assert.AreEqual(SeatKind.Bot, bot[i].Kind);
                StringAssert.EndsWith("(CPU)", bot[i].Name);
                Assert.AreEqual(BotLevel.Easy, ((BotPlayer<int>)bot[i]).Bot.Level);
                names.Add(bot[i].Name);
            }
            Assert.AreEqual(3, names.Count, "bots have different names");

            var same = Seats.For<int>(RoundMode.SamePhone(), 3, rng, _ => 0);
            foreach (var s in same) Assert.AreEqual(SeatKind.Local, s.Kind);
            Assert.AreEqual("Player 3", same[2].Name);

            var online = Seats.For<int>(new RoundMode { play = GameMode.Online, matchId = "m1" }, 2, rng, _ => 0);
            Assert.AreEqual(SeatKind.Remote, online[1].Kind);
            Assert.IsFalse(online[1].Name.Contains("CPU"));
        }

        // ---------- presets ----------

        [Test]
        public void PresetsGetStrongerWithLevel()
        {
            var e = BotPreset.Easy;
            var m = BotPreset.Medium;
            var h = BotPreset.Hard;
            Assert.Less(e.Skill, m.Skill);
            Assert.Less(m.Skill, h.Skill);
            Assert.Greater(e.AimNoiseDegrees, m.AimNoiseDegrees);
            Assert.Greater(m.AimNoiseDegrees, h.AimNoiseDegrees);
            Assert.Greater(e.RandomMoveChance, m.RandomMoveChance);
            Assert.Greater(m.RandomMoveChance, h.RandomMoveChance);
            Assert.AreEqual(1f, e.RandomMoveChance, "Easy picks randomly among legal moves (GDD, Ludo)");
            Assert.IsTrue(h.BanksShots, "Hard can bank off the walls (GDD, Carrom)");
            Assert.IsFalse(e.BanksShots);
        }

        [Test]
        public void SameLevelSameSkillNoRandomSpread()
        {
            for (var seed = 0; seed < 20; seed++)
            {
                var bots = Bots.ForLevel(new System.Random(seed), 3, BotLevel.Medium, 0.25f, 0.75f);
                foreach (var b in bots) Assert.AreEqual(0.5f, b.Skill, 1e-5f, "Medium sits mid-range every time");
            }
            Assert.AreEqual(0.25f, Bots.ForLevel(new System.Random(1), 1, BotLevel.Easy, 0.25f, 0.75f)[0].Skill, 1e-5f);
            Assert.AreEqual(0.75f, Bots.ForLevel(new System.Random(1), 1, BotLevel.Hard, 0.25f, 0.75f)[0].Skill, 1e-5f);
        }

        [Test]
        public void AimErrorStaysInsideThePresetSpread()
        {
            var rng = new System.Random(3);
            foreach (var level in new[] { BotLevel.Easy, BotLevel.Medium, BotLevel.Hard })
            {
                var b = TestBot(level);
                for (var i = 0; i < 200; i++)
                    Assert.LessOrEqual(System.Math.Abs(b.AimError(rng)), b.Preset.AimNoiseDegrees);
            }
        }

        [Test]
        public void EasyBotAlwaysPicksRandomHardRarely()
        {
            var rng = new System.Random(11);
            var easy = TestBot(BotLevel.Easy);
            var hard = TestBot(BotLevel.Hard);
            var hardRandom = 0;
            for (var i = 0; i < 1000; i++)
            {
                Assert.IsTrue(easy.PicksRandom(rng));
                if (hard.PicksRandom(rng)) hardRandom++;
            }
            Assert.Less(hardRandom, 120);
        }
    }
}
