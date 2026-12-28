using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Tapzy.Contract;
using UnityEngine;

namespace Tapzy.Core
{
    /// <summary>
    /// The offline stand-in for the server (functions/src/rules.ts is its port). It applies the real GDD v2 rules (three
    /// currencies, per-game diamond limits, calendar, spin, missions, skins) but saves to the
    /// device and trusts the device clock, so it can be cheated by editing the save file or the
    /// clock. That is expected: the Firebase backend replaces this class and nothing else changes.
    /// Redemption is deliberately not available here.
    /// </summary>
    public class LocalBackend : IBackend
    {
        [Serializable]
        class Save
        {
            public string playerId;
            public string displayName;
            public string createdDay;
            public int sessions;

            public int coins;
            public int diamonds;
            public int embers;

            // today
            public string day;
            public int diamondsToday;
            public List<GameDay> games = new List<GameDay>();
            public List<string> limitHitYesterday = new List<string>();
            public List<MissionState> missions = new List<MissionState>();
            public bool dailyBonusClaimed;
            public List<OpponentWins> privateWins = new List<OpponentWins>();

            // this week
            public string week;
            public List<MissionState> weekly = new List<MissionState>();
            public List<string> gamesThisWeek = new List<string>();

            // calendar: day numbers since 2000-01-01, kept across months for the streak
            public List<int> checkedDays = new List<int>();
            public List<int> restoredDays = new List<int>();
            public string month;
            public List<int> chestsOpened = new List<int>();
            public int restoresUsed;

            // spin
            public bool freeSpinUsed;
            public bool adSpinUsed;
            public int lastSpinCoins;
            public string lastSpinDay;

            public List<BestScore> bests = new List<BestScore>();
            public List<long> openSeeds = new List<long>();
            public string lastGameId;

            public int lastRoundCoins; // what a "double it" ad would pay again; 0 once used

            public List<string> ownedSkins = new List<string>();
            public List<EquippedSkin> equipped = new List<EquippedSkin>();

            /// <summary>Every coin pack credited, by order id: a repeat is never paid twice, and a refund can find it.</summary>
            public List<PurchaseLog> purchases = new List<PurchaseLog>();
        }

        [Serializable]
        class PurchaseLog
        {
            public string orderId, productId, store;
            public int coins;
            public long at;
            public bool refunded;
            public int clawedBack;
        }

        [Serializable]
        class OpponentWins
        {
            public string opponentId;
            public int wins;
        }

        static readonly string[] BotNames =
        {
            "Aarav", "Diya", "Kabir", "Meera", "Rohan", "Isha", "Vivaan", "Anaya", "Arjun", "Sara",
            "Dev", "Kiara", "Reyansh", "Myra", "Aditya", "Zoya", "Ishaan", "Tara", "Krish", "Naina"
        };

        static readonly DateTime Epoch = new DateTime(2000, 1, 1);

        readonly GameCatalogue catalogue;
        readonly string path;
        readonly Func<DateTime> clock;
        readonly System.Random seedRng = new System.Random();
        Save save;

        public LocalBackend(GameCatalogue catalogue)
            : this(catalogue, Path.Combine(Application.persistentDataPath, "tapzy_save_v2.json"), () => DateTime.Now)
        {
        }

        /// <summary>For tests: a save file of its own and a clock that can be moved.</summary>
        public LocalBackend(GameCatalogue catalogue, string savePath, Func<DateTime> clock)
        {
            this.catalogue = catalogue;
            path = savePath;
            this.clock = clock;
            Load();
        }

        // ---------- IBackend ----------

        public bool Online => false;

        const string OfflineSignIn = "Sign-in needs the online version of Tapzy.";

        public void SignInWithGoogle(Action<SignInReply> done) =>
            done?.Invoke(new SignInReply { message = OfflineSignIn, state = State() });

        public void SendPhoneCode(string phoneNumber, Action<SignInReply> done) =>
            done?.Invoke(new SignInReply { message = OfflineSignIn, state = State() });

        public void VerifyPhoneCode(string code, Action<SignInReply> done) =>
            done?.Invoke(new SignInReply { message = OfflineSignIn, state = State() });

        public void SignIn(Action<PlayerState> done)
        {
            save.sessions++;
            Roll();
            Write();
            done?.Invoke(State());
        }

        public void GetState(Action<PlayerState> done)
        {
            if (Roll()) Write();
            done?.Invoke(State());
        }

        // ---------- calendar ----------

        public void CheckIn(Action<ActionReply> done)
        {
            Roll();
            var reply = new ActionReply();
            var today = DayNumber(Today);
            if (save.checkedDays.Contains(today)) reply.message = "Already checked in today.";
            else
            {
                var coins = Economy.CheckInCoins(StreakEndingAt(today - 1));
                save.checkedDays.Add(today);
                save.coins += coins;
                reply.ok = true;
                reply.coins = coins;
                reply.message = "+" + coins + " coins";
                UpdateCheckInMissions();
                Write();
            }
            reply.state = State();
            done?.Invoke(reply);
        }

