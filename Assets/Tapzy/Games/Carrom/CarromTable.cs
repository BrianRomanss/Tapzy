using System;
using System.Collections.Generic;
using UnityEngine;

namespace Tapzy.Games.Carrom
{
    /// <summary>A shot: where the striker sits on the baseline and how it leaves it (board units per second).</summary>
    [Serializable]
    public struct Shot
    {
        public float x;
        public Vector2 vel;
        /// <summary>Online: where every piece came to rest on the shooter's phone (CarromTable.Snapshot); null otherwise.</summary>
        public float[] final;
    }

    /// <summary>What a shot earned, once every piece has stopped. The game turns it into pops, sounds and score.</summary>
    public struct ShotOutcome
    {
        public int seat;
        public int own, theirs;          // coins of each side pocketed by this shot
        public bool foul;                // the striker went in
        public bool queenPocketed;       // the queen went in on this shot
        public bool queenCovered;        // the queen now belongs to the shooter
        public bool queenReturned;       // the queen went back to the centre (not covered, or a foul)
        public int penaltyCoins;         // own coins put back (foul, or the last coin before the queen)
        public bool lastCoinEarly;       // pocketed the last coin while the queen was still open
        public bool extraTurn;
        public int winner;               // -1 while the match goes on
    }

    /// <summary>
    /// A carrom board as plain C#: pieces, flat physics and the rules. Physics runs on one plane in
    /// fixed steps, so a shot plays out the same on every phone and in tests (GDD: flat physics,
    /// rotation locked). Units follow the Blender model: 1 unit = 10 cm of a real board, centre 0,
    /// seat 0 shoots from the baseline at y = -<see cref="BaseY"/> towards +y.
    ///
    /// Rules (1v1, Quick): seat 0 plays white, seat 1 black, 9 coins each, and the red queen. Pocket
    /// your own coin and you shoot again. Pocket the queen and you must cover it (pocket one of your
    /// own) on the same shot or your next one, or it goes back to the centre. Pocketing the striker is
    /// a foul: one of your pocketed coins comes back and the turn passes. Your last coin cannot go in
    /// while the queen is still open; if it does, it comes back. First to pocket all nine wins.
    /// Points (for the timer): 1 per coin, 3 for a covered queen.
    /// </summary>
    public sealed class CarromTable
    {
        public const int White = 0, Black = 1, Queen = 2, Striker = 3;
        public const int CoinsEach = 9;
        public const int QueenPoints = 3;

        public const float Half = 3.7f;                    // playing surface, centre to edge
        public const float CoinR = 0.2f, StrikerR = 0.26f; // bigger than life, like the reference game: easy to see and aim
        public const float CoinH = 0.07f, StrikerH = 0.075f;
        public const float PocketR = 0.33f;
        public const float Frame = 0.22f;                  // the wooden frame round the surface
        public const float PocketAt = Half - 0.36f;        // pocket centres sit in the corners
        public const float Catch = 0.3f;                   // a piece whose centre comes this close drops in
        public const float BaseY = 2.526f;                 // striker centre on the baseline, from the centre
        public const float BaseHalf = 2.05f;               // how far it may slide along the line

        // movement measured frame by frame from the reference video (Dec 2026)
        public const float Friction = 4.0f;                // steady slowing, units/s²
        public const float Drag = 0.032f;                  // extra slowing in proportion to speed squared
        public const float StopSpeed = 0.09f;
        public const float CoinBounce = 0.9f, WallBounce = 0.64f;
        public const float WallGrip = 0.75f;               // how much speed along the frame a piece keeps when it hits it
        public const float MinShot = 3.9f, MaxShot = 18f;
        public const float StepSeconds = 1f / 240f;
        const float MaxShotSeconds = 12f;

        public static readonly Vector2[] Pockets =
        {
            new Vector2(-PocketAt, -PocketAt), new Vector2(PocketAt, -PocketAt),
            new Vector2(-PocketAt, PocketAt), new Vector2(PocketAt, PocketAt)
        };

        public sealed class Piece
        {
            public int id, kind;
            public float r, mass;
            public Vector2 pos, vel;
            public bool active = true;
        }

