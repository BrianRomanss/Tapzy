using UnityEngine;

namespace Tapzy.Games.BladeSpin
{
    /// <summary>The ways a log can turn. The first three are for ordinary stages; each of the others belongs to one boss.</summary>
    public enum Turn { Steady, Wave, Flips, WindUp, Rock, Ticks, TurnsOnHit, Faster, EveryTrick }

    /// <summary>
    /// How fast the log turns at every moment of a stage, in degrees a second (positive is counter-clockwise).
    ///
    /// The numbers of WindUp and Rock (bosses 1 and 2) were set by simulation so that those bosses are beaten as often as
    /// the one shared boss movement before them: every one of the first two bosses beaten pays a diamond. Check that
    /// again before changing them. The later bosses pay nothing, so they only have to be fair.
    /// </summary>
    public class LogMotion
    {
        // the Grinder: from slow to fast, then hard on the brake
        const float WindLow = 0.6f, WindHigh = 2.4f, WindTime = 0.95f, BrakeTime = 0.4f;
        // Old Knotty: a swing of this many degrees to each side, drifting so that every part of the rim comes round
        const float RockAngle = 190f, RockSpeed = 1.35f, RockDrift = 25f;
        // Sawtooth: a jump, then a rest long enough to throw in
        const float TickRest = 0.5f, TickJump = 0.18f, TickMin = 45f, TickMax = 80f;
        // the Stump: a jolt the other way at every hit, calming down again
        const float JoltSpeed = 2f, JoltTime = 0.9f;
        // Iron Bark: from the first blade to the last
        const float FasterFrom = 0.8f, FasterTo = 1.9f;
        const int TrickLasts = 3; // blades, the Splinter King

        readonly System.Random rng;
        readonly float speed, freq, shift;
        readonly int firstTrick;
        float dir, time, left, jumpSpeed, jolt;
        bool jumping, braking;
        int hits;

        public Turn Kind { get; }
        /// <summary>What it does right now: Kind, except for the Splinter King, who changes.</summary>
        public Turn Now { get; private set; }
        public float Spin { get; private set; }
        /// <summary>True on the step the movement does something to see and hear: a brake, a turn, a jump.</summary>
        public bool Beat { get; private set; }
        /// <summary>True on the step the Splinter King changes to another movement.</summary>
        public bool NewTrick { get; private set; }

        public LogMotion(Turn kind, float speed, bool clockwise, System.Random rng)
        {
            this.rng = rng;
            this.speed = speed;
            Kind = kind;
            dir = clockwise ? -1f : 1f;
            freq = Rand(1.5f, 3f);
            shift = Rand(0f, 6.28f);
            time = Rand(0f, 1f);
            left = kind == Turn.Flips ? Rand(1.2f, 2.2f) : 0.4f;
            firstTrick = rng.Next(0, 5);
            Now = kind == Turn.EveryTrick ? Trick(0) : kind;
            Spin = kind == Turn.Ticks ? 0f : dir * speed * 0.6f;
        }

        float Rand(float min, float max) => min + (float)rng.NextDouble() * (max - min);

        Turn Trick(int blades) => Turn.WindUp + (firstTrick + blades / TrickLasts) % 5;

        /// <summary>Moves on by dt. landed: blades in the log from this stage, of the quota it needs.</summary>
        public float Step(float dt, int landed, int quota)
        {
            Beat = NewTrick = false;
            time += dt;
            var hit = landed > hits;
            hits = landed;
            if (Kind == Turn.EveryTrick)
            {
                var next = Trick(landed);
                NewTrick = next != Now;
                Now = next;
            }

            float goal, grip; // the speed it wants, and how fast it gets there
            switch (Now)
            {
                case Turn.Wave:
                    goal = dir * speed * (1f + 0.6f * Mathf.Sin(time * freq + shift));
                    grip = 900f;
                    break;
                case Turn.Flips:
                    left -= dt;
                    if (left <= 0f)
                    {
                        dir = -dir;
                        left = Rand(1.2f, 2.2f);
                    }
                    goal = dir * speed;
                    grip = 900f;
                    break;
                case Turn.WindUp:
                    var x = Mathf.Repeat(time, WindTime + BrakeTime);
                    var brake = x >= WindTime;
                    Beat = brake && !braking;
                    braking = brake;
                    goal = dir * speed * (brake ? Mathf.Lerp(WindHigh, WindLow, (x - WindTime) / BrakeTime) : Mathf.Lerp(WindLow, WindHigh, Mathf.Pow(x / WindTime, 1.5f)));
                    grip = 4000f;
                    break;
                case Turn.Rock:
                    var peak = speed * RockSpeed;
                    goal = dir * (peak * Mathf.Cos(time * peak / RockAngle) + RockDrift);
                    grip = 4000f;
                    Beat = Mathf.Abs(Spin) > 0.01f && goal * Spin < 0f;
                    break;
                case Turn.Ticks:
                    left -= dt;
                    if (left <= 0f)
                    {
                        jumping = !jumping;
                        left = jumping ? TickJump : TickRest;
                        // mostly onwards, now and then a tooth back
                        jumpSpeed = Rand(TickMin, TickMax) / TickJump * dir * (rng.NextDouble() < 0.75 ? 1f : -1f);
                        Beat = jumping;
                    }
                    goal = jumping ? jumpSpeed : 0f;
                    grip = 9000f;
                    break;
                case Turn.TurnsOnHit:
                    if (hit)
                    {
                        dir = -dir;
                        jolt = 1f;
                        Beat = true;
                    }
                    jolt = Mathf.Max(0f, jolt - dt / JoltTime);
                    goal = dir * speed * Mathf.Lerp(1f, JoltSpeed, jolt);
                    grip = 3000f;
                    break;
                case Turn.Faster:
                    goal = dir * speed * Mathf.Lerp(FasterFrom, FasterTo, landed / (float)Mathf.Max(1, quota));
                    grip = 900f;
                    break;
                default:
                    goal = dir * speed;
                    grip = 900f;
                    break;
            }
            Spin = Mathf.MoveTowards(Spin, goal, grip * dt);
            return Spin;
        }
    }
}