        public void RestoreDay(int dayOfMonth, Action<ActionReply> done)
        {
            Roll();
            var reply = new ActionReply();
            var t = Today;
            var cost = Economy.RestoreCostFor(save.restoresUsed);
            if (dayOfMonth < 1 || dayOfMonth >= t.Day) reply.message = "Only a missed day earlier this month can be restored.";
            else
            {
                var n = DayNumber(new DateTime(t.Year, t.Month, dayOfMonth));
                if (save.checkedDays.Contains(n)) reply.message = "That day is already checked in.";
                else if (n < CreatedDayNumber()) reply.message = "You joined Tapzy after that day.";
                else if (cost < 0) reply.message = "No restores left this month.";
                else if (save.embers < cost) reply.message = "You need " + cost + " Embers. Missions pay Embers.";
                else
                {
                    // Embers only: no coins, bought or earned, can ever restore a day (ground rule 2)
                    save.embers -= cost;
                    save.restoresUsed++;
                    save.checkedDays.Add(n);
                    save.restoredDays.Add(n);
                    reply.ok = true;
                    reply.message = "Day restored";
                    UpdateCheckInMissions();
                    Write();
                }
            }
            reply.state = State();
            done?.Invoke(reply);
        }

        public void OpenChest(int index, Action<ActionReply> done)
        {
            Roll();
            var reply = new ActionReply();
            var checkIns = CheckInsThisMonth();
            if (index < 0 || index >= Economy.ChestAt.Length) reply.message = "No such chest.";
            else if (save.chestsOpened.Contains(index)) reply.message = "Already opened.";
            else if (checkIns < Economy.ChestAt[index]) reply.message = (Economy.ChestAt[index] - checkIns) + " more check-ins to open this chest.";
            else
            {
                save.chestsOpened.Add(index);
                reply.diamonds = Economy.ChestDiamonds[index];
                GrantDiamonds(reply.diamonds, false);
                if (index == Economy.ChestAt.Length - 1)
                {
                    var exclusive = Skins.MonthlyExclusiveId(Today.Year, Today.Month);
                    if (!save.ownedSkins.Contains(exclusive)) save.ownedSkins.Add(exclusive);
                }
                reply.ok = true;
                reply.message = "+" + reply.diamonds + " diamonds";
                Write();
            }
            reply.state = State();
            done?.Invoke(reply);
        }

        // ---------- spin ----------

        public void Spin(bool afterAd, Action<SpinReply> done)
        {
            Roll();
            var reply = new SpinReply();
            if (!afterAd && save.freeSpinUsed) reply.message = "Today's free spin is used. Come back tomorrow!";
            else if (afterAd && !save.freeSpinUsed) reply.message = "Use the free spin first.";
            else if (afterAd && save.adSpinUsed) reply.message = "That was today's extra spin.";
            else
            {
                if (afterAd) save.adSpinUsed = true;
                else save.freeSpinUsed = true;
                // picked here, before the wheel moves; the wheel only shows it. Coins only, never diamonds.
                reply.wedge = Rules.PickSpinWedge(seedRng);
                reply.coins = Economy.SpinCoins[reply.wedge];
                save.coins += reply.coins;
                save.lastSpinCoins = reply.coins;
                save.lastSpinDay = save.day;
                reply.ok = true;
                reply.message = "+" + reply.coins + " coins";
                Write();
            }
            reply.state = State();
            done?.Invoke(reply);
        }

        // ---------- missions ----------

        public const string DailyBonusId = "daily_bonus";

        public void ClaimMission(string missionId, Action<ActionReply> done)
        {
            Roll();
            var reply = new ActionReply();
            if (missionId == DailyBonusId)
            {
                if (save.dailyBonusClaimed) reply.message = "Already claimed.";
                else if (save.missions.Count == 0 || !save.missions.TrueForAll(m => m.completed)) reply.message = "Finish all three daily missions first.";
                else
                {
                    save.dailyBonusClaimed = true;
                    reply.diamonds = Economy.DailyBonusDiamonds;
                    GrantDiamonds(reply.diamonds);
                    reply.embers = GrantEmbers(Economy.DailyBonusEmbers);
                    reply.ok = true;
                    reply.message = "+" + reply.diamonds + " diamonds";
                    Write();
                }
            }
            else
            {
                var m = save.missions.Find(x => x.id == missionId) ?? save.weekly.Find(x => x.id == missionId);
                if (m == null) reply.message = "That mission has ended.";
                else if (!m.completed) reply.message = "Finish the mission first.";
                else if (m.claimed) reply.message = "Already claimed.";
                else
                {
                    m.claimed = true;
                    save.coins += m.coins;
                    reply.coins = m.coins;
                    reply.diamonds = m.diamonds;
                    GrantDiamonds(m.diamonds, !m.weekly);
                    reply.embers = GrantEmbers(m.embers);
                    reply.ok = true;
                    reply.message = "+" + m.diamonds + " diamonds  +" + m.coins + " coins";
                    Write();
                }
            }
            reply.state = State();
            done?.Invoke(reply);
        }