        public readonly List<Piece> Pieces = new List<Piece>();
        public readonly Piece StrikerPiece;
        public readonly int[] Pocketed = new int[2];

        /// <summary>The seat that owns the queen (covered), or -1.</summary>
        public int QueenOwner { get; private set; } = -1;
        /// <summary>The seat that pocketed the queen and must cover it on its next shot, or -1.</summary>
        public int QueenPending { get; private set; } = -1;
        public bool QueenOnBoard => QueenOwner < 0 && QueenPending < 0;

        /// <summary>Pieces pocketed by the shot in play, in order.</summary>
        public readonly List<Piece> Potted = new List<Piece>();
        public bool Moving { get; private set; }
        public float ShotTime { get; private set; }

        /// <summary>Two pieces struck each other: closing speed, contact point.</summary>
        public event Action<float, Vector2> Hit;
        /// <summary>A piece came off the frame: speed into it, where.</summary>
        public event Action<float, Vector2> Wall;
        /// <summary>A piece dropped: the piece, which pocket.</summary>
        public event Action<Piece, int> Dropped;

        float carry;

        public static int ColourOf(int seat) => seat == 0 ? White : Black;
        public static float BaseOf(int seat) => seat == 0 ? -BaseY : BaseY;
        public static float ForwardOf(int seat) => seat == 0 ? 1f : -1f;

        public int Points(int seat) => Pocketed[ColourOf(seat)] + (QueenOwner == seat ? QueenPoints : 0);

        /// <param name="spin">Turns the opening rosette, so no two matches start identically.</param>
        public CarromTable(float spin = 0f)
        {
            // queen in the middle, six round her, twelve round those: nine of each colour
            Add(Queen, CoinR, 1f, Vector2.zero);
            for (var i = 0; i < 6; i++)
            {
                var a = spin + i * Mathf.PI / 3f;
                Add(i % 2 == 0 ? White : Black, CoinR, 1f, Dir(a) * (CoinR * 2f + 0.004f));
            }
            for (var i = 0; i < 12; i++)
            {
                var a = spin + i * Mathf.PI / 6f;
                var r = i % 2 == 0 ? CoinR * 4f + 0.008f : 2f * Mathf.Sqrt(3f) * CoinR + 0.008f;
                Add(i % 2 == 0 ? Black : White, CoinR, 1f, Dir(a) * r);
            }
            StrikerPiece = Add(Striker, StrikerR, 1.6f, new Vector2(0f, -BaseY));
        }

        static Vector2 Dir(float a) => new Vector2(Mathf.Cos(a), Mathf.Sin(a));

        // ---------- online: the shooter plays a shot out ahead and uploads where everything stopped ----------

        /// <summary>A copy of the table as it stands, to play a shot out ahead without touching the real one.</summary>
        public CarromTable Clone()
        {
            var c = new CarromTable();
            for (var i = 0; i < Pieces.Count; i++)
            {
                c.Pieces[i].pos = Pieces[i].pos;
                c.Pieces[i].vel = Pieces[i].vel;
                c.Pieces[i].active = Pieces[i].active;
            }
            c.Pocketed[0] = Pocketed[0];
            c.Pocketed[1] = Pocketed[1];
            c.QueenOwner = QueenOwner;
            c.QueenPending = QueenPending;
            return c;
        }

        /// <summary>Every piece's place: x, y, and 1 if it is on the board (0 if pocketed).</summary>
        public float[] Snapshot()
        {
            var s = new float[Pieces.Count * 3];
            for (var i = 0; i < Pieces.Count; i++)
            {
                s[i * 3] = Pieces[i].pos.x;
                s[i * 3 + 1] = Pieces[i].pos.y;
                s[i * 3 + 2] = Pieces[i].active ? 1f : 0f;
            }
            return s;
        }

