using System;
using System.Collections.Generic;
using UnityEngine;

namespace Tapzy.Games.Pool
{
    /// <summary>One shot: where the cue ball stands (it only moves with ball in hand), how it leaves, its spin, and the called pocket.</summary>
    [Serializable]
    public struct Shot
    {
        public Vector2 cue;
        public Vector2 vel;
        /// <summary>x: side spin (left -1 .. right 1); y: top (follow, +1) or back (draw, -1).</summary>
        public Vector2 spin;
        /// <summary>The pocket called for the 8-ball, or -1.</summary>
        public int pocket;
        /// <summary>Online: where every ball came to rest on the shooter's phone (PoolTable.Snapshot); null otherwise.</summary>
        public float[] final;
    }

    public struct ShotOutcome
    {
        public int seat;
        public int own, theirs;           // object balls of each side potted (by group; on an open table, own = all)
        public bool scratch;              // the cue ball went in
        public bool foul;
        public string foulReason;
        public bool eight;                // the 8-ball went in
        public bool respotEight;          // potted on the break: it comes back
        public bool groupsAssigned;       // this shot decided solids and stripes
        public bool cleanBreak;           // two or more balls on the break
        public int combo;                 // balls potted in one shot
        public bool bank;                 // a potted ball came off a cushion first
        public bool extraTurn;
        public int winner;                // -1 while the game goes on
    }

    /// <summary>
    /// An 8-ball table as plain C#: 16 balls on one plane, cushions with angled jaws, six pockets, and
    /// the rules. Fixed steps, so a shot plays out the same everywhere (GDD: flat physics).
    /// Units follow the Blender model (1 unit = 10 cm): playing area 25.4 x 12.7 between the cushion
    /// noses, long side along x, centre 0. The break is from the head end (x &lt; 0), the rack at the foot.
    ///
    /// Ball motion (Dec 2026, measured frame by frame from the reference video): a struck ball first slides on
    /// the cloth, then rolls. Each ball carries its speed and its roll (how fast its surface turns over the
    /// cloth); while the two differ the cloth grips hard and pulls them together, which gives the quick
    /// first slow-down, and follow, draw and stun shots, by itself. Once rolling, a ball coasts and slows evenly.
    ///
    /// Rules: after the break the table is open; the first ball potted without a foul decides solids
    /// (1-7) or stripes (9-15). Pot one of yours and shoot again. Fouls: the cue ball in a pocket, hitting
    /// nothing, or first hitting a ball that is not yours (the 8 counts as yours only once your group is
    /// cleared). A foul gives the other player ball in hand. With your group down, call a pocket and sink
    /// the 8 there to win; sinking it early, in another pocket or with a foul loses. An 8 sunk on the break
    /// is spotted again.
    /// </summary>
    public sealed class PoolTable
    {
        public const int Solids = 0, Stripes = 1;
        public const float L = 25.4f, W = 12.7f;
        public const float HalfL = L / 2f, HalfW = W / 2f;
        public const float R = 0.39f;                       // bigger than life (0.286), like the reference game: easy to see and aim
        public const float BallH = R;                       // ball centres sit one radius above the bed
        public const float CushionW = 0.5f;
        public const float HeadX = -L / 4f, FootX = L / 4f;  // head string and foot spot

        public const float Friction = 1.15f;                 // rolling slow-down, units/s², the same at every speed
        public const float Grip = 19f;                       // sliding slow-down, until the ball rolls
        public const float StopSpeed = 0.06f;
        public const float BallBounce = 0.95f, CushionBounce = 0.77f;
        const float CushionRoll = 0.3f;                      // how much of its roll into the cushion a ball keeps: it eats into the rebound
        const float CushionRub = 0.05f;                      // speed along the cushion lost on it
        public const float MinShot = 2.5f, MaxShot = 60f;
        public const float StepSeconds = 1f / 480f;
        const float MaxShotSeconds = 20f;