        // ---------- rounds ----------

        public void StartRound(string gameId, Action<long> seed)
        {
            var bytes = new byte[8];
            seedRng.NextBytes(bytes);
            var s = BitConverter.ToInt64(bytes, 0);
            save.openSeeds.Add(s);
            while (save.openSeeds.Count > 8) save.openSeeds.RemoveAt(0);
            Write();
            seed?.Invoke(s);
        }

        public void SubmitResult(GameResult result, Action<RoundReply> done)
        {
            Roll();
            save.lastRoundCoins = 0;
            var reply = new RoundReply { gameId = result.gameId, score = result.score, diamondsDailyMax = Economy.DiamondsDailyMax };
            var def = catalogue != null ? catalogue.Find(result.gameId) : null;

            // the same checks the server will make
            if (def == null) reply.rejectReason = "Unknown game.";
            else if (!save.openSeeds.Remove(result.seed)) reply.rejectReason = "This round was already submitted.";
            else if (result.score < 0) reply.rejectReason = "Invalid score.";
            else if (result.duration < def.minDuration) reply.rejectReason = "Round was too short to count.";
            else if (result.score > def.scoreBase + def.maxScorePerSecond * result.duration) reply.rejectReason = "Score could not be verified.";
            else if (result.mode == GameMode.Online) reply.rejectReason = "Online matches need the Tapzy server.";
            else reply.rejectReason = Rules.CheckMode(def, result);

            if (reply.rejectReason != null)
            {
                reply.personalBest = reply.previousBest = BestFor(result.gameId).best;
                Write();
                reply.state = State();
                done?.Invoke(reply);
                return;
            }

            reply.accepted = true;
            save.lastGameId = def.id;

            // best scores (solo games rank by score; board games keep their match score too)
            var best = BestFor(def.id);
            var week = WeekKey();
            if (best.week != week)
            {
                best.week = week;
                best.weekBest = 0;
            }
            best.weekBest = Math.Max(best.weekBest, result.score);
            reply.previousBest = best.best;
            if (result.score > best.best)
            {
                reply.newBest = best.best > 0;
                best.best = result.score;
            }
            reply.personalBest = best.best;

            var day = GameDayFor(def);
            day.rounds++;
            if (!save.gamesThisWeek.Contains(def.id)) save.gamesThisWeek.Add(def.id);

            // coins: every finished round, win or lose (nobody loses to a winner)
            var coins = Rules.CoinsFor(def, result);
            save.coins += coins;
            AddLine(reply, result.mode == GameMode.Solo ? "Round finished" : "Match finished", coins);
            save.lastRoundCoins = coins;
            reply.doubleCoins = coins;

            // diamonds: wins only, inside this game's daily limit
            reply.won = Rules.IsWin(def, result);
            var raw = Rules.DiamondsFor(def, result, out var note);
            if (raw > 0 && result.privateRoom && !string.IsNullOrEmpty(result.opponentId))
            {
                var ow = save.privateWins.Find(x => x.opponentId == result.opponentId);
                if (ow == null) save.privateWins.Add(ow = new OpponentWins { opponentId = result.opponentId });
                var allowed = Rules.PrivateRoomPays(ow.wins);
                ow.wins++;
                if (!allowed)
                {
                    raw = 0;
                    note = "Private rooms pay diamonds for " + Economy.PrivateRoomDiamondWins + " wins a day per friend";
                }
            }
            var paid = Math.Min(raw, day.Left);
            if (raw > 0 && paid < raw) note = paid > 0 ? note + " (" + paid + " left today)" : def.title + " limit reached today";
            day.diamondsToday += paid;
            GrantDiamonds(paid);
            reply.diamondsEarned = paid;
            reply.diamondNote = note;
            reply.gameDiamondsToday = day.diamondsToday;
            reply.gameDiamondLimit = day.limit;

            // missions
            foreach (var m in save.missions) Progress(m, def, result, reply.won, reply);
            foreach (var m in save.weekly) Progress(m, def, result, reply.won, reply);

            reply.diamondsToday = save.diamondsToday;
            Write();
            reply.state = State();
            done?.Invoke(reply);
        }

