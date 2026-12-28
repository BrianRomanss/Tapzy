using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using Tapzy.Contract;
using Tapzy.Core;
using Tapzy.GameKit;
using Tapzy.UI;
using UnityEngine;

namespace Tapzy.Tests
{
    /// <summary>
    /// GDD v2 economy against the local stand-in: the eight ground rules, per-game diamond limits,
    /// the calendar, the spin, missions and skins. Each test gets its own save file and clock.
    /// </summary>
    public class EconomyTests
    {
        static readonly DateTime Epoch = new DateTime(2000, 1, 1);

        GameCatalogue catalogue;
        string savePath;
        DateTime now;

        [SetUp]
        public void SetUp()
        {
            catalogue = Resources.Load<GameCatalogue>(GameCatalogue.ResourcePath);
            Assert.IsNotNull(catalogue, "catalogue exists (run Tapzy > Setup Project)");
            savePath = Path.Combine(Path.GetTempPath(), "tapzy_test_" + Guid.NewGuid().ToString("N") + ".json");
            now = new DateTime(2026, 12, 14, 12, 0, 0); // a Monday
        }

        [TearDown]
        public void TearDown()
        {
            if (File.Exists(savePath)) File.Delete(savePath);
        }

        /// <summary>A backend whose save starts from the given JSON fields (balances, calendar days...).</summary>
        LocalBackend Backend(string saveFields = null)
        {
            if (saveFields != null)
                File.WriteAllText(savePath, "{\"playerId\":\"test\",\"displayName\":\"Tester\",\"createdDay\":\"2026-12-01\"," + saveFields + "}");
            var b = new LocalBackend(catalogue, savePath, () => now);
            b.SignIn(_ => { });
            return b;
        }

        static PlayerState StateOf(LocalBackend b)
        {
            PlayerState s = null;
            b.GetState(x => s = x);
            return s;
        }

        static RoundReply Play(LocalBackend b, string gameId, GameMode mode, BotLevel level = BotLevel.Medium, bool won = false,
            int score = 100, bool usedItem = false, int tier = 0)
        {
            long seed = 0;
            b.StartRound(gameId, s => seed = s);
            RoundReply reply = null;
            b.SubmitResult(new GameResult
            {
                gameId = gameId, seed = seed, score = score, duration = 300f, mode = mode, level = level,
                won = won, usedItem = usedItem, tier = tier
            }, r => reply = r);
            Assert.IsTrue(reply.accepted, gameId + " accepted: " + reply.rejectReason);
            return reply;
        }

        static int Day(DateTime d) => (int)(d.Date - Epoch).TotalDays;

        // ---------- ground rules ----------

        [Test]
        public void Rule3and4_LosingCostsNothingAndStillPaysCoins()
        {
            var b = Backend();
            var reply = Play(b, "carrom", GameMode.Bot, BotLevel.Hard, won: false);
            Assert.AreEqual(Economy.BotMatchCoins, reply.coinsEarned, "a lost bot match pays 30 coins");
            Assert.AreEqual(0, reply.diamondsEarned, "a loss pays no diamonds");
            var s = StateOf(b);
            Assert.AreEqual(Economy.BotMatchCoins, s.coins);
            Assert.AreEqual(0, s.diamonds);
        }

        [Test]
        public void Rule6_SpinPaysCoinsOnly_OncePlusOneAfterAd()
        {
            var b = Backend();
            SpinReply first = null, again = null, ad = null, adAgain = null;
            b.Spin(false, r => first = r);
            Assert.IsTrue(first.ok);
            Assert.AreEqual(Economy.SpinCoins[first.wedge], first.coins, "coins match the wedge the server picked");
            Assert.AreEqual(0, first.state.diamonds, "the spin never pays diamonds");
            Assert.AreEqual(0, first.state.embers, "the spin never pays Embers");
            b.Spin(false, r => again = r);
            Assert.IsFalse(again.ok, "one free spin a day");
            b.Spin(true, r => ad = r);
            Assert.IsTrue(ad.ok, "one more after an ad");
            b.Spin(true, r => adAgain = r);
            Assert.IsFalse(adAgain.ok, "only one ad spin a day");
            Assert.AreEqual(first.coins + ad.coins, adAgain.state.coins);
            Assert.AreEqual(0, adAgain.state.diamonds);

            now = now.AddDays(1);
            SpinReply tomorrow = null;
            b.Spin(false, r => tomorrow = r);
            Assert.IsTrue(tomorrow.ok, "the free spin comes back the next day");
        }