        // the pocket holes (matching Tools/Blender/pool.py): how far outside the cushion line, and how wide
        const float CornerOff = 0.38f, SideOff = 0.69f;
        public const float CornerR = 0.82f, SideR = 0.64f;
        public static float PocketR(int k) => k < 4 ? CornerR : SideR;

        /// <summary>Pocket centres: four corners, then the two side pockets.</summary>
        public static readonly Vector2[] Pockets =
        {
            new Vector2(-HalfL - CornerOff, -HalfW - CornerOff), new Vector2(HalfL + CornerOff, -HalfW - CornerOff),
            new Vector2(-HalfL - CornerOff, HalfW + CornerOff), new Vector2(HalfL + CornerOff, HalfW + CornerOff),
            new Vector2(0f, -HalfW - SideOff), new Vector2(0f, HalfW + SideOff)
        };

        /// <summary>Where a ball should be sent to drop into each pocket (just inside the mouth).</summary>
        public static readonly Vector2[] PocketAims =
        {
            new Vector2(-HalfL + 0.05f, -HalfW + 0.05f), new Vector2(HalfL - 0.05f, -HalfW + 0.05f),
            new Vector2(-HalfL + 0.05f, HalfW - 0.05f), new Vector2(HalfL - 0.05f, HalfW - 0.05f),
            new Vector2(0f, -HalfW + 0.02f), new Vector2(0f, HalfW - 0.02f)
        };

        public sealed class Ball
        {
            public int number;               // 0 is the cue ball
            public Vector2 pos, vel;
            public Vector2 roll;             // the speed its surface turns at; equal to vel when it rolls cleanly
            public Vector2 dropFrom;         // where it was when it fell into a pocket (for drawing)
            public bool active = true;
            public bool Still => vel.x == 0f && vel.y == 0f && roll.x == 0f && roll.y == 0f;
            public bool struck;              // touched this shot
            public int cushions;             // cushions hit since it was struck this shot
            public bool Solid => number >= 1 && number <= 7;
            public bool Stripe => number >= 9;
            public int Group => Solid ? Solids : Stripe ? Stripes : -1;
        }

        struct Segment
        {
            public Vector2 a, b;
            public bool nose;    // a cushion's face, not a pocket jaw (only faces make a bank shot)
        }

        public readonly List<Ball> Balls = new List<Ball>();
        public readonly Ball CueBall, Eight;
        readonly List<Segment> cushions = new List<Segment>();

        /// <summary>Each seat's group (Solids, Stripes) or -1 while the table is open.</summary>
        public readonly int[] GroupOf = { -1, -1 };
        public bool Breaking { get; private set; } = true;
        /// <summary>The shooter may place the cue ball (after a foul; behind the head string on the break).</summary>
        public bool BallInHand { get; private set; } = true;

        public readonly List<(Ball ball, int pocket)> Potted = new List<(Ball, int)>();
        /// <summary>The first ball the cue ball touched this shot. Settable so tests can stage a shot.</summary>
        public Ball FirstHit { get; set; }
        public bool Moving { get; private set; }
        public float ShotTime { get; private set; }
        float sideSpin;
        float carry;

        public event Action<float, Vector2> Click;        // ball on ball: speed, where
        public event Action<float, Vector2> Thud;         // ball on cushion
        public event Action<Ball, int> Dropped;           // a ball went down, which pocket