        public void DoubleRound(Action<ActionReply> done)
        {
            Roll();
            var reply = new ActionReply();
            if (save.lastRoundCoins <= 0) reply.message = "Nothing to double.";
            else
            {
                reply.coins = save.lastRoundCoins;
                save.coins += reply.coins;
                save.lastRoundCoins = 0;
                reply.ok = true;
                reply.message = "+" + reply.coins + " bonus coins";
                Write();
            }
            reply.state = State();
            done?.Invoke(reply);
        }

        // ---------- skins ----------

        public void BuySkin(string skinId, bool withDiamonds, Action<ActionReply> done)
        {
            var reply = new ActionReply();
            var skin = Skins.Find(skinId);
            if (skin == null) reply.message = "Unknown skin.";
            else if (!skin.ForSale) reply.message = "This skin is not for sale.";
            else if (save.ownedSkins.Contains(skinId)) reply.message = "You already own it.";
            else if (withDiamonds && save.diamonds < skin.DiamondPrice) reply.message = "Not enough diamonds.";
            else if (!withDiamonds && save.coins < skin.CoinPrice) reply.message = "Not enough coins.";
            else
            {
                // one currency or the other, never a mix
                if (withDiamonds) save.diamonds -= skin.DiamondPrice;
                else save.coins -= skin.CoinPrice;
                save.ownedSkins.Add(skinId);
                SetEquipped(skin);
                reply.ok = true;
                reply.message = skin.name + " is yours";
                Write();
            }
            reply.state = State();
            done?.Invoke(reply);
        }

        public void EquipSkin(string skinId, Action<ActionReply> done)
        {
            var reply = new ActionReply();
            var skin = Skins.Find(skinId);
            if (skin == null) reply.message = "Unknown skin.";
            else if (skin.tier != SkinTier.Default && !save.ownedSkins.Contains(skin.OwnId))
                reply.message = skin.tier == SkinTier.Exclusive ? "Open that month's 28-day chest first." : "Buy it first.";
            else
            {
                SetEquipped(skin);
                reply.ok = true;
                reply.message = skin.name + " equipped";
                Write();
            }
            reply.state = State();
            done?.Invoke(reply);
        }

        // ---------- coin packs ----------

        /// <summary>
        /// Offline stand-in for the server's check: credits a known pack once per order id. It cannot ask
        /// Google whether the token is real (the server does), so it is only for the editor and tests.
        /// </summary>
        public void CreditPurchase(PurchaseReceipt receipt, Action<ActionReply> done)
        {
            var reply = new ActionReply();
            var pack = receipt != null ? Economy.PackFor(receipt.productId) : null;
            if (pack == null || string.IsNullOrEmpty(receipt.orderId)) reply.message = "Unknown purchase.";
            else if (save.purchases.Exists(p => p.orderId == receipt.orderId))
            {
                reply.ok = true; // already credited: the store may be told it is done, nothing is paid again
                reply.message = "Already added.";
            }
            else
            {
                save.coins += pack.coins;
                save.purchases.Add(new PurchaseLog
                {
                    orderId = receipt.orderId, productId = pack.id, store = receipt.store, coins = pack.coins,
                    at = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()
                });
                reply.ok = true;
                reply.coins = pack.coins;
                reply.message = "+" + pack.coins.ToString("N0") + " coins!";
                Write();
            }
            reply.state = State();
            done?.Invoke(reply);
        }

        /// <summary>
        /// A pack was refunded (the server learns this from Google's voided purchases): its coins are taken
        /// back, as many as the wallet still holds. Returns the coins taken. Local only, for tests.
        /// </summary>
        public int RefundPurchase(string orderId)
        {
            var log = save.purchases.Find(p => p.orderId == orderId);
            if (log == null || log.refunded) return 0;
            log.refunded = true;
            log.clawedBack = Math.Min(log.coins, save.coins);
            save.coins -= log.clawedBack;
            Write();
            return log.clawedBack;
        }

        void SetEquipped(SkinDef skin)
        {
            var key = skin.gameId + "/" + skin.slot;
            save.equipped.RemoveAll(e => e.key == key);
            if (skin.tier != SkinTier.Default) save.equipped.Add(new EquippedSkin { key = key, skinId = skin.id });
        }

        // ---------- online matches: need the server ----------

        const string OnlineOnly = "Online play needs the Tapzy server.";

        public void QuickMatch(string gameId, Action<MatchReply> done) => done?.Invoke(new MatchReply { status = "offline", message = OnlineOnly });
        public void CancelMatch(string gameId) { }
        public void CreateRoom(string gameId, Action<RoomReply> done) => done?.Invoke(new RoomReply { message = OnlineOnly });
        public void JoinRoom(string code, Action<MatchReply> done) => done?.Invoke(new MatchReply { status = "offline", message = OnlineOnly });
        public void MatchStatus(Action<MatchReply> done) => done?.Invoke(new MatchReply { status = "none" });
        public void MatchPoll(string matchId, int since, Action<PollReply> done) => done?.Invoke(new PollReply { status = "gone" });
        public void MatchEmote(string matchId, int emote) { }
        public void MatchMove(string matchId, int seq, int seat, string data, bool rollDice, Action<MoveReply> done) =>
            done?.Invoke(new MoveReply { message = OnlineOnly });