        [Test]
        public void Rule6_SpinOddsAddUpTo100()
        {
            var total = 0;
            foreach (var c in Economy.SpinChance) total += c;
            Assert.AreEqual(100, total);
            Assert.AreEqual(Economy.SpinCoins.Length, Economy.SpinChance.Length);
        }

        [Test]
        public void Rule7_GameplayItemMakesTheRoundCoinsOnly()
        {
            var b = Backend();
            var reply = Play(b, "block_fit", GameMode.Solo, score: 5000, usedItem: true);
            Assert.AreEqual(0, reply.diamondsEarned, "a continued round pays no diamonds");
            Assert.Greater(reply.coinsEarned, 0, "but still pays coins");
        }

        [Test]
        public void BubbleLevelsPayByStarsEndlessByScore()
        {
            var def = catalogue.Find("bubble_burst");
            Assert.Greater(def.target1, 0, "Endless has score targets");
            var endless = new GameResult { mode = GameMode.Solo, score = def.target2 };
            Assert.AreEqual(2, Rules.DiamondsFor(def, endless, out _), "Endless pays by score");

            var oneStar = new GameResult { mode = GameMode.Solo, score = 99999, ownWin = true, tier = 0, won = true };
            Assert.AreEqual(0, Rules.DiamondsFor(def, oneStar, out _), "a 1-star clear pays no diamond, however high the score");
            var threeStars = new GameResult { mode = GameMode.Solo, score = 10, ownWin = true, tier = 2, won = true };
            Assert.AreEqual(2, Rules.DiamondsFor(def, threeStars, out _), "3 stars pay 2, however low the score");
            threeStars.usedItem = true;
            Assert.AreEqual(0, Rules.DiamondsFor(def, threeStars, out _), "a continued round still pays none");
        }

        [Test]
        public void Rule8_PassAndPlayNeverPaysDiamonds()
        {
            var def = UnityEngine.Object.Instantiate(catalogue.Find("ludo"));
            def.passAndPlay = true;
            var r = new GameResult { mode = GameMode.PassAndPlay, won = true, score = 500 };
            Assert.AreEqual(0, Rules.DiamondsFor(def, r, out _), "pass-and-play winner gets no diamonds");
            Assert.AreEqual(Economy.PassAndPlayCoins, Rules.CoinsFor(def, r), "pass-and-play pays 20 coins");
            Assert.IsFalse(Rules.IsWin(def, r), "and never counts as a win for missions");
            UnityEngine.Object.DestroyImmediate(def);
        }

        [Test]
        public void Rule8_EasyBotsPayNoDiamonds_MediumOneHardTwo()
        {
            var b = Backend();
            Assert.AreEqual(0, Play(b, "carrom", GameMode.Bot, BotLevel.Easy, true).diamondsEarned, "Easy win: coins only");
            Assert.AreEqual(1, Play(b, "carrom", GameMode.Bot, BotLevel.Medium, true).diamondsEarned, "Medium win: 1");
            Assert.AreEqual(2, Play(b, "carrom", GameMode.Bot, BotLevel.Hard, true).diamondsEarned, "Hard win: 2");
            Assert.AreEqual(2, Play(b, "ludo", GameMode.Bot, BotLevel.Medium, true).diamondsEarned, "Ludo bot win: 2");
            Assert.AreEqual(1, Play(b, "snakes_ladders", GameMode.Bot, BotLevel.Hard, true).diamondsEarned, "Snakes bot win: 1, no levels");
        }