        public PoolTable(System.Random rng)
        {
            CueBall = Add(0, new Vector2(HeadX, 0f));
            // the rack: apex on the foot spot, the 8 in the middle of row three, a solid and a stripe in the back corners
            var order = new List<int> { 1, 2, 3, 4, 5, 6, 7, 9, 10, 11, 12, 13, 14, 15 };
            for (var i = order.Count - 1; i > 0; i--)
            {
                var j = rng.Next(i + 1);
                (order[i], order[j]) = (order[j], order[i]);
            }
            int solidCorner = order.Find(n => n < 8), stripeCorner = order.Find(n => n > 8);
            order.Remove(solidCorner);
            order.Remove(stripeCorner);
            var d = 2f * R + 0.004f;
            var k = 0;
            for (var row = 0; row < 5; row++)
            {
                for (var i = 0; i <= row; i++)
                {
                    int n;
                    if (row == 2 && i == 1) n = 8;
                    else if (row == 4 && i == 0) n = solidCorner;
                    else if (row == 4 && i == 4) n = stripeCorner;
                    else n = order[k++];
                    Add(n, new Vector2(FootX + row * d * 0.8660254f, (i - row * 0.5f) * d));
                }
            }
            Eight = Balls.Find(b => b.number == 8);
            BuildCushions();
        }

        /// <summary>A copy of the table as it stands, to play a shot out ahead (online) without touching the real one.</summary>
        public PoolTable Clone() => new PoolTable(this);

        PoolTable(PoolTable src)
        {
            foreach (var b in src.Balls) Balls.Add(new Ball { number = b.number, pos = b.pos, vel = b.vel, roll = b.roll, active = b.active });
            CueBall = Balls[0];
            Eight = Balls.Find(b => b.number == 8);
            GroupOf[0] = src.GroupOf[0];
            GroupOf[1] = src.GroupOf[1];
            Breaking = src.Breaking;
            BallInHand = src.BallInHand;
            BuildCushions();
        }

        /// <summary>Every ball's place: x, y, and 1 if it is on the table (0 if potted).</summary>
        public float[] Snapshot()
        {
            var s = new float[Balls.Count * 3];
            for (var i = 0; i < Balls.Count; i++)
            {
                s[i * 3] = Balls[i].pos.x;
                s[i * 3 + 1] = Balls[i].pos.y;
                s[i * 3 + 2] = Balls[i].active ? 1f : 0f;
            }
            return s;
        }

        /// <summary>
        /// Snaps every ball to the shooter's snapshot once the shot has stopped here too. A ball the snapshot shows
        /// potted counts as potted by this shot (in the pocket nearest where it went), and the reverse.
        /// </summary>
        public void Restore(float[] s)
        {
            if (s == null || s.Length != Balls.Count * 3) return;
            for (var i = 0; i < Balls.Count; i++)
            {
                var b = Balls[i];
                var at = new Vector2(s[i * 3], s[i * 3 + 1]);
                var active = s[i * 3 + 2] > 0.5f;
                if (b.active && !active && !Potted.Exists(x => x.ball == b)) Potted.Add((b, NearestPocket(at)));
                if (!b.active && active) Potted.RemoveAll(x => x.ball == b);
                b.pos = at;
                b.vel = b.roll = Vector2.zero;
                b.active = active;
            }
        }

        Ball Add(int number, Vector2 pos)
        {
            var b = new Ball { number = number, pos = pos };
            Balls.Add(b);
            return b;
        }

        void BuildCushions()
        {
            // the noses of the six cushions and their angled jaws (matching Tools/Blender/pool.py)
            const float cornerNose = 1.08f, cornerBack = 0.56f, sideNose = 0.8f, sideBack = 0.66f;
            foreach (var sy in new[] { -1f, 1f })
            foreach (var sx in new[] { -1f, 1f })
            {
                var n0 = new Vector2(sx * (HalfL - cornerNose), sy * HalfW);
                var n1 = new Vector2(sx * sideNose, sy * HalfW);
                var b0 = new Vector2(sx * (HalfL - cornerBack), sy * (HalfW + CushionW));
                var b1 = new Vector2(sx * sideBack, sy * (HalfW + CushionW));
                cushions.Add(new Segment { a = n0, b = n1, nose = true });
                cushions.Add(new Segment { a = n0, b = b0 });
                cushions.Add(new Segment { a = n1, b = b1 });
            }
            foreach (var sx in new[] { -1f, 1f })
            {
                var n0 = new Vector2(sx * HalfL, -(HalfW - cornerNose));
                var n1 = new Vector2(sx * HalfL, HalfW - cornerNose);
                cushions.Add(new Segment { a = n0, b = n1, nose = true });
                cushions.Add(new Segment { a = n0, b = new Vector2(sx * (HalfL + CushionW), -(HalfW - cornerBack)) });
                cushions.Add(new Segment { a = n1, b = new Vector2(sx * (HalfL + CushionW), HalfW - cornerBack) });
            }
        }

