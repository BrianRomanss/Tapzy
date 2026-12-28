using System;
using System.Collections.Generic;

namespace Tapzy.Core
{
    /// <summary>A coin pack sold through Google Play billing (GDD: Monetisation). Coins only, never diamonds.</summary>
    public class CoinPack
    {
        /// <summary>The Play Console product id (a consumable).</summary>
        public string id;
        public string name;
        public int coins;
        /// <summary>The GDD's starting price in rupees, shown until the store reports the real local price.</summary>
        public int rupees;
    }

    /// <summary>A purchase the store reported, sent to the backend to be checked and credited once.</summary>
    [Serializable]
    public class PurchaseReceipt
    {
        public string productId;
        /// <summary>Google's order id (GPA.xxxx), or the test store's transaction id.</summary>
        public string orderId;
        /// <summary>What the server checks with the Google Play Developer API.</summary>
        public string purchaseToken;
        /// <summary>"GooglePlay", or "fake" for the editor's test store.</summary>
        public string store;
    }

    /// <summary>
    /// Starting values from GDD v2 (Dec 2026). The server keeps its own copy (functions/src/rules.ts);
    /// keep the two in step. The client copy is used by the local stand-in and for display.
    /// </summary>
    public static class Economy
    {
        // ----- coin packs: Google Play billing, coins only (the GDD's starting prices) -----
        public static readonly CoinPack[] CoinPacks =
        {
            new CoinPack { id = "tapzy.coins.small", name = "Small", coins = 1500, rupees = 19 },
            new CoinPack { id = "tapzy.coins.medium", name = "Medium", coins = 4500, rupees = 49 },
            new CoinPack { id = "tapzy.coins.large", name = "Large", coins = 10000, rupees = 99 },
            new CoinPack { id = "tapzy.coins.mega", name = "Mega", coins = 22000, rupees = 199 },
        };

        public static CoinPack PackFor(string productId) => System.Array.Find(CoinPacks, p => p.id == productId);

        // ----- diamonds: the only currency that becomes a gift card -----
        public const int DiamondsPerRupee = 300;
        /// <summary>Shown on Home as "diamonds today x / 50": the 34 the games can pay plus 16 from daily missions.</summary>
        public const int DiamondsDailyMax = 50;

        // ----- coins: every finished round, win or lose -----
        public const int SoloCoinsMin = 10, SoloCoinsMax = 40;
        public const int BotMatchCoins = 30, OnlineMatchCoins = 50, PassAndPlayCoins = 20;

        // ----- monthly calendar -----
        public const int CheckInBase = 50, CheckInPerStreakDay = 10, CheckInMax = 150;
        public static readonly int[] ChestAt = { 7, 14, 21, 28 };
        public static readonly int[] ChestDiamonds = { 10, 15, 20, 30 };
        /// <summary>Embers for the 1st, 2nd and 3rd restore in a month. A 4th is not allowed.</summary>
        public static readonly int[] RestoreCost = { 5, 10, 20 };

        // ----- Embers: only from missions, only for restoring calendar days -----
        public const int EmberCap = 30;

        // ----- missions -----
        public const int DailyMissions = 3, WeeklyMissions = 5;
        public const int DailyMissionDiamonds = 4, DailyMissionCoins = 50, DailyMissionEmbers = 1;
        public const int DailyBonusDiamonds = 4, DailyBonusEmbers = 1;
        public const int WeeklyMissionDiamonds = 8, WeeklyMissionCoins = 200, WeeklyMissionEmbers = 2;

        // ----- daily spin: coins only, the server picks the wedge before the wheel moves -----
        public static readonly int[] SpinCoins = { 20, 40, 60, 100, 150, 200, 300, 500 };
        public static readonly int[] SpinChance = { 25, 22, 18, 14, 10, 6, 3, 2 };

        // ----- multiplayer -----
        /// <summary>Private rooms pay diamonds for this many wins a day against the same opponent.</summary>
        public const int PrivateRoomDiamondWins = 2;

