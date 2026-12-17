using System;

namespace Tapzy.GameKit.Match
{
    /// <summary>
    /// A person on this phone. The game's input code hands the move in with <see cref="Submit"/>
    /// when the player taps; in pass-and-play every seat is a LocalPlayer.
    /// </summary>
    public sealed class LocalPlayer<TMove> : ITurnPlayer<TMove>
    {
        public string Name { get; }
        public SeatKind Kind => SeatKind.Local;

        /// <summary>The open turn, or null while it is someone else's turn.</summary>
        public Turn<TMove> Turn { get; private set; }

        public bool MyTurn => Turn != null && Turn.Open;

        public LocalPlayer(string name) => Name = name;

        public void TakeTurn(Turn<TMove> turn) => Turn = turn;
        public void Tick(float dt) { }
        public void EndTurn() => Turn = null;

        /// <summary>Plays the player's move. Returns false if it is not their turn.</summary>
        public bool Submit(TMove move)
        {
            var t = Turn;
            Turn = null;
            return t != null && t.Submit(move);
        }
    }

    /// <summary>
    /// A computer opponent. It waits its think time, then asks the game for a move. The game's
    /// <c>decide</c> function holds the rules (and uses <see cref="Bot.PicksRandom"/>, <see cref="Bot.AimError"/>
    /// and the round's seeded generator), so the same bot class serves every board game.
    /// </summary>
    public sealed class BotPlayer<TMove> : ITurnPlayer<TMove>
    {
        readonly Func<Bot, TMove> decide;
        Turn<TMove> turn;
        float wait;

        public Bot Bot { get; }
        public string Name => Bot.Label;
        public SeatKind Kind => SeatKind.Bot;

        /// <summary>
        /// Seconds the bot waits before it moves, asked when its turn starts (after the game's TurnStarted,
        /// so a game can time it to an animation it set up there, like a bot lining up a shot).
        /// </summary>
        public Func<Bot, float> ThinkTime { get; set; }

        /// <param name="thinkTime">Seconds before the bot moves; defaults to <see cref="Bot.ThinkTime"/>. Tests pass a fixed value.</param>
        public BotPlayer(Bot bot, Func<Bot, TMove> decide, Func<Bot, float> thinkTime = null)
        {
            Bot = bot;
            this.decide = decide;
            ThinkTime = thinkTime ?? (b => b.ThinkTime());
        }

        public void TakeTurn(Turn<TMove> t)
        {
            turn = t;
            wait = ThinkTime(Bot);
        }

        public void Tick(float dt)
        {
            if (turn == null) return;
            wait -= dt;
            if (wait > 0f) return;
            var t = turn;
            turn = null;
            t.Submit(decide(Bot)); // decided now, not when the turn began, so it sees the board as it is
        }

        public void EndTurn() => turn = null;
    }

    /// <summary>
    /// A player on another phone. Stub until online play (v1.1): the network adapter will call
    /// <see cref="Deliver"/> when that player's move arrives. Never shown with "(CPU)", and never a bot in disguise.
    /// </summary>
    public sealed class RemotePlayer<TMove> : ITurnPlayer<TMove>
    {
        Turn<TMove> turn;

        public string Name { get; }
        public SeatKind Kind => SeatKind.Remote;
        public bool Waiting => turn != null && turn.Open;

        public RemotePlayer(string name) => Name = name;

        public void TakeTurn(Turn<TMove> t) => turn = t;
        public void Tick(float dt) { }
        public void EndTurn() => turn = null;

        /// <summary>The remote player's move arrived. Returns false if their turn is no longer open.</summary>
        public bool Deliver(TMove move)
        {
            var t = turn;
            turn = null;
            return t != null && t.Submit(move);
        }
    }
}
