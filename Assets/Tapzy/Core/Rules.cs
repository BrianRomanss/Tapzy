using System;
using Tapzy.Contract;

namespace Tapzy.Core
{
    /// <summary>
    /// The pure reward rules of GDD v2: what a finished round is worth before the daily limits.
    /// No state, no storage, so the local stand-in, the server port and the tests all agree.
    /// </summary>
    public static class Rules
    {
        /// <summary>Why a result is not acceptable for this game, or null when its mode fits the game.</summary>
        public static string CheckMode(GameDefinition def, GameResult r)
        {
            if (def.IsBoard && r.mode == GameMode.Solo) return "This game is played against someone.";
            if (!def.IsBoard && r.mode != GameMode.Solo) return "This game is played solo.";
            if (r.mode == GameMode.PassAndPlay && !def.passAndPlay) return "Pass and Play is not available for this game yet.";
            return null;
        }

        /// <summary>
        /// Diamonds this result is worth before the game's daily limit, and one line saying why.
        /// Every game pays only for a win. Pass-and-play, Easy bots and continued rounds pay none.
        /// </summary>
        public static int DiamondsFor(GameDefinition def, GameResult r, out string note)
        {
            if (def.IsBoard)
            {
                if (r.mode == GameMode.PassAndPlay)
                {
                    note = "Pass and Play pays coins only";
                    return 0;
                }
                if (!r.won)
                {
                    note = "Win to earn diamonds";
                    return 0;
                }
                if (r.usedItem)
                {
                    note = "A round with a gameplay item pays coins only";
                    return 0;
                }
                if (r.mode == GameMode.Online)
                {
                    note = "Online win: " + Plural(def.winOnline);
                    return def.winOnline;
                }
                if (!def.botLevels)
                {
                    note = "Win vs bots: " + Plural(def.winMedium);
                    return def.winMedium;
                }
                switch (r.level)
                {
                    case BotLevel.Easy:
                        note = "Easy bots pay coins only";
                        return 0;
                    case BotLevel.Hard:
                        note = "Hard win: " + Plural(def.winHard);
                        return def.winHard;
                    default:
                        note = "Medium win: " + Plural(def.winMedium);
                        return def.winMedium;
                }
            }

            var tier = SoloTier(def, r);
            if (tier == 0)
            {
                note = r.ownWin ? "Earn more stars to get diamonds"
                    : def.target1 > 0 ? "Reach " + def.target1.ToString("N0") + " points to earn a diamond" : "Reach the target to earn diamonds";
                return 0;
            }
            if (r.usedItem)
            {
                note = "Continued rounds pay coins only";
                return 0;
            }
            note = def.target1 > 0 && !r.ownWin
                ? (tier >= 2 ? def.target2 : def.target1).ToString("N0") + " points: " + Plural(tier)
                : "Target reached: " + Plural(tier);
            return tier;
        }

        /// <summary>
        /// Solo games: 0, 1 or 2. Score-target games compare the score with their targets; the rest,
        /// and rounds played in a mode with its own win (<see cref="GameResult.ownWin"/>), report their
        /// own tier (stars, boss logs), which is capped at 2.
        /// </summary>
        public static int SoloTier(GameDefinition def, GameResult r)
        {
            if (def.target1 > 0 && !r.ownWin)
            {
                if (def.target2 > 0 && r.score >= def.target2) return 2;
                return r.score >= def.target1 ? 1 : 0;
            }
            return Math.Max(0, Math.Min(2, r.tier));
        }

        /// <summary>A win, for missions and the result screen. Pass-and-play is never a win: one person can play every side.</summary>
        public static bool IsWin(GameDefinition def, GameResult r)
        {
            if (def.IsBoard) return r.won && r.mode != GameMode.PassAndPlay;
            return SoloTier(def, r) > 0;
        }

        /// <summary>Coins for finishing, win or lose. Solo rounds pay 10 to 40 by score.</summary>
        public static int CoinsFor(GameDefinition def, GameResult r)
        {
            switch (r.mode)
            {
                case GameMode.Bot: return Economy.BotMatchCoins;
                case GameMode.Online: return Economy.OnlineMatchCoins;
                case GameMode.PassAndPlay: return Economy.PassAndPlayCoins;
            }
            var reference = def.target2 > 0 ? def.target2 : def.target1 > 0 ? def.target1 * 2 : Math.Max(1, def.missionScore * 2);
            var t = Math.Max(0f, Math.Min(1f, (float)r.score / reference));
            return Economy.SoloCoinsMin + (int)Math.Round((Economy.SoloCoinsMax - Economy.SoloCoinsMin) * t);
        }

        /// <summary>Private rooms pay diamonds for 2 wins a day against the same friend, so two friends cannot trade wins all day.</summary>
        public static bool PrivateRoomPays(int earlierWinsToday) => earlierWinsToday < Economy.PrivateRoomDiamondWins;

        /// <summary>The wedge a spin lands on, by the published odds. The server calls this before the wheel moves.</summary>
        public static int PickSpinWedge(Random rng)
        {
            var total = 0;
            foreach (var c in Economy.SpinChance) total += c;
            var roll = rng.Next(total);
            for (var i = 0; i < Economy.SpinChance.Length; i++)
            {
                roll -= Economy.SpinChance[i];
                if (roll < 0) return i;
            }
            return 0;
        }

        static string Plural(int diamonds) => diamonds == 1 ? "1 diamond" : diamonds + " diamonds";
    }
}