        // ----- skins: every skin has a coin price and a diamond price; the player pays with one -----
        public const int CommonCoins = 1500, CommonDiamonds = 50;
        public const int RareCoins = 4000, RareDiamonds = 150;
        public const int EpicCoins = 8000, EpicDiamonds = 300;

        // ----- misc -----
        public const int LeaderboardReward = 2000;
        public const int LeaderboardWinners = 10;
        public const int RedeemMinAccountAgeDays = 14;
        public const int InterstitialEveryRounds = 3;

        /// <summary>Coins for checking in today: 50 plus 10 per day of the streak so far, up to 150.</summary>
        public static int CheckInCoins(int streakBefore) =>
            Math.Min(CheckInMax, CheckInBase + CheckInPerStreakDay * Math.Max(0, streakBefore));

        /// <summary>Embers for the next restore this month, or -1 when no restore is left.</summary>
        public static int RestoreCostFor(int restoresUsed) =>
            restoresUsed >= 0 && restoresUsed < RestoreCost.Length ? RestoreCost[restoresUsed] : -1;
    }

    public enum MissionType
    {
        PlayDifferentGames,   // play N different games (today, or this week)
        ScoreInGame,          // reach a score in one solo game
        FinishGame,           // finish N rounds or matches of one game
        WinGame,              // win N times in one game (board: a match; solo: the round's target)
        WinHardBot,           // win N matches against a Hard bot, any game
        CheckInDays           // check in N days this week
    }

    [Serializable]
    public class MissionState
    {
        public string id;
        public MissionType type;
        public string gameId;
        public int target;
        public int progress;
        public bool completed;
        public bool claimed;
        public bool weekly;
        public string description;
        public int coins;
        public int diamonds;
        public int embers;
    }

    /// <summary>One game's diamonds today, against its own daily limit.</summary>
    [Serializable]
    public class GameDay
    {
        public string gameId;
        public int diamondsToday;
        public int limit;
        public int rounds;

        public int Left => Math.Max(0, limit - diamondsToday);
    }

    /// <summary>This month's check-in calendar, ready to draw. Days are day-of-month numbers (1..31).</summary>
    [Serializable]
    public class CalendarState
    {
        public int year;
        public int month;
        public string monthName;
        public int daysInMonth;
        /// <summary>Weekday of the 1st: 0 = Monday ... 6 = Sunday.</summary>
        public int firstWeekday;
        public int today;
        public bool checkedInToday;
        /// <summary>Coins today's check-in pays (0 once checked in).</summary>
        public int todayCoins;
        /// <summary>Every check-in this month, real or restored.</summary>
        public List<int> checkedDays = new List<int>();
        public List<int> restoredDays = new List<int>();
        /// <summary>Past days this month with no check-in. Each can be restored with Embers.</summary>
        public List<int> missedDays = new List<int>();
        public int checkIns;
        public List<int> chestsOpened = new List<int>();
        public int restoresUsed;
        /// <summary>Embers the next restore costs; -1 when none is left this month.</summary>
        public int nextRestoreCost;
        /// <summary>Consecutive days checked in, carried across months.</summary>
        public int streak;
        /// <summary>The most recent missed day (0 if none) and what the streak would become if it were restored.</summary>
        public int latestMissed;
        public int streakIfRestored;

        public bool IsChecked(int day) => checkedDays.Contains(day);
        public bool IsMissed(int day) => missedDays.Contains(day);
        public bool ChestOpen(int index) => chestsOpened.Contains(index);
        public bool ChestReady(int index) => !ChestOpen(index) && checkIns >= Economy.ChestAt[index];

        /// <summary>Index of the next chest not yet reached, or -1 when all four are reached.</summary>
        public int NextChest()
        {
            for (var i = 0; i < Economy.ChestAt.Length; i++)
                if (checkIns < Economy.ChestAt[i]) return i;
            return -1;
        }
    }

    [Serializable]
    public class SpinState
    {
        public bool freeReady;
        public bool adReady;
        /// <summary>Coins from the last spin, and whether it was today.</summary>
        public int lastCoins;
        public bool lastWasToday;
    }

