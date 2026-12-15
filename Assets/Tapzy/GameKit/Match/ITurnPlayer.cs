namespace Tapzy.GameKit.Match
{
    /// <summary>Who sits in a seat. The rules code never needs to ask, but the screen does (whose avatar, a hand-off prompt).</summary>
    public enum SeatKind { Local, Bot, Remote }

    /// <summary>
    /// One seat at a board game. A person on this phone, a bot and a player on another phone all
    /// just "take a turn": the game writes its rules once and they work in every mode.
    /// <typeparamref name="TMove"/> is whatever one turn produces (a token to move, a shot to play).
    /// </summary>
    public interface ITurnPlayer<TMove>
    {
        /// <summary>Shown on screen. A bot's name always ends in "(CPU)".</summary>
        string Name { get; }

        SeatKind Kind { get; }

        /// <summary>This player's turn has started. Answer with <c>turn.Submit(move)</c>, now or on a later frame.</summary>
        void TakeTurn(Turn<TMove> turn);

        /// <summary>Called every frame while it is this player's turn and no move is in yet.</summary>
        void Tick(float dt);

        /// <summary>The turn ended without a move from this player (the timer ran out, or the match stopped).</summary>
        void EndTurn();
    }

    /// <summary>
    /// One open turn. It accepts a single move; anything submitted after that, or after the turn
    /// timed out, is ignored, so a late bot answer or a late network message cannot play twice.
    /// </summary>
    public sealed class Turn<TMove>
    {
        readonly System.Action<Turn<TMove>, TMove> submit;

        public int Seat { get; }
        /// <summary>Counts every turn of the match from 1, extra turns included.</summary>
        public int Number { get; }
        /// <summary>True when this is an extra turn for the same seat (a six in Ludo, a pocketed coin in Carrom).</summary>
        public bool Again { get; }
        public bool Open { get; private set; } = true;

        internal Turn(int seat, int number, bool again, System.Action<Turn<TMove>, TMove> submit)
        {
            Seat = seat;
            Number = number;
            Again = again;
            this.submit = submit;
        }

        /// <summary>Plays the move. Returns false if the turn was already closed.</summary>
        public bool Submit(TMove move)
        {
            if (!Open) return false;
            Open = false;
            submit(this, move);
            return true;
        }

        internal void Close() => Open = false;
    }
}