        [Test]
        public void Rule8_EachGameStopsAtItsDailyLimit()
        {
            var b = Backend();
            var paid = 0;
            for (var i = 0; i < 4; i++) paid += Play(b, "carrom", GameMode.Bot, BotLevel.Hard, true).diamondsEarned;
            Assert.AreEqual(5, paid, "Carrom pays at most 5 a day");
            var s = StateOf(b);
            Assert.AreEqual(0, s.DiamondsLeft("carrom"));
            Assert.AreEqual(5, s.DiamondsLeft("pool"), "another game's limit is untouched");
            Assert.AreEqual(34, s.DiamondLimitAllGames(), "the eight games share a 34-diamond day");

            var last = Play(b, "carrom", GameMode.Bot, BotLevel.Hard, true);
            Assert.AreEqual(0, last.diamondsEarned, "a win after the limit pays coins only");
            Assert.AreEqual(Economy.BotMatchCoins, last.coinsEarned);

            now = now.AddDays(1);
            Assert.AreEqual(2, Play(b, "carrom", GameMode.Bot, BotLevel.Hard, true).diamondsEarned, "the limit resets the next day");
        }

        [Test]
        public void Rule8_PrivateRoomPaysForTwoWinsPerFriend()
        {
            Assert.IsTrue(Rules.PrivateRoomPays(0));
            Assert.IsTrue(Rules.PrivateRoomPays(1));
            Assert.IsFalse(Rules.PrivateRoomPays(2), "the third win against the same friend pays coins only");
        }

        [Test]
        public void Rule2_CoinsNeverRestoreACalendarDay()
        {
            var b = Backend("\"coins\":100000,\"embers\":0");
            ActionReply reply = null;
            b.RestoreDay(3, r => reply = r);
            Assert.IsFalse(reply.ok, "no Embers, no restore, however many coins");
            Assert.AreEqual(100000, reply.state.coins, "coins untouched");
            Assert.IsFalse(reply.state.calendar.IsChecked(3));
        }

        [Test]
        public void Rule5_DiamondsLeaveOnlyThroughSkins()
        {
            var b = Backend("\"coins\":50000,\"diamonds\":1000,\"embers\":30");
            ActionReply r = null;
            b.CheckIn(x => r = x);
            b.RestoreDay(2, x => r = x);
            Play(b, "pool", GameMode.Bot, BotLevel.Medium, won: false);
            b.Spin(false, _ => { });
            Assert.AreEqual(1000, StateOf(b).diamonds, "nothing but a skin or a gift card spends diamonds");

            var skin = Skins.Find("carrom.neon_night");
            b.BuySkin(skin.id, true, x => r = x);
            Assert.IsTrue(r.ok);
            Assert.AreEqual(1000 - skin.DiamondPrice, r.state.diamonds);
        }

        [Test]
        public void ModeMustFitTheGame()
        {
            var b = Backend();
            long seed = 0;
            b.StartRound("carrom", s => seed = s);
            RoundReply reply = null;
            b.SubmitResult(new GameResult { gameId = "carrom", seed = seed, score = 100, duration = 300f, mode = GameMode.Solo, won = true }, x => reply = x);
            Assert.IsFalse(reply.accepted, "a board game cannot be submitted as solo");

            b.StartRound("block_fit", s => seed = s);
            b.SubmitResult(new GameResult { gameId = "block_fit", seed = seed, score = 100, duration = 300f, mode = GameMode.Bot }, x => reply = x);
            Assert.IsFalse(reply.accepted, "a solo game cannot be submitted against a bot");

            b.StartRound("block_fit", s => seed = s);
            b.SubmitResult(new GameResult { gameId = "block_fit", seed = seed, score = 100, duration = 300f, mode = GameMode.PassAndPlay }, x => reply = x);
            Assert.IsFalse(reply.accepted, "pass-and-play only where the game supports it (not the solo games)");

            b.StartRound("carrom", s => seed = s);
            b.SubmitResult(new GameResult { gameId = "carrom", seed = seed, score = 100, duration = 300f, mode = GameMode.PassAndPlay, won = true }, x => reply = x);
            Assert.IsTrue(reply.accepted, "3D Carrom supports pass-and-play");

            b.StartRound("ludo", s => seed = s);
            b.SubmitResult(new GameResult { gameId = "ludo", seed = seed, score = 100, duration = 300f, mode = GameMode.PassAndPlay, won = true }, x => reply = x);
            Assert.IsTrue(reply.accepted, "Ludo supports pass-and-play");
        }

        // ---------- solo targets and coins ----------

