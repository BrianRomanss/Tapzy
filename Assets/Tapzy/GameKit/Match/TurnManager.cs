using System;
using System.Collections.Generic;

namespace Tapzy.GameKit.Match
{
    /// <summary>
    /// Runs the turns of a board game. It asks whichever player is active to take a turn, runs the
    /// turn timer, and hands each move to the game's rules through <c>onMove</c>. The game applies
    /// the move (animations and all), then says who goes next: <see cref="Next"/>, <see cref="Again"/>
    /// for an extra turn, or <see cref="Begin"/> for a specific seat. <see cref="Stop"/> ends the match.
    ///
    /// Plain C#: the game calls <see cref="Tick"/> from its OnTick, so pausing the game pauses the match.
    /// </summary>
    public sealed class TurnManager<TMove>
    {
        /// <summary>Remote seats that miss this many turns in a row get a bot in their place (GDD, disconnects).</summary>
        public const int MaxMissedTurns = 3;

        readonly ITurnPlayer<TMove>[] players;
        readonly int[] missed;
        readonly Action<int, TMove> onMove;
        int localSeats;
        bool timingOut;
        int lastLocalSeat = -1;

        /// <summary>Seconds per turn; 0 = no clock.</summary>
        public float TurnSeconds { get; set; }
        public TurnTimer Timer { get; } = new TurnTimer();

        public int Count => players.Length;
        public int Current { get; private set; } = -1;
        public ITurnPlayer<TMove> CurrentPlayer => Current >= 0 ? players[Current] : null;
        public Turn<TMove> CurrentTurn { get; private set; }
        /// <summary>Turns begun so far, extra turns included.</summary>
        public int TurnNumber { get; private set; }
        public bool Over { get; private set; }

        /// <summary>True while the active player has not moved yet (the game shows "Your turn", the timer ring...).</summary>
        public bool WaitingForMove => !Over && CurrentTurn != null && CurrentTurn.Open;

        /// <summary>
        /// Pass-and-play: the active seat is a different person on this phone than the last local seat,
        /// so the game should show "Pass to Player 2" before revealing anything.
        /// </summary>
        public bool NeedsHandOff { get; private set; }

        /// <summary>A turn began. Update whose-turn text, highlights and the timer ring here.</summary>
        public event Action<Turn<TMove>> TurnStarted;

        /// <summary>
        /// The clock ran out. The handler may play an automatic move with <c>CurrentTurn.Submit(...)</c>
        /// (Ludo moves the best token); if it does not, the turn passes to the next seat.
        /// </summary>
        public event Action<int> TimedOut;

        /// <summary>Gives a bot to a remote seat that missed <see cref="MaxMissedTurns"/> turns in a row. Null = no takeover.</summary>
        public Func<int, ITurnPlayer<TMove>> Takeover;

        /// <summary>
        /// Online (set by <see cref="OnlineLink{TMove}"/>): every move, tapped, a bot's or a timeout's, goes to the
        /// match log instead of being applied. The log hands it back through <see cref="ApplyLogged"/> on every phone,
        /// so all phones apply the same moves in the same order.
        /// </summary>
        public Action<int, TMove> Outbox;

        /// <summary>Online: whether this phone runs the turn clock for a seat. Another phone's seat waits for the log instead.</summary>
        public Func<int, bool> ClockRuns;

        bool awaitingLog;

        public TurnManager(IReadOnlyList<ITurnPlayer<TMove>> seats, Action<int, TMove> onMove, float turnSeconds = 0f)
        {
            if (seats == null || seats.Count == 0) throw new ArgumentException("a match needs at least one seat");
            players = new ITurnPlayer<TMove>[seats.Count];
            for (var i = 0; i < seats.Count; i++)
            {
                players[i] = seats[i] ?? throw new ArgumentException("seat " + i + " is empty");
                if (players[i].Kind == SeatKind.Local) localSeats++;
            }
            missed = new int[players.Length];
            this.onMove = onMove;
            TurnSeconds = turnSeconds;
        }

        public ITurnPlayer<TMove> this[int seat] => players[seat];

        /// <summary>Turns in a row that this seat let run out. Reset by any move the player makes.</summary>
        public int MissedTurns(int seat) => missed[seat];

        public void Start(int firstSeat = 0) => Begin(firstSeat);

