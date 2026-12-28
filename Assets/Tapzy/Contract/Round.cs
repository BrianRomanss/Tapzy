using System;

namespace Tapzy.Contract
{
    /// <summary>How a round is played. Solo games are always Solo; board games pick one on the mode screen.</summary>
    public enum GameMode { Solo = 0, Bot = 1, PassAndPlay = 2, Online = 3 }

    /// <summary>Bot strength. Easy bots pay coins only, so nobody can farm the weakest opponent.</summary>
    public enum BotLevel { Easy = 0, Medium = 1, Hard = 2 }

    /// <summary>The mode a round starts in, chosen by the hub before the game scene loads.</summary>
    [Serializable]
    public struct RoundMode
    {
        public GameMode play;
        public BotLevel level;
        /// <summary>Number of bot opponents (board games with more than one opponent, such as Ludo).</summary>
        public int bots;
        /// <summary>Online match id; empty otherwise.</summary>
        public string matchId;
        /// <summary>Online private room (a friend typed the code), which pays diamonds for 2 wins a day per opponent.</summary>
        public bool privateRoom;
        /// <summary>Players at the table, this phone's player included (board games). 0 = the game's default.</summary>
        public int seats;
        /// <summary>Game-specific rule set picked on the mode screen, as an index into the game's Variants (Ludo: 0 Quick, 1 Classic).</summary>
        public int variant;
        /// <summary>
        /// Online: this phone's seat. Seats are numbered the same on every phone (the player who queued
        /// or opened the room first is seat 0 and moves first), so a match plays out identically everywhere.
        /// </summary>
        public int localSeat;

        public static RoundMode OnlineMatch(string matchId, int localSeat, int seats, bool privateRoom) =>
            new RoundMode { play = GameMode.Online, matchId = matchId, localSeat = localSeat, seats = seats, privateRoom = privateRoom };

        public static RoundMode Solo => new RoundMode { play = GameMode.Solo };
        public static RoundMode VsBot(BotLevel level, int bots = 1, int variant = 0) =>
            new RoundMode { play = GameMode.Bot, level = level, bots = bots, seats = bots + 1, variant = variant };
        public static RoundMode SamePhone(int seats = 2, int variant = 0) =>
            new RoundMode { play = GameMode.PassAndPlay, seats = seats, variant = variant };

        /// <summary>Players at the table: <see cref="seats"/> if set, else bots + 1, never below <paramref name="min"/> or above <paramref name="max"/>.</summary>
        public int Seats(int min, int max)
        {
            var n = seats > 0 ? seats : bots + 1;
            return n < min ? min : n > max ? max : n;
        }
    }

    /// <summary>The one thing a mini-game hands back to the hub.</summary>
    [Serializable]
    public struct GameResult
    {
        public string gameId;
        public int score;
        public float duration;
        public long seed;

        public GameMode mode;
        public BotLevel level;
        /// <summary>Board games: the player won the match. Solo games: the game's own target was reached.</summary>
        public bool won;
        /// <summary>
        /// Solo games that decide their own win (Bubble Pop stars, Blade Spin boss logs): 1 or 2.
        /// Score-target games leave it 0; the backend works it out from the score.
        /// </summary>
        public int tier;
        /// <summary>
        /// Solo games with a score target that also have a mode with their own win (Bubble Pop levels):
        /// true when this round's <see cref="tier"/> decides the diamonds instead of the score.
        /// </summary>
        public bool ownWin;
        /// <summary>1 = first. 0 when not ranked.</summary>
        public int placement;
        /// <summary>A gameplay item (continue, undo, extra life) was used: the round pays coins only.</summary>
        public bool usedItem;
        /// <summary>Online opponent's player id, for the private-room limit.</summary>
        public string opponentId;
        public bool privateRoom;
        /// <summary>Online: the match this result belongs to. The server pays diamonds only when both players' results agree.</summary>
        public string matchId;
    }