        [Test]
        public void SoloTargetsPayOneThenTwo()
        {
            var b = Backend();
            Assert.AreEqual(0, Play(b, "block_fit", GameMode.Solo, score: 1499).diamondsEarned);
            Assert.AreEqual(1, Play(b, "block_fit", GameMode.Solo, score: 1500).diamondsEarned, "1,500 points: 1 diamond");
            Assert.AreEqual(2, Play(b, "block_fit", GameMode.Solo, score: 4000).diamondsEarned, "4,000 points: 2 diamonds");
            Assert.AreEqual(2, Play(b, "blade_spin", GameMode.Solo, score: 50, tier: 5).diamondsEarned, "self-reported tiers cap at 2");
        }

        [Test]
        public void SoloCoinsRunFrom10To40()
        {
            var def = catalogue.Find("block_fit");
            Assert.AreEqual(10, Rules.CoinsFor(def, new GameResult { mode = GameMode.Solo, score = 0 }));
            Assert.AreEqual(40, Rules.CoinsFor(def, new GameResult { mode = GameMode.Solo, score = 99999 }));
        }

        [Test]
        public void DoubleCoinsPaysTheRoundOnceAndNeverDiamonds()
        {
            var b = Backend();
            var round = Play(b, "carrom", GameMode.Bot, BotLevel.Hard, true);
            ActionReply r = null;
            b.DoubleRound(x => r = x);
            Assert.IsTrue(r.ok);
            Assert.AreEqual(round.coinsEarned, r.coins);
            Assert.AreEqual(round.diamondsEarned, r.state.diamonds, "doubling never touches diamonds");
            b.DoubleRound(x => r = x);
            Assert.IsFalse(r.ok, "once a round");
        }

        // ---------- calendar ----------

        [Test]
        public void CheckInPaysByStreakAndChestsOpenAtSeven()
        {
            now = new DateTime(2026, 12, 1, 9, 0, 0);
            var b = Backend();
            var paid = new int[8];
            for (var d = 0; d < 8; d++)
            {
                ActionReply r = null;
                b.CheckIn(x => r = x);
                Assert.IsTrue(r.ok);
                paid[d] = r.coins;
                if (d == 5)
                {
                    b.OpenChest(0, x => r = x);
                    Assert.IsFalse(r.ok, "the 7 chest is shut at 6 check-ins");
                }
                now = now.AddDays(1);
            }
            Assert.AreEqual(50, paid[0], "day 1: 50");
            Assert.AreEqual(60, paid[1], "day 2: 50 + 10");
            Assert.AreEqual(120, paid[7], "day 8: 50 + 70");

            ActionReply chest = null;
            b.OpenChest(0, x => chest = x);
            Assert.IsTrue(chest.ok);
            Assert.AreEqual(10, chest.diamonds, "7 check-ins: 10 diamonds");
            Assert.AreEqual(10, chest.state.diamonds, "the chest's diamonds are in the wallet");
            Assert.AreEqual(0, chest.state.diamondsToday, "a chest is an extra: it does not use up the daily 50 the games pay into");
            b.OpenChest(0, x => chest = x);
            Assert.IsFalse(chest.ok, "a chest opens once");

            ActionReply again = null;
            now = now.AddDays(-1);
            b.CheckIn(x => again = x);
            Assert.IsFalse(again.ok, "one check-in a day");
        }

        [Test]
        public void CheckInCoinsCapAt150()
        {
            Assert.AreEqual(150, Economy.CheckInCoins(10));
            Assert.AreEqual(150, Economy.CheckInCoins(40));
            Assert.AreEqual(90, Economy.CheckInCoins(4), "screen 3: a 4-day streak checks in for +90");
        }

        [Test]
        public void RestoreCosts5Then10Then20AndAtMostThree()
        {
            var b = Backend("\"embers\":40");
            var costs = new[] { 5, 10, 20 };
            var embers = 40;
            for (var i = 0; i < 3; i++)
            {
                ActionReply r = null;
                b.RestoreDay(9 + i, x => r = x);
                Assert.IsTrue(r.ok, "restore " + (i + 1) + ": " + r.message);
                embers -= costs[i];
                Assert.AreEqual(embers, r.state.embers);
                Assert.IsTrue(r.state.calendar.IsChecked(9 + i));
                Assert.Contains(9 + i, r.state.calendar.restoredDays);
            }
            ActionReply fourth = null;
            b.RestoreDay(5, x => fourth = x);
            Assert.IsFalse(fourth.ok, "no 4th restore in a month");

            ActionReply future = null;
            b.RestoreDay(20, x => future = x);
            Assert.IsFalse(future.ok, "only earlier days");
        }