        // ---------- the rest ----------

        public void GetLeaderboard(string gameId, Action<Leaderboard> done)
        {
            var board = new Leaderboard { gameId = gameId };
            var def = catalogue != null ? catalogue.Find(gameId) : null;
            var scale = def != null ? Math.Max(10, def.missionScore) : 100;
            var rng = new System.Random(Hash(WeekKey() + gameId));
            foreach (var botName in BotNames)
                board.top.Add(new LeaderboardEntry { name = botName, score = (int)(scale * (0.5 + rng.NextDouble() * 3.0)) });

            var best = BestFor(gameId);
            if (best.week == WeekKey() && best.weekBest > 0)
            {
                board.player = new LeaderboardEntry { name = save.displayName, score = best.weekBest, isPlayer = true };
                board.top.Add(board.player);
            }
            board.top.Sort((a, b) => b.score.CompareTo(a.score));
            for (var i = 0; i < board.top.Count; i++) board.top[i].rank = i + 1;
            done?.Invoke(board);
        }

        public void GetGiftCards(Action<List<GiftCard>> done)
        {
            var cards = new List<GiftCard>();
            foreach (var brand in new[] { "Amazon Pay", "Google Play" })
            foreach (var rupees in new[] { 10, 25, 50 })
                cards.Add(new GiftCard
                {
                    id = brand.Replace(" ", "").ToLowerInvariant() + "_" + rupees,
                    brand = brand,
                    rupees = rupees,
                    price = rupees * Economy.DiamondsPerRupee
                });
            done?.Invoke(cards);
        }

        public void RequestRedemption(string cardId, bool confirmedAdult, Action<ActionReply> done)
        {
            // No diamonds ever leave the local stand-in: redemption needs the server.
            done?.Invoke(new ActionReply
            {
                ok = false,
                message = "Gift cards open when Tapzy goes online. Your diamonds are safe until then.",
                state = State()
            });
        }

        /// <summary>Offline there is no server to send pushes: nothing to save.</summary>
        public void SetPushId(string id, bool on, Action<bool> done) => done?.Invoke(true);

        public void SetDisplayName(string name, Action<ActionReply> done)
        {
            name = (name ?? "").Trim();
            var reply = new ActionReply();
            if (name.Length < 3 || name.Length > 16) reply.message = "Use 3 to 16 characters.";
            else
            {
                save.displayName = name;
                Write();
                reply.ok = true;
                reply.message = "Saved.";
            }
            reply.state = State();
            done?.Invoke(reply);
        }

        public void DeleteMyData(Action<ActionReply> done)
        {
            try
            {
                if (File.Exists(path)) File.Delete(path);
            }
            catch (Exception e)
            {
                Debug.LogWarning("Tapzy: could not delete save: " + e.Message);
            }
            save = null;
            Load();
            save.sessions = 1;
            Roll();
            Write();
            done?.Invoke(new ActionReply { ok = true, message = "Your data was deleted.", state = State() });
        }

        // ---------- rules ----------

        /// <summary>
        /// Adds diamonds. Only games, daily missions and the daily bonus count toward "diamonds today" (the daily 50
        /// is 34 from games plus 16 from those); chests and weekly missions are extras on top, or a chest day would
        /// fill the bar and the games would think they could no longer pay.
        /// </summary>
        void GrantDiamonds(int n, bool countsToday = true)
        {
            if (n <= 0) return;
            save.diamonds += n;
            if (countsToday) save.diamondsToday += n;
        }

        /// <summary>Adds Embers up to the wallet cap of 30 and returns how many were added.</summary>
        int GrantEmbers(int n)
        {
            var granted = Mathf.Clamp(n, 0, Economy.EmberCap - save.embers);
            save.embers += granted;
            return granted;
        }

        static void AddLine(RoundReply reply, string label, int coins)
        {
            reply.lines.Add(new CoinLine { label = label, coins = coins });
            reply.coinsEarned += coins;
        }

        GameDay GameDayFor(GameDefinition def)
        {
            var d = save.games.Find(g => g.gameId == def.id);
            if (d == null) save.games.Add(d = new GameDay { gameId = def.id });
            d.limit = def.diamondLimit;
            return d;
        }