        /// <summary>
        /// Snaps every piece to the shooter's snapshot once the shot has stopped here too. A piece the snapshot
        /// shows pocketed counts as pocketed by this shot, and the reverse, so the rules see what the shooter saw.
        /// </summary>
        public void Restore(float[] s)
        {
            if (s == null || s.Length != Pieces.Count * 3) return;
            for (var i = 0; i < Pieces.Count; i++)
            {
                var p = Pieces[i];
                var active = s[i * 3 + 2] > 0.5f;
                if (p.active && !active && !Potted.Contains(p)) Potted.Add(p);
                if (!p.active && active) Potted.Remove(p);
                p.pos = new Vector2(s[i * 3], s[i * 3 + 1]);
                p.vel = Vector2.zero;
                p.active = active;
            }
        }

        Piece Add(int kind, float r, float mass, Vector2 pos)
        {
            var p = new Piece { id = Pieces.Count, kind = kind, r = r, mass = mass, pos = pos };
            Pieces.Add(p);
            return p;
        }

        // ---------- shooting ----------

        /// <summary>Puts the striker on <paramref name="seat"/>'s baseline, at the free spot nearest <paramref name="x"/>.</summary>
        public void PlaceStriker(int seat, float x)
        {
            var s = StrikerPiece;
            s.active = true;
            s.vel = Vector2.zero;
            s.pos = new Vector2(Mathf.Clamp(x, -BaseHalf, BaseHalf), BaseOf(seat));
        }

        public bool StrikerBlocked => Overlapping(StrikerPiece.pos, StrikerR, StrikerPiece);

        public void Shoot(int seat, Shot shot)
        {
            PlaceStriker(seat, shot.x);
            var speed = Mathf.Clamp(shot.vel.magnitude, 0f, MaxShot);
            StrikerPiece.vel = speed > 0f ? shot.vel.normalized * speed : Vector2.zero;
            Potted.Clear();
            Moving = true;
            ShotTime = 0f;
            carry = 0f;
        }

        /// <summary>Advances the shot in play by <paramref name="dt"/> seconds of board time, in fixed steps.</summary>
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

        /// <summary>Plays the shot in play to the end at once (tests, and replaying an online shot).</summary>
        public void Settle()
        {
            while (Moving) Advance(StepSeconds);
        }

        void Stop()
        {
            Moving = false;
            foreach (var p in Pieces) p.vel = Vector2.zero;
        }

        void Step(float h)
        {
            foreach (var p in Pieces)
            {
                if (!p.active) continue;
                var speed = p.vel.magnitude;
                if (speed <= 0f) continue;
                var slowed = speed - (Friction + Drag * speed * speed) * h;
                p.vel = slowed < StopSpeed ? Vector2.zero : p.vel * (slowed / speed);
                p.pos += p.vel * h;
            }

            for (var i = 0; i < Pieces.Count; i++)
            {
                var a = Pieces[i];
                if (!a.active) continue;
                for (var j = i + 1; j < Pieces.Count; j++)
                {
                    var b = Pieces[j];
                    if (!b.active) continue;
                    var d = b.pos - a.pos;
                    var min = a.r + b.r;
                    var distSq = d.sqrMagnitude;
                    if (distSq >= min * min || distSq < 1e-10f) continue;

                    var dist = Mathf.Sqrt(distSq);
                    var n = d / dist;
                    var total = a.mass + b.mass;
                    var overlap = min - dist;
                    a.pos -= n * (overlap * b.mass / total);
                    b.pos += n * (overlap * a.mass / total);

                    var closing = Vector2.Dot(b.vel - a.vel, n);
                    if (closing >= 0f) continue;
                    var impulse = -(1f + CoinBounce) * closing / (1f / a.mass + 1f / b.mass);
                    a.vel -= n * (impulse / a.mass);
                    b.vel += n * (impulse / b.mass);
                    Hit?.Invoke(-closing, a.pos + n * a.r);
                }
            }

            foreach (var p in Pieces)
            {
                if (!p.active) continue;
                for (var k = 0; k < Pockets.Length; k++)
                {
                    if ((p.pos - Pockets[k]).sqrMagnitude > Catch * Catch) continue;
                    p.active = false;
                    p.vel = Vector2.zero;
                    p.pos = Pockets[k];
                    Potted.Add(p);
                    Dropped?.Invoke(p, k);
                    break;
                }
                if (!p.active) continue;

                var limit = Half - p.r;
                if (p.pos.x < -limit) { p.pos.x = -limit; Bounce(ref p.vel.x, ref p.vel.y, 1f, p.pos); }
                else if (p.pos.x > limit) { p.pos.x = limit; Bounce(ref p.vel.x, ref p.vel.y, -1f, p.pos); }
                if (p.pos.y < -limit) { p.pos.y = -limit; Bounce(ref p.vel.y, ref p.vel.x, 1f, p.pos); }
                else if (p.pos.y > limit) { p.pos.y = limit; Bounce(ref p.vel.y, ref p.vel.x, -1f, p.pos); }
            }
        }