        /// <summary>The next seat in order takes a turn.</summary>
        public void Next() => Begin((Current + 1) % players.Length);

        /// <summary>The same seat takes another turn.</summary>
        public void Again() => Begin(Current, true);

        /// <summary>Starts a turn for <paramref name="seat"/>. Any turn still open is closed first.</summary>
        public void Begin(int seat, bool again = false)
        {
            if (Over) return;
            if (seat < 0 || seat >= players.Length) throw new ArgumentOutOfRangeException(nameof(seat));
            CloseOpenTurn();

            var p = players[seat];
            NeedsHandOff = p.Kind == SeatKind.Local && localSeats > 1 && lastLocalSeat >= 0 && lastLocalSeat != seat;
            if (p.Kind == SeatKind.Local) lastLocalSeat = seat;

            Current = seat;
            awaitingLog = false;
            TurnNumber++;
            var turn = new Turn<TMove>(seat, TurnNumber, again, Submitted);
            CurrentTurn = turn;
            Timer.Start(TurnSeconds);
            TurnStarted?.Invoke(turn);
            if (turn.Open) p.TakeTurn(turn);
        }

        /// <summary>Swaps who sits in a seat (a bot taking over a dropped player). Their open turn passes to the newcomer.</summary>
        public void Replace(int seat, ITurnPlayer<TMove> player)
        {
            var old = players[seat];
            old.EndTurn();
            if (old.Kind == SeatKind.Local) localSeats--;
            players[seat] = player ?? throw new ArgumentNullException(nameof(player));
            if (player.Kind == SeatKind.Local) localSeats++;
            missed[seat] = 0;
            if (seat == Current && CurrentTurn != null && CurrentTurn.Open) player.TakeTurn(CurrentTurn);
        }

        /// <summary>Call every frame the game is live.</summary>
        public void Tick(float dt)
        {
            if (!WaitingForMove) return;
            var turn = CurrentTurn;
            players[turn.Seat].Tick(dt);
            if (!turn.Open) return;
            if (ClockRuns != null && !ClockRuns(turn.Seat)) return;
            if (!Timer.Tick(dt)) return;

            var seat = turn.Seat;
            missed[seat]++;
            timingOut = true;
            try { TimedOut?.Invoke(seat); }
            finally { timingOut = false; }

            // online, a turn is never passed silently: the other phones would not know. Every move comes through
            // the log, so the turn stays open (a local timeout plays an automatic move; a stand-in bot finishes its own).
            if (Outbox != null) return;

            var passes = turn.Open;
            turn.Close();
            players[seat].EndTurn();
            if (players[seat].Kind == SeatKind.Remote && missed[seat] >= MaxMissedTurns && Takeover != null)
                Replace(seat, Takeover(seat));
            if (passes && turn == CurrentTurn) Next();
        }

        /// <summary>The match is over: no more turns, and any pending bot or remote move is dropped.</summary>
        public void Stop()
        {
            CloseOpenTurn();
            Timer.Stop();
            Over = true;
        }

        void CloseOpenTurn()
        {
            if (CurrentTurn == null || !CurrentTurn.Open) return;
            CurrentTurn.Close();
            players[CurrentTurn.Seat].EndTurn();
        }

        void Submitted(Turn<TMove> turn, TMove move)
        {
            if (Over || turn != CurrentTurn) return;
            Timer.Stop();
            if (!timingOut) missed[turn.Seat] = 0; // an automatic move on timeout still counts as missed
            if (Outbox != null)
            {
                // online: posted to the log; applied when the log hands it back
                awaitingLog = true;
                Outbox(turn.Seat, move);
                return;
            }
            onMove?.Invoke(turn.Seat, move);
        }

        /// <summary>Online: true when the next log entry, for <paramref name="seat"/>, can be applied now.</summary>
        public bool ReadyFor(int seat) =>
            !Over && seat == Current && CurrentTurn != null && (CurrentTurn.Open || awaitingLog);

        /// <summary>Online: applies a move from the match log (this phone's own, or another phone's).</summary>
        public bool ApplyLogged(int seat, TMove move)
        {
            if (!ReadyFor(seat)) return false;
            awaitingLog = false;
            CloseOpenTurn();
            Timer.Stop();
            missed[seat] = 0;
            onMove?.Invoke(seat, move);
            return true;
        }
    }
}
