using System.Linq;
using NUnit.Framework;
using Tapzy.Games.Carrom;
using Tapzy.Games.Pool;
using UnityEngine;

namespace Tapzy.Tests
{
    /// <summary>
    /// Tries to break the Pool and Carrom tables: plays many whole matches between noisy bots, with no scene,
    /// and checks the table makes sense after every shot (nothing off the table or lost, counts that add up,
    /// every match ending).
    /// </summary>
    public class StressTests
    {
        const int Matches = 120;

        [Test, Timeout(600000)]
        public void PoolMatchesBetweenNoisyBotsAlwaysMakeSense()
        {
            const int Matches = 30; // pool steps twice as finely as carrom, so fewer matches
            var unfinished = 0;
            for (var m = 0; m < Matches; m++)
            {
                var rng = new System.Random(1000 + m);
                var t = new PoolTable(rng);
                var seat = 0;
                var winner = -1;
                for (var shotNo = 0; shotNo < 400 && winner < 0; shotNo++)
                {
                    var noise = (m % 3) * 3f + 0.5f; // sharp, medium and sloppy bots
                    var shot = t.PlanShot(seat, noise, rng);
                    if (rng.Next(6) == 0) shot.vel = shot.vel.normalized * PoolTable.MaxShot; // the odd full-power slam
                    if (rng.Next(9) == 0) shot.vel = Quaternion.Euler(0f, 0f, rng.Next(360)) * shot.vel; // a wild miss
                    var called = shot.pocket >= 0 ? shot.pocket : rng.Next(PoolTable.Pockets.Length);
                    var where = $"match {m} shot {shotNo}";
                    if (t.BallInHand) Assert.IsTrue(t.CanPlace(shot.cue) || shot.cue == t.CueBall.pos, where + ": the bot places the cue ball where it may go");

                    t.Shoot(shot);
                    t.Settle();
                    var o = t.Resolve(seat, called);
                    CheckPool(t, o, where);
                    winner = o.winner;
                    if (!o.extraTurn) seat = 1 - seat;
                }
                if (winner < 0) unfinished++;
            }
            Assert.LessOrEqual(unfinished, Matches / 10, "nearly every match ends within 400 shots");
        }

        static void CheckPool(PoolTable t, Tapzy.Games.Pool.ShotOutcome o, string where)
        {
            Assert.IsTrue(t.CueBall.active, where + ": the cue ball is back on the table");
            Assert.IsFalse(t.Moving, where);
            foreach (var b in t.Balls)
            {
                Assert.IsFalse(float.IsNaN(b.pos.x) || float.IsNaN(b.pos.y), where + ": ball " + b.number + " is NaN");
                if (!b.active) continue;
                Assert.LessOrEqual(Mathf.Abs(b.pos.x), PoolTable.HalfL + 0.13f, where + ": ball " + b.number + " left the table along x");
                Assert.LessOrEqual(Mathf.Abs(b.pos.y), PoolTable.HalfW + 0.13f, where + ": ball " + b.number + " left the table along y");
                Assert.AreEqual(Vector2.zero, b.vel, where + ": everything is still");
            }
            if (o.winner < 0) Assert.IsTrue(t.Eight.active, where + ": the 8 is on the table while the game goes on");
            var g0 = t.GroupOf[0];
            var g1 = t.GroupOf[1];
            Assert.IsTrue(g0 < 0 && g1 < 0 || g0 >= 0 && g1 == 1 - g0, where + ": groups are open or one each");
            Assert.AreEqual(o.foul, t.BallInHand, where + ": ball in hand after a foul, only then");
            for (var i = 0; i < t.Balls.Count; i++)
            for (var j = i + 1; j < t.Balls.Count; j++)
            {
                var a = t.Balls[i];
                var b = t.Balls[j];
                if (a.active && b.active)
                    Assert.Greater((a.pos - b.pos).magnitude, 2f * PoolTable.R * 0.9f, where + ": balls " + a.number + " and " + b.number + " sit inside each other");
            }
        }

        [Test, Timeout(600000)]
        public void CarromMatchesBetweenNoisyBotsAlwaysMakeSense()
        {
            var unfinished = 0;
            for (var m = 0; m < Matches; m++)
            {
                var rng = new System.Random(2000 + m);
                var t = new CarromTable((float)rng.NextDouble() * 6f);
                var seat = 0;
                var winner = -1;
                for (var shotNo = 0; shotNo < 500 && winner < 0; shotNo++)
                {
                    var noise = (m % 3) * 3f + 0.5f;
                    var shot = t.PlanShot(seat, noise, m % 2 == 0, rng);
                    if (rng.Next(6) == 0) shot.vel = shot.vel.normalized * CarromTable.MaxShot;
                    var where = $"match {m} shot {shotNo}";

                    t.PlaceStriker(seat, shot.x);
                    Assert.IsFalse(t.StrikerBlocked, where + ": the bot never puts the striker on a coin");
                    t.Shoot(seat, shot);
                    t.Settle();
                    var o = t.Resolve(seat);
                    CheckCarrom(t, o, where);
                    winner = o.winner;
                    if (!o.extraTurn) seat = 1 - seat;
                }
                if (winner < 0) unfinished++;
            }
            Assert.LessOrEqual(unfinished, Matches / 10, "nearly every match ends within 500 shots");
        }

        static void CheckCarrom(CarromTable t, Tapzy.Games.Carrom.ShotOutcome o, string where)
        {
            foreach (var colour in new[] { CarromTable.White, CarromTable.Black })
            {
                var onBoard = t.Pieces.Count(p => p.kind == colour && p.active);
                Assert.AreEqual(CarromTable.CoinsEach - t.Pocketed[colour], onBoard, where + ": coins on the board and pocketed add up to nine (colour " + colour + ")");
                if (t.QueenOwner < 0) Assert.Less(t.Pocketed[colour], CarromTable.CoinsEach, where + ": nobody finishes with the queen open");
            }
            var queen = t.Pieces.First(p => p.kind == CarromTable.Queen);
            Assert.AreEqual(t.QueenOnBoard, queen.active, where + ": the queen is on the board unless pending or covered");
            foreach (var p in t.Pieces)
            {
                Assert.IsFalse(float.IsNaN(p.pos.x) || float.IsNaN(p.pos.y), where + ": piece " + p.id + " is NaN");
                if (!p.active) continue;
                Assert.LessOrEqual(Mathf.Abs(p.pos.x), CarromTable.Half, where + ": piece " + p.id + " left the board");
                Assert.LessOrEqual(Mathf.Abs(p.pos.y), CarromTable.Half, where + ": piece " + p.id + " left the board");
            }
            var coins = t.Pieces.Where(p => p.active && p.kind != CarromTable.Striker).ToList();
            for (var i = 0; i < coins.Count; i++)
            for (var j = i + 1; j < coins.Count; j++)
                Assert.Greater((coins[i].pos - coins[j].pos).magnitude, (coins[i].r + coins[j].r) * 0.9f, where + ": coins " + coins[i].id + " and " + coins[j].id + " sit inside each other");
        }
    }
}