        [Test]
        public void RestoringTheGapJoinsTheStreak()
        {
            // screen 3: Dec 1-8 and 10-13 checked, Dec 9 missed, today Dec 14 not yet checked
            var days = "";
            for (var d = 1; d <= 13; d++)
                if (d != 9) days += (days.Length > 0 ? "," : "") + Day(new DateTime(2026, 12, d));
            var b = Backend("\"embers\":12,\"checkedDays\":[" + days + "]");
            var c = StateOf(b).calendar;
            Assert.AreEqual(4, c.streak, "4-day streak");
            Assert.AreEqual(12, c.checkIns, "12 check-ins this month");
            Assert.AreEqual(9, c.latestMissed);
            Assert.AreEqual(13, c.streakIfRestored, "restore turns it back into 13 days");
            Assert.AreEqual(90, c.todayCoins, "check in today: +90 coins");
            Assert.AreEqual(1, c.NextChest(), "next chest at 14");

            ActionReply r = null;
            b.RestoreDay(9, x => r = x);
            Assert.IsTrue(r.ok);
            Assert.AreEqual(13, r.state.calendar.streak);
            Assert.AreEqual(7, r.state.embers, "the first restore costs 5");
            Assert.AreEqual(0, r.coins, "a restored day pays no coins");
        }

        [Test]
        public void DaysBeforeJoiningAreNotMissed()
        {
            File.WriteAllText(savePath, "{\"playerId\":\"new\",\"displayName\":\"New\",\"createdDay\":\"2026-12-12\",\"embers\":30}");
            var b = new LocalBackend(catalogue, savePath, () => now);
            var c = StateOf(b).calendar;
            CollectionAssert.AreEqual(new[] { 12, 13 }, c.missedDays, "only the days since joining (Dec 12) count as missed");
            ActionReply r = null;
            b.RestoreDay(5, x => r = x);
            Assert.IsFalse(r.ok, "a day before joining cannot be restored");
            Assert.AreEqual(30, r.state.embers);
        }

        [Test]
        public void UnopenedChestsAreLostOnThe1stButTheStreakCarries()
        {
            var days = "";
            for (var d = 24; d <= 31; d++) days += (days.Length > 0 ? "," : "") + Day(new DateTime(2026, 12, d));
            now = new DateTime(2026, 12, 31, 10, 0, 0);
            var b = Backend("\"checkedDays\":[" + days + "]");
            Assert.IsTrue(StateOf(b).calendar.ChestReady(0), "8 check-ins in December");
            now = new DateTime(2027, 1, 1, 10, 0, 0);
            var c = StateOf(b).calendar;
            Assert.AreEqual(0, c.checkIns, "the calendar resets on the 1st");
            Assert.IsFalse(c.ChestReady(0));
            Assert.AreEqual(8, c.streak, "the streak does not");
        }

        // ---------- missions and Embers ----------

        [Test]
        public void DailyMissionsMixSoloAndBoard()
        {
            var b = Backend();
            var s = StateOf(b);
            Assert.AreEqual(Economy.DailyMissions, s.missions.Count);
            Assert.AreEqual(Economy.WeeklyMissions, s.weekly.Count);
            var solo = 0;
            var board = 0;
            foreach (var m in s.missions)
            {
                if (string.IsNullOrEmpty(m.gameId)) continue;
                if (catalogue.Find(m.gameId).IsBoard) board++;
                else solo++;
            }
            Assert.GreaterOrEqual(solo, 1, "at least one solo-game mission");
            Assert.GreaterOrEqual(board, 1, "at least one board-game mission");
        }

