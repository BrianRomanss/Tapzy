using System;
using System.IO;
using NUnit.Framework;
using Tapzy.Core;
using UnityEngine;

namespace Tapzy.Tests
{
    /// <summary>
    /// The server's replies read back into the app's classes, the way FirebaseBackend reads them
    /// (JsonUtility, wrapped in {"result": ...}). The samples are written by the server's own tests
    /// (functions/src/rules.test.ts, `npm test`), so a field renamed on either side fails here.
    /// </summary>
    public class ServerContractTests
    {
        [Serializable] class Envelope<T> { public T result; }
        [Serializable] class StateResult { public PlayerState state; }

        static string Fixture(string name)
        {
            var path = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "functions", "fixtures", name));
            if (!File.Exists(path)) Assert.Ignore("Run `npm test` in functions/ to write " + name);
            return File.ReadAllText(path);
        }

        [Test]
        public void ServerStateReadsIntoPlayerState()
        {
            var s = JsonUtility.FromJson<Envelope<StateResult>>(Fixture("state.json")).result.state;
            Assert.IsNotNull(s);
            Assert.AreEqual("player1", s.playerId);
            Assert.IsFalse(s.isGuest);
            Assert.IsTrue(s.linkedGoogle);
            Assert.AreEqual(530, s.coins, "2,000 set by the test, minus the 1,500 skin, plus 30 for the match");
        }

        [Test]
        public void ServerRoundReadsIntoRoundReply()
        {
            var r = JsonUtility.FromJson<Envelope<RoundReply>>(Fixture("round.json")).result;
            Assert.IsTrue(r.accepted);
            Assert.AreEqual("carrom", r.gameId);
            Assert.AreEqual(2, r.diamondsEarned, "a Hard win");
            Assert.AreEqual("Hard win: 2 diamonds", r.diamondNote);
            Assert.AreEqual(5, r.gameDiamondLimit);
            Assert.AreEqual(1, r.lines.Count);
            Assert.AreEqual(30, r.lines[0].coins);

            var s = r.state;
            Assert.IsNotNull(s);
            Assert.AreEqual(8, s.games.Count, "every game with its own limit");
            Assert.AreEqual(5, s.Game("carrom").limit);
            Assert.AreEqual(2, s.Game("carrom").diamondsToday);
            Assert.AreEqual(2, s.diamonds);
            Assert.AreEqual(Economy.DiamondsDailyMax, s.diamondsDailyMax);
            Assert.AreEqual(Economy.DailyMissions, s.missions.Count);
            Assert.AreEqual(Economy.WeeklyMissions, s.weekly.Count);
            Assert.IsTrue(Enum.IsDefined(typeof(MissionType), s.missions[0].type), "mission types travel as the C# enum's numbers");
            Assert.AreEqual(12, s.calendar.month);
            Assert.AreEqual("December", s.calendar.monthName);
            Assert.IsTrue(s.calendar.checkedInToday);
            CollectionAssert.Contains(s.calendar.checkedDays, 1);
            Assert.IsTrue(s.spin.freeReady);
            Assert.IsTrue(s.Owns("carrom.red_lacquer"));
            Assert.AreEqual("carrom.red_lacquer", s.EquippedSkin("carrom", "Board"));
            Assert.AreEqual(100, s.BestFor("carrom"));
            Assert.AreEqual("carrom", s.lastGameId);
        }
    }
}