        // ---------- the state of play ----------

        public int Remaining(int group)
        {
            var n = 0;
            foreach (var b in Balls)
                if (b.active && b.Group == group && group >= 0)
                    n++;
            return n;
        }

        /// <summary>True when this seat's group is cleared and only the 8 is left to play.</summary>
        public bool OnEight(int seat) => GroupOf[seat] >= 0 && Remaining(GroupOf[seat]) == 0;

        /// <summary>Balls this seat may legally hit first.</summary>
        public bool Legal(int seat, Ball b)
        {
            if (!b.active || b == CueBall) return false;
            if (OnEight(seat)) return b == Eight;
            if (b == Eight) return false;
            return GroupOf[seat] < 0 || b.Group == GroupOf[seat];
        }

        public bool InBounds(Vector2 p) => Mathf.Abs(p.x) <= HalfL - R && Mathf.Abs(p.y) <= HalfW - R;

        public bool Overlapping(Vector2 p, Ball ignore)
        {
            foreach (var b in Balls)
                if (b.active && b != ignore && (b.pos - p).sqrMagnitude < 4f * R * R)
                    return true;
            return false;
        }

        /// <summary>Can the cue ball be placed here? On the break it must stay behind the head string.</summary>
        public bool CanPlace(Vector2 p) => InBounds(p) && !Overlapping(p, CueBall) && (!Breaking || p.x <= HeadX);

        // ---------- shooting ----------

        public void Shoot(Shot s)
        {
            if (BallInHand && CanPlace(s.cue)) CueBall.pos = s.cue;
            CueBall.active = true;
            var speed = Mathf.Clamp(s.vel.magnitude, 0f, MaxShot);
            var shotDir = s.vel.sqrMagnitude > 0f ? s.vel.normalized : Vector2.right;
            var spin = Vector2.ClampMagnitude(s.spin, 1f);
            foreach (var b in Balls) b.roll = Vector2.zero;
            CueBall.vel = shotDir * speed;
            CueBall.roll = CueBall.vel * spin.y; // struck high it already rolls, low it turns backwards, in the middle it slides
            sideSpin = spin.x;
            Potted.Clear();
            FirstHit = null;
            foreach (var b in Balls)
            {
                b.struck = false;
                b.cushions = 0;
            }
            CueBall.struck = true;
            Moving = true;
            ShotTime = 0f;
            carry = 0f;
        }

        public void Advance(float dt)
        {
            if (!Moving) return;
            carry += dt;
            while (carry >= StepSeconds && Moving)
            {
                carry -= StepSeconds;
                Step(StepSeconds);
                ShotTime += StepSeconds;
                if (AllStill() || ShotTime > MaxShotSeconds) Stop();
            }
        }

        public void Settle()
        {
            while (Moving) Advance(StepSeconds);
        }

        void Stop()
        {
            Moving = false;
            foreach (var b in Balls) b.vel = b.roll = Vector2.zero;
        }

        bool AllStill()
        {
            foreach (var b in Balls)
                if (b.active && !b.Still)
                    return false;
            return true;
        }

