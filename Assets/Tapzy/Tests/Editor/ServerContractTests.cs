using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using Tapzy.Contract;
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

        [Test]
        public void EmotesInAPollShowOnceAndOldServersSendNone()
        {
            Assert.IsEmpty(Poll("{\"result\":{\"status\":\"live\",\"moves\":[],\"away\":[0,3]}}").emotes, "a server without emotes");

            var service = new MatchService();
            typeof(MatchService).GetProperty("Current").GetSetMethod(true).Invoke(service, new object[] { new MatchInfo { matchId = "m", seat = 0 } });
            var take = typeof(MatchService).GetMethod("TakeEmotes", BindingFlags.NonPublic | BindingFlags.Instance);
            var shown = new List<string>();
            MatchLink.End();
            MatchLink.EmoteReceived += (seat, e) => shown.Add(seat + ":" + e);
            void Look(int e0, long at0, int e1, long at1) => take.Invoke(service, new object[]
                { Poll("{\"result\":{\"status\":\"live\",\"emotes\":[{\"e\":" + e0 + ",\"at\":" + at0 + "},{\"e\":" + e1 + ",\"at\":" + at1 + "}]}}").emotes });
            try
            {
                const long T = 1_798_000_000_000;
                Look(-1, 0, 2, T);
                Assert.IsEmpty(shown, "sent before this phone came (back): old news");
                Look(-1, 0, 4, T + 5000);
                Look(-1, 0, 4, T + 5000);
                CollectionAssert.AreEqual(new[] { "1:4" }, shown, "a new one shows, once");
                Look(3, T + 6000, 4, T + 9000);
                CollectionAssert.AreEqual(new[] { "1:4", "1:4" }, shown, "the same face again is a new one; this phone's own does not come back");
            }
            finally
            {
                MatchLink.End();
            }
        }

        static PollReply Poll(string json) => JsonUtility.FromJson<Envelope<PollReply>>(json).result;
    }
}