        void Bounce(ref float v, ref float along, float sign, Vector2 at)
        {
            if (v * sign >= 0f) return; // only resting on it or already leaving
            Wall?.Invoke(Mathf.Abs(v), at);
            along *= WallGrip;
            v = sign * Mathf.Abs(v) * WallBounce;
        }

        bool AllStill()
        {
            foreach (var p in Pieces)
                if (p.active && p.vel.sqrMagnitude > 0f)
                    return false;
            return true;
        }

        // ---------- rules ----------

        /// <summary>Everything has stopped: applies the rules to the shot <paramref name="seat"/> just played.</summary>
        public ShotOutcome Resolve(int seat)
        {
            var mine = ColourOf(seat);
            var theirs = 1 - mine;
            var o = new ShotOutcome { seat = seat, winner = -1 };
            foreach (var p in Potted)
            {
                if (p.kind == Striker) o.foul = true;
                else if (p.kind == Queen) o.queenPocketed = true;
                else if (p.kind == mine) o.own++;
                else o.theirs++;
            }
            Pocketed[mine] += o.own;
            Pocketed[theirs] += o.theirs;

            // the queen: covered by an own coin on this shot or the next, else she goes back
            if (QueenPending == seat)
            {
                QueenPending = -1;
                if (!o.foul && o.own > 0)
                {
                    QueenOwner = seat;
                    o.queenCovered = true;
                }
                else
                {
                    Respawn(Queen);
                    o.queenReturned = true;
                }
            }
            if (o.queenPocketed)
            {
                if (o.foul)
                {
                    Respawn(Queen);
                    o.queenReturned = true;
                }
                else if (o.own > 0)
                {
                    QueenOwner = seat;
                    o.queenCovered = true;
                }
                else QueenPending = seat;
            }

            if (o.foul && Pocketed[mine] > 0)
            {
                Pocketed[mine]--;
                Respawn(mine);
                o.penaltyCoins++;
            }

            // nobody may finish while the queen is still open: a last coin that goes in too early comes back
            foreach (var colour in new[] { mine, theirs })
            {
                if (Pocketed[colour] < CoinsEach || QueenOwner >= 0) continue;
                Pocketed[colour]--;
                Respawn(colour);
                if (colour == mine)
                {
                    o.penaltyCoins++;
                    o.lastCoinEarly = true;
                }
            }

            o.extraTurn = !o.foul && (o.own > 0 || QueenPending == seat);
            if (Pocketed[mine] >= CoinsEach) o.winner = seat;
            else if (Pocketed[theirs] >= CoinsEach) o.winner = 1 - seat;
            Potted.Clear(); // this shot is settled
            return o;
        }

        /// <summary>Puts a pocketed piece of this kind back on the board, as near the centre as there is room.</summary>
        public Piece Respawn(int kind)
        {
            Piece piece = null;
            foreach (var p in Pieces)
                if (!p.active && p.kind == kind)
                    piece = p;
            if (piece == null) return null;

            var spot = Vector2.zero;
            for (var i = 1; i < 400 && Overlapping(spot, piece.r, piece); i++)
            {
                var angle = i * 2.4f; // spiral outwards
                spot = Dir(angle) * (0.07f * Mathf.Sqrt(i));
            }
            piece.pos = spot;
            piece.vel = Vector2.zero;
            piece.active = true;
            return piece;
        }

        public bool Overlapping(Vector2 pos, float r, Piece ignore)
        {
            foreach (var p in Pieces)
            {
                if (!p.active || p == ignore || p == StrikerPiece) continue;
                var min = r + p.r;
                if ((p.pos - pos).sqrMagnitude < min * min) return true;
            }
            return false;
        }