        void Step(float h)
        {
            foreach (var b in Balls)
            {
                if (!b.active || b.Still) continue;
                var slip = b.vel - b.roll;
                var slipping = slip.magnitude;
                if (slipping > 3.5f * Grip * h)
                {
                    // sliding: the cloth slows the ball and turns it faster (a solid ball: 5/2 as much) until they match
                    var pull = slip * (Grip * h / slipping);
                    b.vel -= pull;
                    b.roll += pull * 2.5f;
                }
                else
                {
                    var v = (b.vel * 5f + b.roll * 2f) / 7f;
                    var speed = v.magnitude;
                    var slowed = speed - Friction * h;
                    b.vel = b.roll = slowed < StopSpeed ? Vector2.zero : v * (slowed / speed);
                }
                b.pos += b.vel * h;
            }

            for (var i = 0; i < Balls.Count; i++)
            {
                var a = Balls[i];
                if (!a.active) continue;
                for (var j = i + 1; j < Balls.Count; j++)
                {
                    var b = Balls[j];
                    if (!b.active) continue;
                    var d = b.pos - a.pos;
                    var distSq = d.sqrMagnitude;
                    if (distSq >= 4f * R * R || distSq < 1e-10f) continue;
                    var dist = Mathf.Sqrt(distSq);
                    var n = d / dist;
                    var overlap = 2f * R - dist;
                    a.pos -= n * (overlap * 0.5f);
                    b.pos += n * (overlap * 0.5f);
                    var closing = Vector2.Dot(b.vel - a.vel, n);
                    if (closing >= 0f) continue;
                    var impulse = -(1f + BallBounce) * closing * 0.5f;
                    a.vel -= n * impulse;
                    b.vel += n * impulse;
                    Click?.Invoke(-closing, a.pos + n * R);
                    Touch(a, b);
                    Touch(b, a);
                    if (a.struck) b.struck = true; // a ball knocked on by another counts as in play
                    if (b.struck) a.struck = true;
                }
            }

            foreach (var b in Balls)
            {
                if (!b.active) continue;
                if (Mathf.Abs(b.pos.x) < HalfL - R && Mathf.Abs(b.pos.y) < HalfW - R) continue; // no cushion in reach
                foreach (var s in cushions)
                {
                    var ab = s.b - s.a;
                    var t = Mathf.Clamp01(Vector2.Dot(b.pos - s.a, ab) / ab.sqrMagnitude);
                    var p = s.a + ab * t;
                    var d = b.pos - p;
                    var distSq = d.sqrMagnitude;
                    if (distSq >= R * R || distSq < 1e-10f) continue;
                    var dist = Mathf.Sqrt(distSq);
                    var n = d / dist;
                    b.pos += n * (R - dist);
                    var vn = Vector2.Dot(b.vel, n);
                    if (vn >= 0f) continue;
                    var along = new Vector2(-n.y, n.x);
                    b.vel -= (1f + CushionBounce) * vn * n + along * (CushionRub * Vector2.Dot(b.vel, along));
                    // it still rolls into the cushion as it comes off, so the cloth takes a good part of the rebound
                    b.roll -= (1f - CushionRoll) * Vector2.Dot(b.roll, n) * n;
                    if (b.struck && b != CueBall && s.nose) b.cushions++;
                    if (b == CueBall && Mathf.Abs(sideSpin) > 0.05f)
                    {
                        // side spin: the cue ball comes off the cushion at a different angle, less each time
                        b.vel += along * (sideSpin * 0.35f * -vn);
                        sideSpin *= 0.5f;
                    }
                    Thud?.Invoke(-vn, p);
                }

                // well over a hole, or past a cushion nose line (so in a pocket mouth): it drops
                var k = NearestPocket(b.pos);
                if ((Pockets[k] - b.pos).magnitude < PocketR(k) - 0.1f || Mathf.Abs(b.pos.x) > HalfL + 0.12f || Mathf.Abs(b.pos.y) > HalfW + 0.12f)
                {
                    b.active = false;
                    b.vel = b.roll = Vector2.zero;
                    b.dropFrom = b.pos;
                    b.pos = Pockets[k];
                    Potted.Add((b, k));
                    Dropped?.Invoke(b, k);
                }
            }
        }

        void Touch(Ball a, Ball other)
        {
            if (a != CueBall) return;
            if (FirstHit == null) FirstHit = other;
            other.struck = true;
        }