        void Progress(MissionState m, GameDefinition def, GameResult r, bool won, RoundReply reply)
        {
            if (m.completed) return;
            switch (m.type)
            {
                case MissionType.PlayDifferentGames:
                    m.progress = m.weekly ? save.gamesThisWeek.Count : save.games.FindAll(g => g.rounds > 0).Count;
                    break;
                case MissionType.ScoreInGame:
                    if (m.gameId == def.id) m.progress = Math.Max(m.progress, r.score);
                    break;
                case MissionType.FinishGame:
                    if (m.gameId == def.id) m.progress++;
                    break;
                case MissionType.WinGame:
                    if (m.gameId == def.id && won) m.progress++;
                    break;
                case MissionType.WinHardBot:
                    if (won && r.mode == GameMode.Bot && r.level == BotLevel.Hard && def.botLevels) m.progress++;
                    break;
                default:
                    return;
            }
            if (m.progress < m.target) return;
            m.progress = m.target;
            m.completed = true;
            reply.missionsDone.Add(m.description);
        }

        void UpdateCheckInMissions()
        {
            var monday = DayNumber(Today.AddDays(-SinceMonday(Today)));
            var count = save.checkedDays.FindAll(d => d >= monday && d <= DayNumber(Today)).Count;
            foreach (var m in save.weekly)
            {
                if (m.type != MissionType.CheckInDays || m.completed) continue;
                m.progress = Math.Min(m.target, count);
                m.completed = m.progress >= m.target;
            }
        }

        /// <summary>Starts a new day, week or month if the date changed. Returns true if anything was reset.</summary>
        bool Roll()
        {
            var changed = false;
            var t = Today;
            var today = DayKey(t);

            var month = t.ToString("yyyy-MM", CultureInfo.InvariantCulture);
            if (save.month != month)
            {
                // unopened chests are lost on the 1st; the streak carries on
                save.month = month;
                save.chestsOpened.Clear();
                save.restoresUsed = 0;
                changed = true;
            }

            var week = WeekKey();
            if (save.week != week || save.weekly.Count == 0)
            {
                save.week = week;
                save.gamesThisWeek.Clear();
                save.weekly = MakeWeekly();
                UpdateCheckInMissions();
                changed = true;
            }

            if (save.day != today)
            {
                save.limitHitYesterday.Clear();
                if (save.day == DayKey(t.AddDays(-1)))
                    foreach (var g in save.games)
                        if (g.limit > 0 && g.diamondsToday >= g.limit)
                            save.limitHitYesterday.Add(g.gameId);
                save.day = today;
                save.diamondsToday = 0;
                save.games.Clear();
                save.privateWins.Clear();
                save.freeSpinUsed = save.adSpinUsed = false;
                save.lastRoundCoins = 0;
                save.dailyBonusClaimed = false;
                save.missions = MakeDaily();
                changed = true;
            }
            else if (save.missions.Count == 0)
            {
                // there were no games in the catalogue earlier today
                save.missions = MakeDaily();
                changed |= save.missions.Count > 0;
            }

            // keep the calendar history bounded: a year is plenty for any streak display
            var cutoff = DayNumber(t) - 400;
            save.checkedDays.RemoveAll(d => d < cutoff);
            save.restoredDays.RemoveAll(d => d < cutoff);
            return changed;
        }

        List<GameDefinition> Games() => catalogue != null ? catalogue.games.FindAll(g => g != null) : new List<GameDefinition>();

        static string ShortTitle(GameDefinition g) => g.title.StartsWith("Tapzy ") ? g.title.Substring(6) : g.title;

        /// <summary>
        /// Three daily missions: at least one solo-game and one board-game mission, none online
        /// (not built yet), and never one for a game whose diamond limit the player hit yesterday.
        /// </summary>
        List<MissionState> MakeDaily()
        {
            var list = new List<MissionState>();
            var all = Games();
            if (all.Count == 0) return list;
            var pool = all.FindAll(g => !save.limitHitYesterday.Contains(g.id));
            if (pool.Count == 0) pool = all;
            var solo = pool.FindAll(g => !g.IsBoard);
            var board = pool.FindAll(g => g.IsBoard);
            if (solo.Count == 0) solo = all.FindAll(g => !g.IsBoard);
            if (board.Count == 0) board = all.FindAll(g => g.IsBoard);
            var rng = new System.Random(Hash(save.day + save.playerId));

            GameDefinition s = null, b = null;
            if (solo.Count > 0)
            {
                s = solo[rng.Next(solo.Count)];
                list.Add(Daily(MissionType.ScoreInGame, s.id, s.missionScore, "Score " + s.missionScore.ToString("N0") + " in " + ShortTitle(s)));
            }
            if (board.Count > 0)
            {
                b = board[rng.Next(board.Count)];
                list.Add(rng.Next(2) == 0
                    ? Daily(MissionType.FinishGame, b.id, 1, "Finish a " + ShortTitle(b) + " match")
                    : Daily(MissionType.WinGame, b.id, 1, "Win a " + ShortTitle(b) + " match"));
            }
            var others = pool.FindAll(g => g != s && g != b);
            if (others.Count > 0 && rng.Next(2) == 0)
            {
                var o = others[rng.Next(others.Count)];
                list.Add(o.IsBoard
                    ? Daily(MissionType.FinishGame, o.id, 2, "Finish 2 " + ShortTitle(o) + " matches")
                    : Daily(MissionType.FinishGame, o.id, 2, "Play 2 rounds of " + ShortTitle(o)));
            }
            else list.Add(Daily(MissionType.PlayDifferentGames, null, Math.Min(3, all.Count), "Play " + Math.Min(3, all.Count) + " different games"));

            for (var i = 0; i < list.Count; i++) list[i].id = "d" + save.day + "_" + i;
            return list;
        }