        [Test]
        public void MissionsPayDiamondsCoinsAndEmbersWhenClaimed()
        {
            var b = Backend("\"embers\":29");
            var s = StateOf(b);
            // complete every daily mission by playing what it asks
            foreach (var m in s.missions)
            {
                var gameId = string.IsNullOrEmpty(m.gameId) ? "block_fit" : m.gameId;
                for (var i = 0; i < 3; i++)
                {
                    var def = catalogue.Find(gameId);
                    if (def.IsBoard) Play(b, gameId, GameMode.Bot, BotLevel.Medium, won: true);
                    else Play(b, gameId, GameMode.Solo, score: Math.Max(m.target, def.missionScore));
                }
                if (m.type == MissionType.PlayDifferentGames)
                    foreach (var g in catalogue.games)
                        if (!g.IsBoard) Play(b, g.id, GameMode.Solo, score: 10);
            }
            s = StateOf(b);
            Assert.IsTrue(s.DailyMissionsAllDone(), "all three done");

            var before = s.diamonds;
            ActionReply r = null;
            b.ClaimMission(s.missions[0].id, x => r = x);
            Assert.IsTrue(r.ok);
            Assert.AreEqual(Economy.DailyMissionDiamonds, r.diamonds);
            Assert.AreEqual(Economy.DailyMissionCoins, r.coins);
            Assert.AreEqual(1, r.embers);
            Assert.AreEqual(before + 4, r.state.diamonds, "mission diamonds come on top of the game limits");
            b.ClaimMission(s.missions[0].id, x => r = x);
            Assert.IsFalse(r.ok, "claimed once");

            b.ClaimMission(s.missions[1].id, x => r = x);
            Assert.AreEqual(0, r.embers, "the Ember wallet holds at most 30");
            Assert.AreEqual(Economy.EmberCap, r.state.embers);

            b.ClaimMission(LocalBackend.DailyBonusId, x => r = x);
            Assert.IsTrue(r.ok, "bonus for finishing all three");
            Assert.AreEqual(Economy.DailyBonusDiamonds, r.diamonds);
        }

        // ---------- skins ----------

        [Test]
        public void AMonthsSetIsOwnedOnceAndWorksInEveryGame()
        {
            var b = Backend("\"ownedSkins\":[\"exclusive.2026_12\"]");
            foreach (var g in catalogue.games)
            foreach (var slot in Skins.SlotsFor(g.id))
            {
                var skin = Skins.MonthSkin("exclusive.2026_12", g.id, slot);
                Assert.AreEqual("December Gold", skin.name);
                Assert.IsTrue(StateOf(b).Owns(skin));
                ActionReply r = null;
                b.EquipSkin(skin.id, x => r = x);
                Assert.IsTrue(r.ok, skin.id + ": " + r.message);
                Assert.AreEqual(skin.id, r.state.EquippedSkin(g.id, slot));
                b.EquipSkin(Skins.MonthSkin(2027, 1, g.id, slot).id, x => r = x);
                Assert.IsFalse(r.ok, "January's chest was not opened");
                b.BuySkin(skin.id, true, x => r = x);
                Assert.IsFalse(r.ok, "a month's set is never sold");
                b.EquipSkin(Skins.ForGame(g.id).Find(k => k.slot == slot && k.tier == SkinTier.Default).id, x => r = x);
                Assert.IsNull(r.state.EquippedSkin(g.id, slot), "the default look can be put back on");
            }
            foreach (var bad in new[] { "exclusive.2026_12", "exclusive.2026_13/carrom/Board", "exclusive.2026_12/carrom/Dice", "exclusive.2026_12/chess/Board", "exclusive.2026_12/carrom/Board/x", "", null })
                Assert.IsNull(Skins.Find(bad), "not a skin: " + bad);
            var gems = new HashSet<string>();
            for (var m = 1; m <= 12; m++) Assert.IsTrue(gems.Add(Skins.MonthSkin(2027, m, "carrom", "Board").colour), "every month has its own gem colour");
            Assert.AreEqual(Looks.Month, Skins.MonthLook, "the hub and the games use one word for it");
        }