        public static int NearestPocket(Vector2 p)
        {
            var best = 0;
            for (var i = 1; i < Pockets.Length; i++)
                if ((Pockets[i] - p).sqrMagnitude < (Pockets[best] - p).sqrMagnitude)
                    best = i;
            return best;
        }

        // ---------- rules ----------

        public ShotOutcome Resolve(int seat, int calledPocket)
        {
            var o = new ShotOutcome { seat = seat, winner = -1 };
            var other = 1 - seat;
            var wasOnEight = GroupOf[seat] >= 0 && Remaining(GroupOf[seat]) + CountPotted(GroupOf[seat]) == 0;
            var eightPocket = -1;
            var firstObject = -1;
            foreach (var (ball, pocket) in Potted)
            {
                if (ball == CueBall) o.scratch = true;
                else if (ball == Eight)
                {
                    o.eight = true;
                    eightPocket = pocket;
                }
                else
                {
                    if (firstObject < 0) firstObject = ball.Group;
                    o.combo++;
                    if (ball.cushions > 0) o.bank = true;
                }
            }

            // what did the cue ball touch first?
            if (o.scratch) Foul(ref o, "Scratch!");
            else if (FirstHit == null) Foul(ref o, "Missed everything");
            else if (!Breaking && !LegalFirst(seat, FirstHit, wasOnEight)) Foul(ref o, "Wrong ball first");

            if (Breaking)
            {
                o.cleanBreak = o.combo >= 2;
                if (o.eight)
                {
                    Respot(Eight);
                    o.respotEight = true;
                    o.eight = false;
                }
                Breaking = false;
                o.own = o.combo;
            }
            else
            {
                if (o.eight)
                {
                    // the game ends on the 8: a win only with the group cleared, no foul and the called pocket
                    o.winner = wasOnEight && !o.foul && eightPocket == calledPocket ? seat : other;
                }
                if (GroupOf[seat] < 0 && !o.foul && firstObject >= 0)
                {
                    GroupOf[seat] = firstObject;
                    GroupOf[other] = 1 - firstObject;
                    o.groupsAssigned = true;
                }
                foreach (var (ball, _) in Potted)
                {
                    if (ball == CueBall || ball == Eight) continue;
                    if (GroupOf[seat] < 0 || ball.Group == GroupOf[seat]) o.own++;
                    else o.theirs++;
                }
            }

            if (o.scratch) Respot(CueBall, new Vector2(HeadX, 0f));
            BallInHand = o.foul;
            o.extraTurn = o.winner < 0 && !o.foul && o.own > 0;
            Potted.Clear();
            return o;
        }

        int CountPotted(int group)
        {
            var n = 0;
            foreach (var (ball, _) in Potted)
                if (ball.Group == group)
                    n++;
            return n;
        }

        bool LegalFirst(int seat, Ball first, bool onEight)
        {
            if (onEight) return first == Eight;
            if (first == Eight) return false;
            return GroupOf[seat] < 0 || first.Group == GroupOf[seat];
        }

        static void Foul(ref ShotOutcome o, string reason)
        {
            o.foul = true;
            o.foulReason = reason;
        }

        /// <summary>Puts a ball back on the table: at the spot if it is free, else further along the long axis.</summary>
        public void Respot(Ball b, Vector2? at = null)
        {
            var spot = at ?? new Vector2(FootX, 0f);
            for (var i = 0; i < 200 && (Overlapping(spot, b) || !InBounds(spot)); i++)
                spot = (at ?? new Vector2(FootX, 0f)) + new Vector2((i / 2 + 1) * 2.05f * R * (i % 2 == 0 ? 1f : -1f), 0f);
            b.pos = spot;
            b.vel = b.roll = Vector2.zero;
            b.active = true;
        }

        // ---------- aim preview ----------

