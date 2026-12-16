using System;
using System.Collections.Generic;
using Tapzy.Contract;
using UnityEngine;

namespace Tapzy.GameKit.Match
{
    /// <summary>
    /// Plays a board game's <see cref="TurnManager{TMove}"/> online. Every move made on this phone (tapped, a
    /// timeout's or a stand-in bot's) is posted to the match log through <see cref="MatchLink"/>; every log
    /// entry, this phone's own included, is applied in log order. So both phones see exactly the same moves,
    /// and a phone that rejoins catches up by replaying the log from the start.
    ///
    /// Dice come from the server: a move that rolls (<c>rollsDice</c>) is posted with a request for a die, and
    /// the game reads the result from <see cref="LastDice"/> when the move is applied (GDD: nobody can fake a 6).
    ///
    /// Disconnects (GDD): a player whose phone has not been heard from for <see cref="AwaySeconds"/> gets a
    /// stand-in bot, played on this phone and logged under their seat; when they come back the seat is theirs again.
    /// </summary>
    public sealed class OnlineLink<TMove>
    {
        public const float AwaySeconds = 30f;

        [Serializable]
        class Wrap
        {
            public TMove m;
        }

        readonly TurnManager<TMove> match;
        readonly Func<TMove, bool> rollsDice;
        readonly Func<int, ITurnPlayer<TMove>> standIn;
        readonly Queue<MatchMove> inbox = new Queue<MatchMove>();
        readonly bool[] covered;
        int applied;

        /// <summary>The die the server rolled for the move being applied (1 to 6), or 0.</summary>
        public int LastDice { get; private set; }

        /// <summary>Log entries waiting behind the one being applied: the game is catching up (a rejoin) and may skip animations.</summary>
        public int Behind => inbox.Count;

        public int Applied => applied;

        /// <param name="rollsDice">True for a move whose outcome is a die roll (Ludo's roll, every Snakes move).</param>
        /// <param name="standIn">A bot for a seat whose player has gone away; null leaves the seat waiting.</param>
        /// <param name="beforePost">
        /// Completes a move made on this phone before it goes into the log. The physics games play the shot out here
        /// and attach every piece's resting place (GDD: the shooter's phone uploads the final positions).
        /// </param>
        public OnlineLink(TurnManager<TMove> match, Func<TMove, bool> rollsDice = null, Func<int, ITurnPlayer<TMove>> standIn = null,
            Func<int, TMove, TMove> beforePost = null)
        {
            this.match = match;
            this.rollsDice = rollsDice;
            this.standIn = standIn;
            covered = new bool[match.Count];
            match.Outbox = (seat, move) =>
            {
                if (beforePost != null) move = beforePost(seat, move);
                MatchLink.Send(seat, Encode(move), rollsDice != null && rollsDice(move));
            };
            match.ClockRuns = seat => seat == MatchLink.LocalSeat || covered[seat];
            MatchLink.Listen(m => inbox.Enqueue(m));
        }

        public static string Encode(TMove move) => JsonUtility.ToJson(new Wrap { m = move });
        public static TMove Decode(string json) => JsonUtility.FromJson<Wrap>(json).m;

        /// <summary>Call every frame from the game's OnTick, before the match's own Tick.</summary>
        public void Tick()
        {
            CoverAbsentPlayers();
            while (inbox.Count > 0)
            {
                var next = inbox.Peek();
                if (next.seq < applied)
                {
                    inbox.Dequeue(); // already applied (a repeat from a poll)
                    continue;
                }
                if (next.seq > applied || !match.ReadyFor(next.seat)) break; // a gap, or the game is still animating
                inbox.Dequeue();
                applied++;
                LastDice = next.dice;
                match.ApplyLogged(next.seat, Decode(next.data));
            }
        }

        void CoverAbsentPlayers()
        {
            if (standIn == null || match.Over) return;
            for (var seat = 0; seat < covered.Length; seat++)
            {
                if (seat == MatchLink.LocalSeat) continue;
                var away = MatchLink.SecondsAway(seat) > AwaySeconds;
                if (away && !covered[seat])
                {
                    covered[seat] = true;
                    match.Replace(seat, standIn(seat));
                }
                else if (!away && covered[seat])
                {
                    covered[seat] = false;
                    var name = seat < MatchLink.Names.Length ? MatchLink.Names[seat] : "Player " + (seat + 1);
                    match.Replace(seat, new RemotePlayer<TMove>(name));
                }
            }
        }

        /// <summary>True while a bot stands in for this seat's absent player.</summary>
        public bool Covered(int seat) => seat >= 0 && seat < covered.Length && covered[seat];
    }
}
