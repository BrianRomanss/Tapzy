using System;

namespace Tapzy.GameKit
{
    /// <summary>
    /// Catalogue entry for a mini-game. Tapzy > Setup Project reads this to create the game's
    /// scene and its GameDefinition asset, so adding a game never touches hub code.
    /// </summary>
    [AttributeUsage(AttributeTargets.Class)]
    public sealed class MiniGameAttribute : Attribute
    {
        /// <summary>Stable id, lower_snake_case. Never change it after release.</summary>
        public string Id { get; }
        public string Title { get; }

        /// <summary>"Arcade" (solo score-chaser) or "Board" (turn-based, bots and pass-and-play). Drives the Games page chips.</summary>
        public string Kind = "Arcade";

        /// <summary>Most diamonds this game pays in one day (GDD v2 economy). Enforced by the backend.</summary>
        public int DiamondLimit = 3;

        /// <summary>
        /// Solo games whose win is a score: reaching Target1 pays 1 diamond, Target2 pays 2.
        /// 0 means the game decides its own win (cleared level, boss log, match win).
        /// </summary>
        public int Target1 = 0;
        public int Target2 = 0;

        /// <summary>Board games: diamonds for beating a Medium bot, a Hard bot, and an online opponent. Easy bots pay none.</summary>
        public int WinMedium = 1;
        public int WinHard = 2;
        public int WinOnline = 2;

        /// <summary>Board games: false when the bot has no decisions to make (Snakes &amp; Ladders), so there is no level to pick.</summary>
        public bool BotLevels = true;

        /// <summary>Board games: the game supports two or more people taking turns on one phone.</summary>
        public bool PassAndPlay = false;

        /// <summary>Board games: the game plays online 1v1 (Quick Match, Private Room) through its OnlineLink.</summary>
        public bool Online = false;

        /// <summary>Board games: most bot opponents the game can seat (Ludo 3, the 1v1 games 1).</summary>
        public int MaxBots = 1;

        /// <summary>Board games: fewest players at the table. With MaxBots + 1 above 2, the mode screen offers a player count.</summary>
        public int MinPlayers = 2;

        /// <summary>Board games: rule sets offered on the mode screen, comma-separated, default first ("Quick,Classic"). Empty = none.</summary>
        public string Variants = "";

        /// <summary>One line for each of the <see cref="Variants"/>, separated by "|", shown under them on the mode screen.</summary>
        public string VariantNotes = "";

        /// <summary>Tile colour on the home grid, RRGGBB.</summary>
        public string Colour = "7C5CFF";

        /// <summary>Position on the home grid, ascending.</summary>
        public int Order = 100;

        /// <summary>
        /// False keeps the game in the project but out of the app: no tile, no scene in the build,
        /// no missions. Run Tapzy > Setup Project after changing it.
        /// </summary>
        public bool Enabled = true;

        /// <summary>Anti-cheat: a result is rejected above ScoreBase + MaxScorePerSecond * duration.</summary>
        public float MaxScorePerSecond = 100f;
        public float ScoreBase = 0f;

        /// <summary>Anti-cheat: shortest round that can honestly happen, in seconds.</summary>
        public float MinDuration = 1f;

        /// <summary>Score an average player reaches after a few tries; used for "beat N points" missions.</summary>
        public int MissionScore = 100;

        public MiniGameAttribute(string id, string title)
        {
            Id = id;
            Title = title;
        }
    }
}