        List<MissionState> MakeWeekly()
        {
            var list = new List<MissionState>();
            var all = Games();
            if (all.Count == 0) return list;
            var rng = new System.Random(Hash(WeekKey() + save.playerId));
            var solo = all.FindAll(g => !g.IsBoard);
            var board = all.FindAll(g => g.IsBoard);

            list.Add(Weekly(MissionType.PlayDifferentGames, null, Math.Min(5, all.Count), "Play " + Math.Min(5, all.Count) + " different games"));
            if (board.Exists(g => g.botLevels)) list.Add(Weekly(MissionType.WinHardBot, null, 3, "Win 3 matches against a Hard bot"));
            list.Add(Weekly(MissionType.CheckInDays, null, 6, "Check in 6 days this week"));
            if (board.Count > 0)
            {
                var b = board[rng.Next(board.Count)];
                list.Add(Weekly(MissionType.FinishGame, b.id, 5, "Finish 5 " + ShortTitle(b) + " matches"));
            }
            if (solo.Count > 0)
            {
                var s = solo[rng.Next(solo.Count)];
                list.Add(Weekly(MissionType.WinGame, s.id, 5, "Reach the target in " + ShortTitle(s) + " 5 times"));
            }
            for (var i = 0; i < list.Count; i++) list[i].id = "w" + WeekKey() + "_" + i;
            return list;
        }

        static MissionState Daily(MissionType type, string gameId, int target, string description) => new MissionState
        {
            type = type, gameId = gameId, target = target, description = description,
            coins = Economy.DailyMissionCoins, diamonds = Economy.DailyMissionDiamonds, embers = Economy.DailyMissionEmbers
        };

        static MissionState Weekly(MissionType type, string gameId, int target, string description) => new MissionState
        {
            type = type, gameId = gameId, target = target, description = description, weekly = true,
            coins = Economy.WeeklyMissionCoins, diamonds = Economy.WeeklyMissionDiamonds, embers = Economy.WeeklyMissionEmbers
        };

        // ---------- calendar maths ----------

