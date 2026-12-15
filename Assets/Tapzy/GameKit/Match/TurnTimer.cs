using System;

namespace Tapzy.GameKit.Match
{
    /// <summary>
    /// The clock on one turn. The game draws it as a ring around the active player's avatar
    /// (<see cref="Fraction"/>), and ticks and pulses on each of the last five seconds (<see cref="WarningTick"/>).
    /// Plain C#, ticked by the game, so it pauses whenever the game does.
    /// </summary>
    public sealed class TurnTimer
    {
        public const float WarnSeconds = 5f;

        public float Seconds { get; private set; }
        public float Remaining { get; private set; }
        public bool Running { get; private set; }

        /// <summary>1 at the start of the turn, 0 when time is up. 1 when there is no clock.</summary>
        public float Fraction => Seconds > 0f ? Remaining / Seconds : 1f;

        /// <summary>True during the last five seconds.</summary>
        public bool Warning => Running && Remaining <= WarnSeconds;

        /// <summary>Fires once for each whole second left in the last five: 5, 4, 3, 2, 1.</summary>
        public event Action<int> WarningTick;

        int lastWhole;

        /// <summary>Starts the clock. 0 seconds means this turn has no clock.</summary>
        public void Start(float seconds)
        {
            Seconds = Math.Max(0f, seconds);
            Remaining = Seconds;
            Running = Seconds > 0f;
            lastWhole = (int)Math.Ceiling(Seconds) + 1;
        }

        public void Stop() => Running = false;

        /// <summary>Advances the clock. Returns true on the one call where time runs out.</summary>
        public bool Tick(float dt)
        {
            if (!Running) return false;
            Remaining = Math.Max(0f, Remaining - dt);
            var whole = (int)Math.Ceiling(Remaining);
            if (whole != lastWhole && whole >= 1 && whole <= WarnSeconds) WarningTick?.Invoke(whole);
            lastWhole = whole;
            if (Remaining > 0f) return false;
            Running = false;
            return true;
        }
    }
}