        /// <summary>The spot on a seat's baseline nearest x where the striker touches no coin.</summary>
        public float FreeSpot(int seat, float x)
        {
            var y = BaseOf(seat);
            for (var off = 0f; off <= BaseHalf * 2f; off += 0.05f)
            {
                foreach (var sign in new[] { 1f, -1f })
                {
                    var tryX = x + off * sign;
                    if (Mathf.Abs(tryX) <= BaseHalf && !Overlapping(new Vector2(tryX, y), StrikerR, StrikerPiece)) return tryX;
                }
            }
            return x;
        }

        /// <summary>True if any active piece other than the ignored ones sits within <paramref name="width"/> of the segment a-b.</summary>
        public bool PathBlocked(Vector2 a, Vector2 b, float width, Piece ignore)
        {
            var ab = b - a;
            var lenSq = ab.sqrMagnitude;
            foreach (var p in Pieces)
            {
                if (!p.active || p == ignore || p == StrikerPiece) continue;
                var t = lenSq > 0f ? Mathf.Clamp01(Vector2.Dot(p.pos - a, ab) / lenSq) : 0f;
                if ((a + ab * t - p.pos).sqrMagnitude < width * width) return true;
            }
            return false;
        }

        // ---------- aim preview ----------

        /// <summary>The striker's path for the aim line: up to its first bounce, then on to whatever it meets next.</summary>
        public struct Trace
        {
            public List<Vector2> points;     // start, bounce (if any), end
            public Piece hit;                // the first piece it meets, or null
            public Vector2 hitDir;           // the way that piece will be knocked
        }

        public Trace TraceShot(Vector2 from, Vector2 dir, float length = 9f)
        {
            var t = new Trace { points = new List<Vector2> { from } };
            var pos = from;
            dir = dir.normalized;
            var left = length;
            for (var leg = 0; leg < 2 && left > 0f; leg++)
            {
                var best = left;
                Piece hit = null;
                foreach (var p in Pieces)
                {
                    if (!p.active || p == StrikerPiece) continue;
                    var d = RayCircle(pos, dir, p.pos, StrikerR + p.r);
                    if (d >= 0f && d < best)
                    {
                        best = d;
                        hit = p;
                    }
                }
                // the frame
                var limit = Half - StrikerR;
                var wallAt = float.MaxValue;
                var wallNormal = Vector2.zero;
                if (dir.x > 1e-5f) Consider((limit - pos.x) / dir.x, Vector2.left, ref wallAt, ref wallNormal);
                if (dir.x < -1e-5f) Consider((-limit - pos.x) / dir.x, Vector2.right, ref wallAt, ref wallNormal);
                if (dir.y > 1e-5f) Consider((limit - pos.y) / dir.y, Vector2.down, ref wallAt, ref wallNormal);
                if (dir.y < -1e-5f) Consider((-limit - pos.y) / dir.y, Vector2.up, ref wallAt, ref wallNormal);

                if (hit != null && best <= wallAt)
                {
                    var contact = pos + dir * best;
                    t.points.Add(contact);
                    t.hit = hit;
                    t.hitDir = (hit.pos - contact).normalized;
                    return t;
                }
                if (wallAt < left)
                {
                    pos += dir * wallAt;
                    t.points.Add(pos);
                    left -= wallAt;
                    // the frame takes more of the speed into it than of the speed along it, so it comes off a little flatter
                    var into = Vector2.Dot(dir, wallNormal) * wallNormal;
                    dir = ((dir - into) * WallGrip - into * WallBounce).normalized;
                    continue;
                }
                t.points.Add(pos + dir * left);
                return t;
            }
            return t;
        }