        public struct Trace
        {
            public Vector2 start, end;       // the cue ball's path to the first ball or cushion
            public Ball hit;
            public Vector2 hitDir;           // where that ball will go
            public Vector2 cueAfter;         // where the cue ball heads after the contact (no spin)
        }

        public Trace TraceShot(Vector2 from, Vector2 dir, float length)
        {
            dir = dir.normalized;
            var t = new Trace { start = from };
            var best = length;
            foreach (var b in Balls)
            {
                if (!b.active || b == CueBall) continue;
                var d = RayCircle(from, dir, b.pos, 2f * R);
                if (d >= 0f && d < best)
                {
                    best = d;
                    t.hit = b;
                }
            }
            // stop at the cushion line (roughly: the rectangle the ball centre stays inside)
            var limitX = HalfL - R;
            var limitY = HalfW - R;
            if (dir.x > 1e-5f) best = Mathf.Min(best, (limitX - from.x) / dir.x);
            if (dir.x < -1e-5f) best = Mathf.Min(best, (-limitX - from.x) / dir.x);
            if (dir.y > 1e-5f) best = Mathf.Min(best, (limitY - from.y) / dir.y);
            if (dir.y < -1e-5f) best = Mathf.Min(best, (-limitY - from.y) / dir.y);
            t.end = from + dir * Mathf.Max(0f, best);
            if (t.hit != null && (t.hit.pos - t.end).magnitude > 2f * R + 0.01f) t.hit = null; // the cushion came first
            if (t.hit != null)
            {
                t.hitDir = (t.hit.pos - t.end).normalized;
                var tangent = dir - t.hitDir * Vector2.Dot(dir, t.hitDir);
                t.cueAfter = tangent.sqrMagnitude > 1e-6f ? tangent.normalized : Vector2.zero;
            }
            return t;
        }

        static float RayCircle(Vector2 o, Vector2 dir, Vector2 c, float r)
        {
            var m = o - c;
            var b = Vector2.Dot(m, dir);
            var cc = m.sqrMagnitude - r * r;
            if (cc > 0f && b > 0f) return -1f;
            var disc = b * b - cc;
            if (disc < 0f) return -1f;
            return Mathf.Max(0f, -b - Mathf.Sqrt(disc));
        }

        bool PathClear(Vector2 a, Vector2 b, float width, Ball ignoreA, Ball ignoreB)
        {
            var ab = b - a;
            var lenSq = ab.sqrMagnitude;
            foreach (var p in Balls)
            {
                if (!p.active || p == ignoreA || p == ignoreB) continue;
                var t = lenSq > 0f ? Mathf.Clamp01(Vector2.Dot(p.pos - a, ab) / lenSq) : 0f;
                if ((a + ab * t - p.pos).sqrMagnitude < width * width) return false;
            }
            return true;
        }

        // ---------- computer player ----------

