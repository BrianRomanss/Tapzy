using System.Linq;
using NUnit.Framework;
using Tapzy.Games.Pool;
using UnityEngine;
using Ball = Tapzy.Games.Pool.PoolTable.Ball;

namespace Tapzy.Tests
{
    /// <summary>The 3D Pool table's flat physics, 8-ball rules and bot, run without a scene.</summary>
    public class PoolTests
    {
        [Test]
        public void RackHasFifteenBallsWithTheEightInTheMiddleAndNoOverlaps()
        {
            var t = new PoolTable(new System.Random(3));
            Assert.AreEqual(16, t.Balls.Count);
            CollectionAssert.AreEquivalent(Enumerable.Range(0, 16), t.Balls.Select(b => b.number));
            foreach (var a in t.Balls)
            foreach (var b in t.Balls)
                if (a != b) Assert.GreaterOrEqual((a.pos - b.pos).magnitude, 2f * PoolTable.R - 1e-4f);
            // the 8 sits in the middle of the third row
            Assert.AreEqual(0f, t.Eight.pos.y, 1e-4f);
            Assert.AreEqual(PoolTable.FootX + 2f * (2f * PoolTable.R + 0.004f) * 0.8660254f, t.Eight.pos.x, 1e-4f);
        }

        [Test]
        public void TheBreakSpreadsTheRackAndEndsTheBreak()
        {
            var t = new PoolTable(new System.Random(5));
            var shot = t.PlanShot(0, 0f, new System.Random(1));
            t.Shoot(shot);
            t.Settle();
            var moved = t.Balls.Count(b => b.number != 0 && (!b.active || Mathf.Abs(b.pos.x - PoolTable.FootX) > 2f));
            Assert.GreaterOrEqual(moved, 5, "the break scatters the rack");
            foreach (var b in t.Balls.Where(b => b.active))
                Assert.IsTrue(Mathf.Abs(b.pos.x) <= PoolTable.HalfL && Mathf.Abs(b.pos.y) <= PoolTable.HalfW, "ball " + b.number + " stays on the table");
            t.Resolve(0, -1);
            Assert.IsFalse(t.Breaking);
            Assert.AreEqual(-1, t.GroupOf[0], "the table stays open after the break");
        }

        [Test]
        public void BotPotsAStraightBall()
        {
            var t = PastBreak();
            Clear(t, 3);
            var three = Ball(t, 3);
            three.pos = new Vector2(8f, 3.5f);
            t.CueBall.pos = new Vector2(2f, 0.5f);
            var shot = t.PlanShot(0, 0f, new System.Random(2));
            t.Shoot(shot);
            t.Settle();
            var o = t.Resolve(0, shot.pocket);
            Assert.IsFalse(three.active, "the 3 went down");
            Assert.IsFalse(o.foul, o.foulReason);
            Assert.IsTrue(o.groupsAssigned);
            Assert.AreEqual(PoolTable.Solids, t.GroupOf[0], "potting a solid on an open table makes you solids");
            Assert.AreEqual(PoolTable.Stripes, t.GroupOf[1]);
            Assert.IsTrue(o.extraTurn);
        }

        [Test]
        public void ScratchIsAFoulWithBallInHand()
        {
            var t = PastBreak();
            t.FirstHit = Ball(t, 2);
            Pot(t, t.CueBall, 0);
            var o = t.Resolve(0, -1);
            Assert.IsTrue(o.foul);
            Assert.IsTrue(t.BallInHand);
            Assert.IsTrue(t.CueBall.active, "the cue ball comes back for the next player to place");
            Assert.IsFalse(o.extraTurn);
        }

        [Test]
        public void HittingTheOtherGroupFirstIsAFoul()
        {
            var t = PastBreak();
            t.GroupOf[0] = PoolTable.Solids;
            t.GroupOf[1] = PoolTable.Stripes;
            t.FirstHit = Ball(t, 12);
            var o = t.Resolve(0, -1);
            Assert.IsTrue(o.foul);
            Assert.AreEqual("Wrong ball first", o.foulReason);
            Assert.IsTrue(t.BallInHand);
        }

        [Test]
        public void SinkingTheEightEarlyLoses()
        {
            var t = PastBreak();
            t.FirstHit = t.Eight;
            Pot(t, t.Eight, 2);
            var o = t.Resolve(0, 2);
            Assert.AreEqual(1, o.winner);
        }

        [Test]
        public void TheEightInTheCalledPocketWinsAndAnyOtherLoses()
        {
            foreach (var (pocket, called, winner) in new[] { (3, 3, 0), (3, 1, 1) })
            {
                var t = PastBreak();
                t.GroupOf[0] = PoolTable.Solids;
                t.GroupOf[1] = PoolTable.Stripes;
                foreach (var b in t.Balls.Where(b => b.Solid)) b.active = false;
                Assert.IsTrue(t.OnEight(0));
                t.FirstHit = t.Eight;
                Pot(t, t.Eight, pocket);
                Assert.AreEqual(winner, t.Resolve(0, called).winner, "8 in pocket " + pocket + ", called " + called);
            }
        }

        [Test]
        public void TheEightOnTheBreakIsSpottedAgain()
        {
            var t = new PoolTable(new System.Random(1));
            t.FirstHit = Ball(t, 1);
            Pot(t, t.Eight, 4);
            var o = t.Resolve(0, -1);
            Assert.IsTrue(o.respotEight);
            Assert.AreEqual(-1, o.winner);
            Assert.IsTrue(t.Eight.active);
        }

        [Test]
        public void ShotsPlayOutTheSameWhateverTheFrameRate()
        {
            var shot = new Shot { cue = new Vector2(PoolTable.HeadX, 0.3f), vel = new Vector2(1f, -0.02f).normalized * 35f, pocket = -1 };
            var a = new PoolTable(new System.Random(9));
            var b = new PoolTable(new System.Random(9));
            a.Shoot(shot);
            b.Shoot(shot);
            a.Settle();
            while (b.Moving) b.Advance(0.0167f);
            for (var i = 0; i < a.Balls.Count; i++)
            {
                Assert.AreEqual(a.Balls[i].active, b.Balls[i].active);
                Assert.AreEqual(a.Balls[i].pos.x, b.Balls[i].pos.x, 1e-4f);
                Assert.AreEqual(a.Balls[i].pos.y, b.Balls[i].pos.y, 1e-4f);
            }
        }

        static PoolTable PastBreak()
        {
            var t = new PoolTable(new System.Random(1));
            t.FirstHit = Ball(t, 1);
            t.Resolve(0, -1); // a quiet legal break: nothing down
            return t;
        }

        static Ball Ball(PoolTable t, int n) => t.Balls.First(b => b.number == n);

        /// <summary>Takes every object ball off the table except the given one (and the 8).</summary>
        static void Clear(PoolTable t, int keep)
        {
            foreach (var b in t.Balls)
                if (b.number != 0 && b.number != 8 && b.number != keep)
                    b.active = false;
            t.Eight.pos = new Vector2(-8f, -4f);
        }

        static void Pot(PoolTable t, Ball b, int pocket)
        {
            b.active = false;
            t.Potted.Add((b, pocket));
        }
    }
}