    [Serializable]
    public class EquippedSkin
    {
        /// <summary>gameId + "/" + slot</summary>
        public string key;
        public string skinId;
    }

    /// <summary>Everything the hub displays. Always comes from the backend, never computed by the UI.</summary>
    [Serializable]
    public class PlayerState
    {
        public string playerId;
        public string displayName;
        public bool isGuest;
        public bool linkedGoogle;
        public bool linkedPhone;
        /// <summary>The Google email or masked phone number the account is signed in with.</summary>
        public string accountLabel;
        public int accountAgeDays;
        public int sessions;

        public int coins;
        public int diamonds;
        public int embers;

        /// <summary>All diamonds earned today: games, missions and chests.</summary>
        public int diamondsToday;
        public int diamondsDailyMax;
        public List<GameDay> games = new List<GameDay>();

        public CalendarState calendar = new CalendarState();
        public SpinState spin = new SpinState();

        public List<MissionState> missions = new List<MissionState>();
        public List<MissionState> weekly = new List<MissionState>();
        public bool dailyBonusClaimed;
        /// <summary>Seconds until the daily missions reset (midnight).</summary>
        public int dailyResetSeconds;

        public List<BestScore> bests = new List<BestScore>();
        public List<string> ownedSkins = new List<string>();
        public List<EquippedSkin> equipped = new List<EquippedSkin>();

        /// <summary>The last game played, for Home's Continue card. Empty before the first round.</summary>
        public string lastGameId;

        /// <summary>The player's latest gift card requests, newest first.</summary>
        public List<RedemptionInfo> redemptions = new List<RedemptionInfo>();
        /// <summary>One-off messages from the server (prizes, redemption updates). Shown once.</summary>
        public List<string> notices = new List<string>();

        public int Streak => calendar != null ? calendar.streak : 0;

        public GameDay Game(string gameId)
        {
            foreach (var g in games)
                if (g.gameId == gameId)
                    return g;
            return null;
        }

        public int DiamondsLeft(string gameId) => Game(gameId)?.Left ?? 0;

        public int DiamondsLeftAllGames()
        {
            var n = 0;
            foreach (var g in games) n += g.Left;
            return n;
        }

        public int DiamondLimitAllGames()
        {
            var n = 0;
            foreach (var g in games) n += g.limit;
            return n;
        }

        public bool DailyMissionsAllDone()
        {
            if (missions.Count == 0) return false;
            foreach (var m in missions)
                if (!m.completed)
                    return false;
            return true;
        }

        public int BestFor(string gameId)
        {
            foreach (var b in bests)
                if (b.gameId == gameId)
                    return b.best;
            return 0;
        }

        public bool Owns(string skinId) => ownedSkins.Contains(skinId);
        public bool Owns(SkinDef skin) => skin.tier == SkinTier.Default || ownedSkins.Contains(skin.OwnId);

        /// <summary>The equipped skin id for a game's slot, or null for the default look.</summary>
        public string EquippedSkin(string gameId, string slot)
        {
            var key = gameId + "/" + slot;
            foreach (var e in equipped)
                if (e.key == key)
                    return e.skinId;
            return null;
        }
    }

    [Serializable]
    public class BestScore
    {
        public string gameId;
        public int best;
        public string week;
        public int weekBest;
    }

    [Serializable]
    public class CoinLine
    {
        public string label;
        public int coins;
    }

    [Serializable]
    public class RedemptionInfo
    {
        public string id;
        public string brand;
        public int rupees;
        public int price;
        public string status; // pending, sent, rejected
        public string code;
        public string note;
        public string day;
    }

    // The reply classes are [Serializable] so the online backend can read them from JSON.

    /// <summary>The server's answer to a submitted round. The result screen shows exactly this.</summary>
    [Serializable]
    public class RoundReply
    {
        public bool accepted;
        public string rejectReason;
        public string gameId;
        public int score;
        public int personalBest;
        /// <summary>The best before this round, for "Previous best".</summary>
        public int previousBest;
        public bool newBest;
        /// <summary>The round counted as a win (match won, or the solo target reached).</summary>
        public bool won;