        [Test]
        public void EverySkinChangesHowItsGameLooks()
        {
            var carrom = ModelSet.Load("Carrom").textures.ConvertAll(t => t.name);
            var pool = ModelSet.Load("Pool").textures.ConvertAll(t => t.name);
            var skins = new List<SkinDef>(Skins.All);
            foreach (var g in catalogue.games)
            foreach (var slot in Skins.SlotsFor(g.id))
                skins.Add(Skins.MonthSkin(2026, 12, g.id, slot));
            string Colours(IEnumerable<Color> list) => string.Join(" ", new List<Color>(list).ConvertAll(ColorUtility.ToHtmlStringRGB));
            string LookOf(SkinDef k)
            {
                // the games see no key and no colour for a default skin
                var look = k.tier == SkinTier.Default ? null : k.Look;
                var colour = k.tier == SkinTier.Default ? (Color?)null : Theme.Hex(k.colour);
                var gem = colour ?? Theme.Diamond;
                switch (k.gameId + "/" + k.slot)
                {
                    case "carrom/Board":
                        CollectionAssert.Contains(carrom, "carrom_surface_" + k.Look);
                        CollectionAssert.Contains(carrom, "carrom_frame_" + k.Look);
                        return k.Look;
                    case "carrom/Striker":
                        if (look == Looks.Month) CollectionAssert.Contains(carrom, "carrom_coin_striker_" + look);
                        return look ?? "default";
                    case "pool/Table":
                        CollectionAssert.Contains(pool, "pool_felt_" + k.Look);
                        CollectionAssert.Contains(pool, "pool_rail_" + k.Look);
                        return k.Look;
                    case "pool/Cue":
                        CollectionAssert.Contains(pool, "pool_cue_" + k.Look.Replace("_cue", ""));
                        return k.Look;
                    case "ludo/Board":
                        Looks.LudoBoard(look, gem, out var cell, out var frame);
                        return Colours(new[] { cell, frame });
                    case "ludo/Dice":
                    case "snakes_ladders/Dice": return Colours(new[] { Looks.Dice(look, colour) });
                    case "snakes_ladders/Board":
                        var board = Looks.SnakesLook(look, gem);
                        return Colours(new[] { board.cellA, board.cellB, board.frame });
                    case "snakes_ladders/Snake": return Colours(Looks.Snakes(look, gem, Looks.SnakesLook(null, gem)));
                    case "block_fit/Blocks": return Colours(Looks.Blocks(look, gem));
                    case "bubble_burst/Bubbles": return Colours(Looks.Bubbles(look)) + (look == Looks.Month ? " gold rims" : "");
                    case "blade_spin/Blade": return Colours(new[] { Looks.Blade(look, colour) });
                    case "blade_spin/Log":
                        var art = Looks.Log(look, out _);
                        Assert.IsNotNull(Art.Get(art), art);
                        return art;
                    case "juice_slash/Trail": return Colours(new[] { Looks.Trail(colour) }) + (look == Looks.Month ? " gold" : "");
                    default:
                        Assert.Fail("no look for " + k.id);
                        return null;
                }
            }
            var seen = new Dictionary<string, string>();
            foreach (var k in skins)
            {
                var key = k.gameId + "/" + k.slot + ": " + LookOf(k);
                Assert.IsFalse(seen.TryGetValue(key, out var twin), k.id + " looks just like " + twin);
                seen[key] = k.id;
            }
        }

        [Test]
        public void SkinsArePaidWithOneCurrencyOrTheOther()
        {
            var b = Backend("\"coins\":5000,\"diamonds\":100");
            ActionReply r = null;
            b.BuySkin("carrom.red_lacquer", false, x => r = x);
            Assert.IsTrue(r.ok);
            Assert.AreEqual(5000 - 1500, r.state.coins);
            Assert.AreEqual(100, r.state.diamonds, "a coin purchase leaves diamonds alone");
            Assert.AreEqual("carrom.red_lacquer", r.state.EquippedSkin("carrom", "Board"), "a bought skin is equipped");

            b.BuySkin("carrom.ice_rink", true, x => r = x);
            Assert.IsTrue(r.ok);
            Assert.AreEqual(50, r.state.diamonds);
            Assert.AreEqual(3500, r.state.coins, "a diamond purchase leaves coins alone");

            b.BuySkin("carrom.neon_night", true, x => r = x);
            Assert.IsFalse(r.ok, "50 diamonds do not buy a 150-diamond skin, and coins never top it up");
            Assert.AreEqual(3500, r.state.coins);

            b.BuySkin("carrom.classic_wood", false, x => r = x);
            Assert.IsFalse(r.ok, "default skins are not sold");
            b.EquipSkin("carrom.classic_wood", x => r = x);
            Assert.IsTrue(r.ok);
            Assert.IsNull(r.state.EquippedSkin("carrom", "Board"), "back to the default look");
        }