        /// <summary>
        /// The Hard bot with nothing lined up: it plays a few shots at its coins out on a copy of the board and
        /// takes the one that pockets the most (a break-out shot, a combination), if any does.
        /// </summary>
        void TryAhead(int seat, System.Random rng, ref Shot best)
        {
            var mine = ColourOf(seat);
            var targets = new List<Piece>();
            foreach (var p in Pieces)
                if (p.active && (p.kind == mine || p.kind == Queen)) targets.Add(p);
            if (targets.Count == 0) return;
            int Ahead(CarromTable t)
            {
                var n = 0;
                foreach (var p in t.Pieces)
                    if (p.active && p.kind == mine && (p.pos.y - BaseOf(seat)) * ForwardOf(seat) > 0.3f) n++;
                return n;
            }
            var before = Ahead(this);
            var bestGain = 0;
            for (var i = 0; i < 5; i++)
            {
                var x = FreeSpot(seat, ((float)rng.NextDouble() * 2f - 1f) * BaseHalf);
                var target = targets[rng.Next(targets.Count)];
                var off = ((float)rng.NextDouble() * 2f - 1f) * CoinR; // not always full in the face
                var dir = (target.pos + new Vector2(off, 0f) - new Vector2(x, BaseOf(seat))).normalized;
                if (dir.y * ForwardOf(seat) < 0.12f)
                {
                    // it lies behind the line: off the far side and back
                    var a = ((float)rng.NextDouble() * 2f - 1f) * 1.1f;
                    dir = new Vector2(Mathf.Sin(a), Mathf.Cos(a) * ForwardOf(seat));
                }
                var shot = new Shot { x = x, vel = dir * Mathf.Lerp(10f, MaxShot, (float)rng.NextDouble()) };
                var ahead = Clone();
                ahead.Shoot(seat, shot);
                ahead.Settle();
                var gain = Mathf.Max(0, Ahead(ahead) - before); // failing a pocket, bring a coin out from behind the line
                foreach (var p in ahead.Potted)
                    gain += p.kind == Striker ? -100 : p.kind == mine || p.kind == Queen ? 20 : -10;
                if (gain <= bestGain) continue;
                bestGain = gain;
                best = shot;
            }
        }

        static void Consider(float d, Vector2 normal, ref float best, ref Vector2 bestNormal)
        {
            if (d < 0f || d >= best) return;
            best = d;
            bestNormal = normal;
        }

        /// <summary>Distance along a ray (unit dir) to where it first comes within r of c, or -1.</summary>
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

        // ---------- computer player ----------