        /// <summary>
        /// A shot for <paramref name="seat"/>, the way the GDD describes the Carrom bot: for each ball it
        /// may play and each pocket, check the ball's path to the pocket and the cue ball's path to the
        /// contact point, rate the cut, take the best, then turn the aim by up to
        /// <paramref name="noiseDegrees"/>. With ball in hand it first places the cue ball for a straight shot.
        /// </summary>
        public Shot PlanShot(int seat, float noiseDegrees, System.Random rng)
        {
            var shot = new Shot { cue = CueBall.pos, pocket = -1 };
            if (Breaking)
            {
                // break from just left of centre at full pace into the apex
                shot.cue = new Vector2(HeadX, ((float)rng.NextDouble() * 2f - 1f) * 1.2f);
                shot.vel = (new Vector2(FootX, 0f) - shot.cue).normalized * (MaxShot * 0.92f);
                return Wobble(shot, noiseDegrees, rng);
            }

            var bestRating = float.MinValue;
            foreach (var target in Balls)
            {
                if (!Legal(seat, target)) continue;
                for (var k = 0; k < Pockets.Length; k++)
                {
                    var aim = PocketAims[k];
                    var toPocket = aim - target.pos;
                    var run = toPocket.magnitude;
                    if (run < 0.01f) continue;
                    var push = toPocket / run;
                    // side pockets take only balls coming in fairly square
                    if (k >= 4 && Mathf.Abs(push.y) < 0.55f) continue;
                    if (!PathClear(target.pos, aim, 2f * R - 0.02f, target, CueBall)) continue;
                    var ghost = target.pos - push * 2f * R;

                    var from = CueBall.pos;
                    if (BallInHand)
                    {
                        // put the cue ball straight behind the ghost ball, a comfortable distance back
                        from = ghost - push * 2.4f;
                        if (!CanPlace(from)) from = ghost - push * 1.2f;
                        if (!CanPlace(from)) continue;
                    }
                    var path = ghost - from;
                    var cueRun = path.magnitude;
                    if (cueRun < 0.01f) continue;
                    var dir = path / cueRun;
                    var cut = Vector2.Dot(dir, push);
                    if (cut < 0.3f) continue;
                    if (!PathClear(from, ghost, 2f * R - 0.02f, target, CueBall)) continue;

                    var rating = cut * 100f - cueRun * 1.2f - run * 1.6f + (target == Eight ? 5f : 0f);
                    if (rating <= bestRating) continue;
                    bestRating = rating;
                    // back from the pocket: arrive at a firm roll, having lost 2/7 of the speed to sliding; the same for the cue ball
                    var ballSpeed = Mathf.Sqrt(2f * Friction * run + 16f) * 1.4f;
                    var hit = ballSpeed / Mathf.Max(0.3f, cut);
                    var speed = Mathf.Min(Mathf.Sqrt(hit * hit + 2f * Friction * cueRun) * 1.4f, Mathf.Sqrt(hit * hit + 2f * Grip * cueRun));
                    shot = new Shot { cue = from, vel = dir * Mathf.Clamp(speed, 4f, MaxShot), pocket = k };
                }
            }

            if (bestRating == float.MinValue)
            {
                // nothing to pot: roll into the nearest ball we may hit
                Ball nearest = null;
                foreach (var b in Balls)
                    if (Legal(seat, b) && (nearest == null || (b.pos - CueBall.pos).sqrMagnitude < (nearest.pos - CueBall.pos).sqrMagnitude))
                        nearest = b;
                var from = CueBall.pos;
                if (BallInHand && nearest != null)
                {
                    var spot = nearest.pos + (Vector2.zero - nearest.pos).normalized * 2f;
                    if (CanPlace(spot)) from = spot;
                }
                var to = nearest != null ? nearest.pos : Vector2.zero;
                shot = new Shot { cue = from, vel = (to - from).normalized * 12f, pocket = nearest == Eight ? NearestPocket(to) : -1 };
            }
            else shot.spin = SafeSpin(shot);
            return Wobble(shot, noiseDegrees, rng);
        }

        /// <summary>
        /// The cue ball follows a straight pot into the pocket, so the bot does what a player does: it plays the shot
        /// out in its head and, if the cue ball would go down, strikes lower (or higher) until it does not.
        /// </summary>
        Vector2 SafeSpin(Shot shot)
        {
            foreach (var y in new[] { 0f, -0.5f, -1f, 0.6f })
            {
                shot.spin = new Vector2(0f, y);
                var ahead = Clone();
                ahead.Shoot(shot);
                ahead.Settle();
                if (ahead.CueBall.active) return shot.spin;
            }
            return Vector2.zero;
        }

        static Shot Wobble(Shot s, float degrees, System.Random rng)
        {
            var w = ((float)rng.NextDouble() * 2f - 1f) * degrees * Mathf.Deg2Rad;
            float cos = Mathf.Cos(w), sin = Mathf.Sin(w);
            s.vel = new Vector2(s.vel.x * cos - s.vel.y * sin, s.vel.x * sin + s.vel.y * cos);
            return s;
        }
    }
}