        [Test]
        public void LaunchSkinsAre5PerGame()
        {
            foreach (var g in catalogue.games)
            {
                var forSale = Skins.ForGame(g.id).FindAll(s => s.ForSale);
                Assert.AreEqual(5, forSale.Count, g.id + ": 5 skins for sale");
                Assert.AreEqual(2, forSale.FindAll(s => s.tier == SkinTier.Common).Count, g.id + ": 2 common");
                Assert.AreEqual(2, forSale.FindAll(s => s.tier == SkinTier.Rare).Count, g.id + ": 2 rare");
                Assert.AreEqual(1, forSale.FindAll(s => s.tier == SkinTier.Epic).Count, g.id + ": 1 epic");
            }
        }
    
        // ---------- coin packs ----------

        [Test]
        public void CoinPackPaysItsCoinsOncePerOrderAndNeverDiamonds()
        {
            var b = Backend();
            var before = StateOf(b);
            var receipt = new PurchaseReceipt { productId = "tapzy.coins.medium", orderId = "GPA.1234-5678", purchaseToken = "t", store = "GooglePlay" };
            ActionReply r = null;
            b.CreditPurchase(receipt, x => r = x);
            Assert.IsTrue(r.ok);
            Assert.AreEqual(4500, r.coins);
            Assert.AreEqual(before.coins + 4500, r.state.coins);
            Assert.AreEqual(before.diamonds, r.state.diamonds, "a purchase never pays diamonds");
            Assert.AreEqual(before.embers, r.state.embers, "or Embers");

            b.CreditPurchase(receipt, x => r = x);
            Assert.IsTrue(r.ok, "a repeat is acknowledged, so the store can consume the purchase");
            Assert.AreEqual(0, r.coins, "but it pays nothing twice");
            Assert.AreEqual(before.coins + 4500, r.state.coins);
        }

        [Test]
        public void UnknownPacksAreRejected()
        {
            var b = Backend();
            ActionReply r = null;
            b.CreditPurchase(new PurchaseReceipt { productId = "tapzy.diamonds.big", orderId = "GPA.1" }, x => r = x);
            Assert.IsFalse(r.ok);
            b.CreditPurchase(new PurchaseReceipt { productId = "tapzy.coins.small", orderId = "" }, x => r = x);
            Assert.IsFalse(r.ok, "an order needs its id");
        }

        [Test]
        public void RefundTakesTheCoinsBackAsFarAsTheWalletGoes()
        {
            var b = Backend();
            var start = StateOf(b).coins;
            b.CreditPurchase(new PurchaseReceipt { productId = "tapzy.coins.small", orderId = "GPA.A" }, _ => { });
            Assert.AreEqual(1500, b.RefundPurchase("GPA.A"));
            Assert.AreEqual(start, StateOf(b).coins);
            Assert.AreEqual(0, b.RefundPurchase("GPA.A"), "a refund is applied once");

            // coins already spent: the wallet goes to zero, never below
            b.CreditPurchase(new PurchaseReceipt { productId = "tapzy.coins.small", orderId = "GPA.B" }, _ => { });
            ActionReply bought = null;
            b.BuySkin("carrom.red_lacquer", false, x => bought = x); // a common skin: 1,500 coins
            Assert.IsTrue(bought.ok, bought.message);
            var left = StateOf(b).coins;
            Assert.AreEqual(Mathf.Min(1500, left), b.RefundPurchase("GPA.B"));
            Assert.GreaterOrEqual(StateOf(b).coins, 0);
        }

        [Test]
        public void PacksMatchTheDesign()
        {
            CollectionAssert.AreEqual(new[] { "tapzy.coins.small", "tapzy.coins.medium", "tapzy.coins.large", "tapzy.coins.mega" },
                System.Array.ConvertAll(Economy.CoinPacks, p => p.id));
            CollectionAssert.AreEqual(new[] { 1500, 4500, 10000, 22000 }, System.Array.ConvertAll(Economy.CoinPacks, p => p.coins));
            CollectionAssert.AreEqual(new[] { 19, 49, 99, 199 }, System.Array.ConvertAll(Economy.CoinPacks, p => p.rupees));
        }
}
}