        int CreatedDayNumber() =>
            DateTime.TryParseExact(save.createdDay, DayFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? DayNumber(d) : DayNumber(Today);

        int StreakEndingAt(int dayNumber)
        {
            var n = 0;
            while (save.checkedDays.Contains(dayNumber - n)) n++;
            return n;
        }

        int CheckInsThisMonth()
        {
            var t = Today;
            var first = DayNumber(new DateTime(t.Year, t.Month, 1));
            var last = first + DateTime.DaysInMonth(t.Year, t.Month) - 1;
            return save.checkedDays.FindAll(d => d >= first && d <= last).Count;
        }

        CalendarState Calendar()
        {
            var t = Today;
            var todayN = DayNumber(t);
            var first = new DateTime(t.Year, t.Month, 1);
            var firstN = DayNumber(first);
            var c = new CalendarState
            {
                year = t.Year,
                month = t.Month,
                monthName = CultureInfo.InvariantCulture.DateTimeFormat.GetMonthName(t.Month),
                daysInMonth = DateTime.DaysInMonth(t.Year, t.Month),
                firstWeekday = SinceMonday(first),
                today = t.Day,
                checkedInToday = save.checkedDays.Contains(todayN),
                restoresUsed = save.restoresUsed,
                nextRestoreCost = Economy.RestoreCostFor(save.restoresUsed),
                chestsOpened = new List<int>(save.chestsOpened)
            };
            var joined = CreatedDayNumber();
            for (var d = 1; d <= c.daysInMonth; d++)
            {
                var n = firstN + d - 1;
                if (save.checkedDays.Contains(n))
                {
                    c.checkedDays.Add(d);
                    if (save.restoredDays.Contains(n)) c.restoredDays.Add(d);
                }
                else if (d < t.Day && n >= joined) c.missedDays.Add(d); // days before the player joined were never missed
            }
            c.checkIns = c.checkedDays.Count;
            c.streak = c.checkedInToday ? StreakEndingAt(todayN) : StreakEndingAt(todayN - 1);
            c.todayCoins = c.checkedInToday ? 0 : Economy.CheckInCoins(StreakEndingAt(todayN - 1));
            if (c.missedDays.Count > 0)
            {
                c.latestMissed = c.missedDays[c.missedDays.Count - 1];
                // the streak if that day were checked in: the run before it joins the run after it
                var missedN = firstN + c.latestMissed - 1;
                save.checkedDays.Add(missedN);
                c.streakIfRestored = c.checkedInToday ? StreakEndingAt(todayN) : StreakEndingAt(todayN - 1);
                save.checkedDays.Remove(missedN);
            }
            return c;
        }

        PlayerState State()
        {
            var created = DateTime.TryParseExact(save.createdDay, DayFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var cd) ? cd : Today;

            // copies, so UI code can never mutate the "server" data
            var copy = JsonUtility.FromJson<Lists>(JsonUtility.ToJson(new Lists
            {
                missions = save.missions, weekly = save.weekly, bests = save.bests, equipped = save.equipped
            }));

            var games = new List<GameDay>();
            foreach (var def in Games())
            {
                var d = save.games.Find(g => g.gameId == def.id);
                games.Add(new GameDay { gameId = def.id, limit = def.diamondLimit, diamondsToday = d?.diamondsToday ?? 0, rounds = d?.rounds ?? 0 });
            }

            var now = clock();
            return new PlayerState
            {
                playerId = save.playerId,
                displayName = save.displayName,
                isGuest = true,
                accountAgeDays = Math.Max(0, (int)(Today - created).TotalDays),
                sessions = save.sessions,
                coins = save.coins,
                diamonds = save.diamonds,
                embers = save.embers,
                diamondsToday = save.diamondsToday,
                diamondsDailyMax = Economy.DiamondsDailyMax,
                games = games,
                calendar = Calendar(),
                spin = new SpinState
                {
                    freeReady = !save.freeSpinUsed,
                    adReady = save.freeSpinUsed && !save.adSpinUsed,
                    lastCoins = save.lastSpinCoins,
                    lastWasToday = save.lastSpinDay == save.day
                },
                missions = copy.missions,
                weekly = copy.weekly,
                dailyBonusClaimed = save.dailyBonusClaimed,
                dailyResetSeconds = (int)(now.Date.AddDays(1) - now).TotalSeconds,
                bests = copy.bests,
                ownedSkins = new List<string>(save.ownedSkins),
                equipped = copy.equipped,
                lastGameId = save.lastGameId
            };
        }

        [Serializable]
        class Lists
        {
            public List<MissionState> missions;
            public List<MissionState> weekly;
            public List<BestScore> bests;
            public List<EquippedSkin> equipped;
        }

        BestScore BestFor(string gameId)
        {
            var b = save.bests.Find(x => x.gameId == gameId);
            if (b == null)
            {
                b = new BestScore { gameId = gameId };
                save.bests.Add(b);
            }
            return b;
        }

        // ---------- storage and time ----------

        DateTime Today => clock().Date;
        const string DayFormat = "yyyy-MM-dd";
        // invariant culture: the key must not depend on the phone's language or calendar
        static string DayKey(DateTime d) => d.ToString(DayFormat, CultureInfo.InvariantCulture);
        static int DayNumber(DateTime d) => (int)(d.Date - Epoch).TotalDays;
        static int SinceMonday(DateTime d) => ((int)d.DayOfWeek + 6) % 7;

        string WeekKey()
        {
            var d = Today;
            return DayKey(d.AddDays(-SinceMonday(d)));
        }

        static int Hash(string s)
        {
            unchecked
            {
                var h = (int)2166136261;
                foreach (var ch in s ?? "") h = (h ^ ch) * 16777619;
                return h;
            }
        }

        void Load()
        {
            try
            {
                if (File.Exists(path)) save = JsonUtility.FromJson<Save>(File.ReadAllText(path));
            }
            catch (Exception e)
            {
                Debug.LogWarning("Tapzy: save file unreadable, starting fresh: " + e.Message);
            }
            if (save == null || string.IsNullOrEmpty(save.playerId))
            {
                save = new Save
                {
                    playerId = Guid.NewGuid().ToString("N"),
                    displayName = "Player" + new System.Random().Next(1000, 9999),
                    createdDay = DayKey(Today)
                };
            }
        }

        void Write()
        {
            try
            {
                File.WriteAllText(path, JsonUtility.ToJson(save));
            }
            catch (Exception e)
            {
                Debug.LogWarning("Tapzy: could not save: " + e.Message);
            }
        }
    }
}
