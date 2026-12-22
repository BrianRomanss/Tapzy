using System.Linq;
using NUnit.Framework;
using Tapzy.Games.Carrom;
using UnityEngine;

namespace Tapzy.Tests
{
    /// <summary>The 3D Carrom table's flat physics, rules and bot, run without a scene.</summary>
    public class CarromTests
    {
        const int W = CarromTable.White, B = CarromTable.Black, Q = CarromTable.Queen;

        [Test]
        public void OpeningHasNineOfEachAndTheQueenWithNoOverlaps()
        {
            var t = new CarromTable(1.3f);
            var coins = t.Pieces.Where(p => p.kind != CarromTable.Striker).ToList();
            Assert.AreEqual(9, coins.Count(p => p.kind == W));
            Assert.AreEqual(9, coins.Count(p => p.kind == B));
            Assert.AreEqual(1, coins.Count(p => p.kind == Q));
            foreach (var a in coins)
            foreach (var b in coins)
                if (a != b) Assert.GreaterOrEqual((a.pos - b.pos).magnitude, a.r + b.r - 1e-4f, "coins do not overlap");
        }

        [Test]
        public void BotPotsAnEasyCoinAndShootsAgain()
        {
            var t = Lone(W, new Vector2(2.2f, 1.8f));
            var shot = t.PlanShot(0, 0f, false, new System.Random(1));
            t.Shoot(0, shot);
            t.Settle();
            var o = t.Resolve(0);
            Assert.AreEqual(1, o.own, "the coin went in");
            Assert.IsTrue(o.extraTurn, "an own coin earns another shot");
            Assert.IsFalse(o.foul);
        }

        [Test]
        public void HardBotBanksOffTheWallWhenEveryStraightPathIsBlocked()
        {
            // a white near the top-right pocket, and a row of blacks across every straight line to it from the baseline
            var t = Lone(W, new Vector2(2.6f, 2.6f));
            var wall = t.Pieces.Where(p => p.kind == B).ToList();
            for (var i = 0; i < 9; i++)
            {
                wall[i].active = true;
                wall[i].pos = new Vector2(0.1f + i * 0.4f, 0.4f);
            }
            var banked = t.PlanShot(0, 0f, true, new System.Random(1));
            Assert.Less(banked.vel.x, 0f, "it plays off the left wall");
            t.Shoot(0, banked);
            t.Settle();
            Assert.AreEqual(1, t.Resolve(0).own, "and the bank shot pockets the white");
        }

        [Test]
        public void StrikerInThePocketIsAFoulAndCostsACoin()
        {
            var t = new CarromTable();
            Pot(t, W);
            t.Resolve(0);
            Assert.AreEqual(1, t.Pocketed[W]);

            Pot(t, CarromTable.Striker);
            var o = t.Resolve(0);
            Assert.IsTrue(o.foul);
            Assert.AreEqual(0, t.Pocketed[W], "the pocketed white comes back");
            Assert.AreEqual(1, o.penaltyCoins);
            Assert.IsFalse(o.extraTurn, "a foul passes the turn");
            Assert.AreEqual(9, t.Pieces.Count(p => p.active && p.kind == W), "all nine whites are on the board again");
        }

        [Test]
        public void QueenWithAnOwnCoinIsCoveredAtOnce()
        {
            var t = new CarromTable();
            Pot(t, Q);
            Pot(t, W);
            var o = t.Resolve(0);
            Assert.IsTrue(o.queenCovered);
            Assert.AreEqual(0, t.QueenOwner);
            Assert.AreEqual(1 + CarromTable.QueenPoints, t.Points(0));
        }

        [Test]
        public void QueenMustBeCoveredOnTheNextShotOrSheGoesBack()
        {
            var t = new CarromTable();
            Pot(t, Q);
            var o = t.Resolve(0);
            Assert.IsTrue(o.extraTurn, "pocketing the queen earns the covering shot");
            Assert.AreEqual(0, t.QueenPending);

            o = t.Resolve(0); // the covering shot pockets nothing
            Assert.IsTrue(o.queenReturned);
            Assert.IsTrue(t.QueenOnBoard);
            Assert.IsTrue(t.Pieces.Single(p => p.kind == Q).active);
            Assert.IsFalse(o.extraTurn);

            Pot(t, Q);
            t.Resolve(0);
            Pot(t, W);
            o = t.Resolve(0);
            Assert.IsTrue(o.queenCovered, "an own coin on the next shot covers her");
            Assert.AreEqual(0, t.QueenOwner);
        }

        [Test]
        public void LastCoinCannotGoInWhileTheQueenIsOpen()
        {
            var t = new CarromTable();
            for (var i = 0; i < 8; i++) Pot(t, W);
            t.Resolve(0);
            Pot(t, W);
            var o = t.Resolve(0);
            Assert.IsTrue(o.lastCoinEarly);
            Assert.AreEqual(8, t.Pocketed[W]);
            Assert.AreEqual(-1, o.winner);

            Pot(t, Q);
            Pot(t, W);
            o = t.Resolve(0);
            Assert.IsTrue(o.queenCovered);
            Assert.AreEqual(0, o.winner, "with the queen covered, the ninth coin wins");
        }

        [Test]
        public void ShotsPlayOutTheSameWhateverTheFrameRate()
        {
            var shot = new Shot { x = 0.3f, vel = new Vector2(0.1f, 1f).normalized * 16f };
            var a = new CarromTable(0.7f);
            var b = new CarromTable(0.7f);
            a.Shoot(0, shot);
            b.Shoot(0, shot);
            a.Settle();
            while (b.Moving) b.Advance(0.0167f);
            for (var i = 0; i < a.Pieces.Count; i++)
            {
                Assert.AreEqual(a.Pieces[i].active, b.Pieces[i].active);
                Assert.AreEqual(a.Pieces[i].pos.x, b.Pieces[i].pos.x, 1e-5f);
                Assert.AreEqual(a.Pieces[i].pos.y, b.Pieces[i].pos.y, 1e-5f);
            }
        }

        [Test]
        public void TheAimLineShowsTheRealBounceOffTheFrame()
        {
            var t = Lone(W, new Vector2(-3f, 3f));
            t.PlaceStriker(0, 0f);
            var dir = new Vector2(1f, 0.7f).normalized;
            var trace = t.TraceShot(t.StrikerPiece.pos, dir);
            t.Shoot(0, new Shot { x = 0f, vel = dir * 15f });
            while (t.StrikerPiece.vel.x > 0f) t.Advance(CarromTable.StepSeconds);
            t.Advance(0.1f);
            var real = t.StrikerPiece.vel.normalized;
            var shown = (trace.points[2] - trace.points[1]).normalized;
            Assert.Less(Vector2.Angle(real, shown), 1f);
        }

        /// <summary>A board with only one coin of a kind left on it, at pos.</summary>
        static CarromTable Lone(int kind, Vector2 pos)
        {
            var t = new CarromTable();
            var placed = false;
            foreach (var p in t.Pieces)
            {
                if (p == t.StrikerPiece) continue;
                if (!placed && p.kind == kind)
                {
                    p.pos = pos;
                    placed = true;
                }
                else p.active = false;
            }
            return t;
        }

        /// <summary>Marks one piece of a kind as pocketed on the shot in play, as if it had dropped.</summary>
        static void Pot(CarromTable t, int kind)
        {
            var p = t.Pieces.First(x => x.active && x.kind == kind);
            p.active = false;
            t.Potted.Add(p);
        }
    }
}