        /// <summary>
        /// A shot for <paramref name="seat"/>. For each coin it may play and each pocket, it checks that
        /// the coin's run to the pocket is clear and that the striker can reach the spot behind the coin,
        /// rates the shot (straighter, shorter, the queen a little higher) and takes the best. With
        /// <paramref name="banks"/> it also tries shots off a side wall. <paramref name="noiseDegrees"/>
        /// then turns the aim a little, drawn from the round's seeded generator.
        /// </summary>
        public Shot PlanShot(int seat, float noiseDegrees, bool banks, System.Random rng)
        {
            var mine = ColourOf(seat);
            var baseY = BaseOf(seat);
            var forward = ForwardOf(seat);
            var slow = Friction + Drag * 50f; // rough slowing over a typical shot
            var best = new Shot();
            var bestRating = float.MinValue;

            // the queen must be pocketed before the last coin; a pending queen must be covered with a coin
            var lastCoin = Pocketed[mine] == CoinsEach - 1 && QueenOnBoard;

            foreach (var coin in Pieces)
            {
                if (!coin.active) continue;
                var allowed = coin.kind == mine && !lastCoin || coin.kind == Queen && QueenPending < 0;
                if (!allowed) continue;
                foreach (var pocket in Pockets)
                {
                    var toPocket = pocket - coin.pos;
                    var coinRun = toPocket.magnitude;
                    if (coinRun < 0.01f) continue;
                    var push = toPocket / coinRun;
                    if (PathBlocked(coin.pos, pocket, CoinR * 2f - 0.03f, coin)) continue;
                    var contact = coin.pos - push * (CoinR + StrikerR);

                    for (var x = -BaseHalf; x <= BaseHalf + 0.001f; x += BaseHalf / 6f)
                    {
                        var from = new Vector2(x, baseY);
                        if (Overlapping(from, StrikerR, StrikerPiece)) continue;
                        Rate(from, contact, contact, 0f);
                        if (!banks) continue;
                        // off a side wall: aim at the contact point's mirror image beyond the wall, stretched
                        // because the wall keeps less of the sideways speed than of the rest (the angle comes out steeper)
                        foreach (var side in new[] { -1f, 1f })
                        {
                            var wall = side * (Half - StrikerR);
                            var mirror = new Vector2(wall + (wall - contact.x) * WallGrip / WallBounce, contact.y);
                            var k = (wall - from.x) / (mirror.x - from.x);
                            if (k <= 0f || k >= 1f) continue;
                            var bounce = from + (mirror - from) * k;
                            if (Mathf.Abs(bounce.y) > Half - 0.8f) continue; // too near a pocket corner
                            Rate(from, bounce, contact, 25f);
                        }

                        void Rate(Vector2 start, Vector2 via, Vector2 end, float penalty)
                        {
                            var leg1 = via - start;
                            var run1 = leg1.magnitude;
                            if (run1 < 0.01f) return;
                            var dir = leg1 / run1;
                            if (dir.y * forward < 0.12f) return;              // must leave the line forwards
                            var arrive = (end - via).sqrMagnitude > 1e-6f ? (end - via).normalized : dir;
                            var straight = Vector2.Dot(arrive, push);
                            if (straight < 0.35f) return;                    // too thin a cut to trust
                            if (PathBlocked(start, via, StrikerR + CoinR - 0.02f, coin)) return;
                            var run2 = (end - via).magnitude;
                            if (run2 > 0.01f && PathBlocked(via, end, StrikerR + CoinR - 0.02f, coin)) return;
                            var run = run1 + run2;

                            var rating = straight * 100f - run * 2.4f - coinRun * 4f + (coin.kind == Queen ? 15f : 0f) - penalty;
                            if (rating <= bestRating) return;
                            bestRating = rating;

                            // enough speed for the coin to reach the pocket with some to spare
                            var coinSpeed = Mathf.Sqrt(2f * slow * coinRun) * 1.5f + 2f;
                            var hitSpeed = coinSpeed / (straight * 1.2f);
                            var speed = Mathf.Sqrt(hitSpeed * hitSpeed + 2f * slow * run) * 1.1f;
                            if (penalty > 0f) speed /= WallBounce;
                            best = new Shot { x = start.x, vel = dir * Mathf.Clamp(speed, 5.5f, MaxShot) };
                        }
                    }
                }
            }

            if (bestRating == float.MinValue)
            {
                // nothing lines up: knock into the nearest coin we may play and hope
                var x = FreeSpot(seat, 0f);
                var from = new Vector2(x, baseY);
                var aimAt = new Vector2(0f, 0f);
                var nearest = float.MaxValue;
                foreach (var coin in Pieces)
                {
                    if (!coin.active || coin == StrikerPiece || (coin.kind != mine && coin.kind != Queen)) continue;
                    var d = (coin.pos - from).sqrMagnitude;
                    if ((coin.pos.y - baseY) * forward < 0.3f || d >= nearest) continue;
                    nearest = d;
                    aimAt = coin.pos;
                }
                var dir = (aimAt - from).normalized;
                if (dir.y * forward < 0.12f) dir = new Vector2(0f, forward);
                best = new Shot { x = x, vel = dir * 12f };
                if (nearest == float.MaxValue)
                {
                    // every coin left lies behind the line: a hard shot off the far side, a new angle each time
                    var a = ((float)rng.NextDouble() * 2f - 1f) * 1.1f;
                    best.x = FreeSpot(seat, ((float)rng.NextDouble() * 2f - 1f) * BaseHalf);
                    best.vel = new Vector2(Mathf.Sin(a), Mathf.Cos(a) * forward) * MaxShot;
                }
                if (banks) TryAhead(seat, rng, ref best);
            }

            var wobble = ((float)rng.NextDouble() * 2f - 1f) * noiseDegrees * Mathf.Deg2Rad;
            float cos = Mathf.Cos(wobble), sin = Mathf.Sin(wobble);
            best.vel = new Vector2(best.vel.x * cos - best.vel.y * sin, best.vel.x * sin + best.vel.y * cos);
            return best;
        }
    }
}