    /// <summary>The look the player equipped for one slot of a game ("Board", "Dice", "Trail"...). Cosmetic only.</summary>
    public struct SkinChoice
    {
        /// <summary>The skin's key without the game id: "red_lacquer", "gold_dice".</summary>
        public string id;
        /// <summary>Its main colour, RRGGBB.</summary>
        public string colour;
    }

    /// <summary>
    /// The whole surface between the hub and a mini-game. The hub calls Begin before loading a
    /// game scene; the game reads Seed and Mode, then calls Report (round over) or Abandon (player quit).
    /// Nothing here mentions coins, diamonds, missions or gift cards, and it must stay that way.
    /// </summary>
    public static class Round
    {
        public static bool Active { get; private set; }
        public static string GameId { get; private set; }
        public static long Seed { get; private set; }
        public static RoundMode Mode { get; private set; } = RoundMode.Solo;
        /// <summary>The player's best score in this game before the round (0 if none), so the game can cheer when it falls.</summary>
        public static int Best { get; private set; }

        /// <summary>Score-target games: the scores that pay the first and second diamond (0 = none), so the game can show the next one coming.</summary>
        public static int Target1 { get; private set; }
        public static int Target2 { get; private set; }

        /// <summary>How many diamonds this game can still pay today (the game's own limit and the daily cap), so a target is only cheered as a diamond when one is really coming.</summary>
        public static int DiamondsLeft { get; private set; }

        /// <summary>Set by the hub: the player's own name, for the VS intro and their face. Empty when a game runs on its own.</summary>
        public static string PlayerName { get; set; }

        /// <summary>Set by the hub. Shows a rewarded ad and calls back with whether it was watched.</summary>
        public static Action<Action<bool>> ContinueProvider;

        static readonly System.Collections.Generic.Dictionary<string, SkinChoice> skins =
            new System.Collections.Generic.Dictionary<string, SkinChoice>();

        /// <summary>
        /// The skin equipped for a slot of this game, or null for the default look. Skins change looks and
        /// sounds only, never physics, aim lines, dice or score.
        /// </summary>
        public static SkinChoice? Skin(string slot) => skins.TryGetValue(slot, out var s) ? s : (SkinChoice?)null;

        static Action<GameResult> onResult;
        static Action onAbandon;

        public static bool CanOfferContinue => Active && ContinueProvider != null;

        public static void Begin(string gameId, long seed, RoundMode mode, Action<GameResult> result, Action abandon, int best = 0,
            System.Collections.Generic.IDictionary<string, SkinChoice> equipped = null, int target1 = 0, int target2 = 0, int diamondsLeft = 0)
        {
            Target1 = target1;
            Target2 = target2;
            DiamondsLeft = diamondsLeft;
            skins.Clear();
            if (equipped != null)
                foreach (var pair in equipped)
                    skins[pair.Key] = pair.Value;
            GameId = gameId;
            Seed = seed;
            Mode = mode;
            Best = best;
            onResult = result;
            onAbandon = abandon;
            Active = true;
        }

        /// <summary>Round over. The game fills in score, duration and how it went; Round adds the id, seed and mode.</summary>
        public static void Report(GameResult result)
        {
            if (!Active) return;
            Active = false;
            var cb = onResult;
            onResult = null;
            onAbandon = null;
            result.gameId = GameId;
            result.seed = Seed;
            result.mode = Mode.play;
            result.level = Mode.level;
            result.privateRoom = Mode.privateRoom;
            result.matchId = Mode.matchId;
            cb?.Invoke(result);
        }

        public static void Report(int score, float duration) => Report(new GameResult { score = score, duration = duration });

        public static void Abandon()
        {
            if (!Active) return;
            Active = false;
            var cb = onAbandon;
            onResult = null;
            onAbandon = null;
            cb?.Invoke();
        }

        public static void RequestContinue(Action<bool> done)
        {
            if (CanOfferContinue) ContinueProvider(done);
            else done?.Invoke(false);
        }
    }
}
