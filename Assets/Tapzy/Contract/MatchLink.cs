using System;
using System.Collections.Generic;

namespace Tapzy.Contract
{
    /// <summary>One entry of an online match's move log, as every phone receives it.</summary>
    public struct MatchMove
    {
        /// <summary>Position in the log, from 0. Every phone applies the log in this order.</summary>
        public int seq;
        /// <summary>The seat that made the move (a bot standing in for an absent player uses that player's seat).</summary>
        public int seat;
        /// <summary>The game's own move, as JSON.</summary>
        public string data;
        /// <summary>A die the server rolled for this move (1 to 6), or 0. Dice never come from a phone (GDD).</summary>
        public int dice;
    }

    /// <summary>
    /// The pipe between an online game and the hub's match service, so games never touch the network:
    /// the game hands its moves to <see cref="Send"/>; the service posts them to the server's move log
    /// and passes every entry of the log back through <see cref="Deliver"/>, the game's own moves
    /// included. Plain C#, so tests can stand in for the other phone.
    /// </summary>
    public static class MatchLink
    {
        public static bool Active { get; private set; }
        public static string MatchId { get; private set; }
        public static int LocalSeat { get; private set; }
        /// <summary>The players' display names by seat.</summary>
        public static string[] Names { get; private set; } = new string[0];

        /// <summary>Set by the match service: posts (seat, move JSON, roll a die?) to the log.</summary>
        public static Action<int, string, bool> Sender;

        /// <summary>Seconds since a seat's phone was last heard from (0 for this phone). Set by the match service.</summary>
        public static Func<int, float> SecondsAway = _ => 0f;

        /// <summary>Log entries in order, the game's own included.</summary>
        public static event Action<MatchMove> Received;

        /// <summary>Set by the match service: sends one of the six emotes (0 to 5) to the other phone. Best effort: it may get lost.</summary>
        public static Action<int> EmoteSender;

        /// <summary>The other phone's emote: its seat and which one.</summary>
        public static event Action<int, int> EmoteReceived;

        public static void SendEmote(int emote) => EmoteSender?.Invoke(emote);
        public static void DeliverEmote(int seat, int emote) => EmoteReceived?.Invoke(seat, emote);

        static readonly List<MatchMove> backlog = new List<MatchMove>();

        public static void Begin(string matchId, int localSeat, string[] names)
        {
            Active = true;
            MatchId = matchId;
            LocalSeat = localSeat;
            Names = names ?? new string[0];
            backlog.Clear();
        }

        public static void End()
        {
            Active = false;
            MatchId = null;
            Sender = null;
            EmoteSender = null;
            EmoteReceived = null;
            SecondsAway = _ => 0f;
            backlog.Clear();
            Received = null;
        }

        public static void Send(int seat, string data, bool rollDice) => Sender?.Invoke(seat, data, rollDice);

        /// <summary>The service hands over a log entry. Entries that arrive before the game listens are kept for it.</summary>
        public static void Deliver(MatchMove move)
        {
            if (Received == null) backlog.Add(move);
            else Received(move);
        }

        /// <summary>The game starts listening: entries that arrived before (a rejoin) come first.</summary>
        public static void Listen(Action<MatchMove> onMove)
        {
            Received += onMove;
            var early = backlog.ToArray();
            backlog.Clear();
            foreach (var m in early) onMove(m);
        }
    }
}