        public int coinsEarned;
        public int diamondsEarned;
        /// <summary>One line on why the round paid what it did: "1,500 points: 1 diamond", "Easy bots pay coins only"...</summary>
        public string diamondNote;
        public int gameDiamondsToday;
        public int gameDiamondLimit;
        public int diamondsToday;
        public int diamondsDailyMax;

        /// <summary>Coins a rewarded ad would add on top of this round (0 = no offer).</summary>
        public int doubleCoins;
        /// <summary>Missions this round completed (ready to claim).</summary>
        public List<string> missionsDone = new List<string>();
        public List<CoinLine> lines = new List<CoinLine>();
        public PlayerState state;
    }

    [Serializable]
    public class SpinReply
    {
        public bool ok;
        public string message;
        /// <summary>Index into Economy.SpinCoins, picked before the wheel moves.</summary>
        public int wedge;
        public int coins;
        public PlayerState state;
    }

    [Serializable]
    public class LeaderboardEntry
    {
        public int rank;
        public string name;
        public int score;
        public bool isPlayer;
    }

    [Serializable]
    public class Leaderboard
    {
        public string gameId;
        public List<LeaderboardEntry> top = new List<LeaderboardEntry>();
        public LeaderboardEntry player; // null until the player has a score this week
    }

    [Serializable]
    public class GiftCard
    {
        public string id;
        public string brand;
        public int rupees;
        /// <summary>Price in diamonds.</summary>
        public int price;
    }

    [Serializable]
    public class ActionReply
    {
        public bool ok;
        public string message;
        public int coins;    // granted by this action, if any
        public int diamonds; // granted by this action, if any
        public int embers;   // granted by this action, if any
        public PlayerState state;
    }

    // ---------- online matches ----------

    /// <summary>An online match this player is in: seats are numbered the same on every phone.</summary>
    [Serializable]
    public class MatchInfo
    {
        public string matchId;
        public string gameId;
        /// <summary>This player's seat (0 moves first).</summary>
        public int seat;
        public List<string> names = new List<string>();
        /// <summary>The match's shared seed (the same opening on every phone).</summary>
        public long seed;
        public bool privateRoom;
    }

    [Serializable]
    public class MatchReply
    {
        /// <summary>"waiting", "matched", "none", "signin" (sign in first) or "offline".</summary>
        public string status;
        public bool ok;
        public string message;
        public MatchInfo match;

        public bool Matched => status == "matched" && match != null && !string.IsNullOrEmpty(match.matchId);
    }

    [Serializable]
    public class RoomReply
    {
        public bool ok;
        public string code;
        public string message;
    }

    [Serializable]
    public class LogEntry
    {
        public int seq;
        public int seat;
        public string data;
        public int dice;
    }

    [Serializable]
    public class PollReply
    {
        /// <summary>"live", "over", or "gone".</summary>
        public string status;
        public List<LogEntry> moves = new List<LogEntry>();
        /// <summary>Seconds since each seat's phone was heard from.</summary>
        public List<int> away = new List<int>();
        /// <summary>Each seat's latest emote. Empty from a server that does not know emotes yet.</summary>
        public List<EmoteEntry> emotes = new List<EmoteEntry>();
    }

    [Serializable]
    public class EmoteEntry
    {
        /// <summary>Which of the six, or -1 for none so far.</summary>
        public int e = -1;
        /// <summary>When it was sent, by the server's clock (ms).</summary>
        public long at;
    }

    [Serializable]
    public class MoveReply
    {
        public bool ok;
        public string message;
        public int dice;
        public int seq;
    }

    /// <summary>Answer to a Google or phone sign-in step.</summary>
    public class SignInReply
    {
        public bool ok;
        /// <summary>True after a code was texted: the player must type it in next.</summary>
        public bool needsCode;
        /// <summary>
        /// True when the login belonged to an existing Tapzy account, which replaced the guest
        /// account on this phone (for example after a reinstall).
        /// </summary>
        public bool switchedAccount;
        public string message;
        public PlayerState state;
    }
}
