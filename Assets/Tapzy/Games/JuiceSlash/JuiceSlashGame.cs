using System.Collections.Generic;
using Tapzy.GameKit;
using Tapzy.UI;
using UnityEngine;
using UnityEngine.UI;

namespace Tapzy.Games.JuiceSlash
{
    /// <summary>
    /// Juice Slash: fruit is thrown up from the bottom; swipe to slice it.
    /// Classic: three missed fruit end the round, and slicing a bomb ends it at once.
    /// Timed (60 s): no misses; a bomb costs 10 seconds.
    ///
    /// Slicing 3 or more fruit in one swipe is a combo worth +1 per fruit. Special fruit: golden
    /// (slice it again and again for a bonus), frost (slows everything for 3 s), frenzy banana
    /// (a fruit storm for 4 s). The fruit are flat stand-ins until the 3D fruit arrive (plan step 17).
    ///
    /// Score: 1 per fruit, the combo bonus, 2 per golden hit and 10 for its last.
    /// </summary>
    [MiniGame("juice_slash", "Juice Slash", Kind = "Arcade", Colour = "FF7A2F", Order = 4, DiamondLimit = 3, Target1 = 250, Target2 = 500,
        Variants = "Classic,Timed 60s", MaxScorePerSecond = 15f, ScoreBase = 60f, MinDuration = 3f, MissionScore = 60)]
    public class JuiceSlashGame : MiniGameBase
    {
        const float Gravity = 2200f;
        const float LaunchY = -1050f;
        const float SliceExtra = 20f;   // a little forgiving: a near miss with a thumb should still cut
        const float MaxX = 450f;
        const int MaxLives = 3;
        const float TrailLife = 0.18f;
        const float SplatLife = 2f;
        const int GoldenHits = 8;
        const float FrostSeconds = 3f, FrenzySeconds = 4f, BombPenalty = 10f;

        enum Kind { Watermelon, Orange, Apple, Banana, Golden, Frost, Bomb }

        struct Look { public Color skin, flesh; public float radius; }

        static Look LookOf(Kind k)
        {
            switch (k)
            {
                case Kind.Watermelon: return new Look { skin = Theme.Hex("2E9E4F"), flesh = Theme.Hex("FF4D6D"), radius = 95f };
                case Kind.Orange: return new Look { skin = Theme.Hex("FF9A1F"), flesh = Theme.Hex("FFD27A"), radius = 75f };
                case Kind.Apple: return new Look { skin = Theme.Hex("E53935"), flesh = Theme.Hex("FFF3C4"), radius = 72f };
                case Kind.Banana: return new Look { skin = Theme.Hex("FFE14D"), flesh = Theme.Hex("FFF8D6"), radius = 70f };
                case Kind.Golden: return new Look { skin = Theme.Coin, flesh = Theme.Hex("FFF2B3"), radius = 80f };
                case Kind.Frost: return new Look { skin = Theme.Hex("8FE3FF"), flesh = Theme.Hex("E6FAFF"), radius = 75f };
                default: return new Look { skin = Theme.Dark, flesh = Theme.Bad, radius = 80f };
            }
        }

        class Thing
        {
            public Kind kind;
            public Image body;
            public Vector2 pos, vel;
            public float spin, angle, radius, sparkTimer;
            public int hits;
            public bool bomb => kind == Kind.Bomb;
        }

        class Fade
        {
            public Image image;
            public Vector2 vel;
            public float age, life, spin;
            public Color colour;
            public bool gravity;
        }

        readonly List<Thing> things = new List<Thing>();
        readonly List<Fade> pieces = new List<Fade>();
        readonly List<Fade> trails = new List<Fade>();
        readonly List<Fade> splats = new List<Fade>();
        readonly List<Image> hearts = new List<Image>();
        RectTransform splatLayer;
        Image tint;
        int misses, swipeCount;
        float untilWave, frost, frenzy, frenzyTick;
        bool hasLast;
        Vector2 lastPointer;

        bool Timed => Variant == 1;
        protected override float TimeLimit => Timed ? 60f : 0f;
        protected override bool AllowContinue => !Timed;
        protected override string Hint => "Swipe to slice fruit";

        /// <summary>Frost slows the fruit (not the clock or the blade).</summary>
        float FruitTime => frost > 0f ? 0.45f : 1f;

        protected override void OnStart()
        {
            splatLayer = Ui.Node(Field, "Splats", Vector2.zero, new Vector2(Ui.W, Ui.H));
            tint = Box(Vector2.zero, new Vector2(Ui.W, Ui.H), Theme.Diamond.Alpha(0f), false);
            tint.raycastTarget = false;
            if (!Timed)
                for (var i = 0; i < MaxLives; i++)
                    hearts.Add(Disc(new Vector2(-440f + i * 70f, 700f), 50f, Theme.Bad));
            untilWave = 0.6f;
        }

        protected override void OnTick(float dt)
        {
            var fdt = dt * FruitTime;
            frost = Mathf.Max(0f, frost - dt);
            tint.color = Theme.Diamond.Alpha(frost > 0f ? 0.12f + 0.04f * Mathf.Sin(Elapsed * 6f) : Mathf.Max(0f, tint.color.a - dt));

            if (frenzy > 0f)
            {
                frenzy -= dt;
                frenzyTick -= dt;
                if (frenzyTick <= 0f)
                {
                    frenzyTick = 0.14f;
                    StormFruit();
                }
            }

            untilWave -= fdt;
            if (untilWave <= 0f)
            {
                SpawnWave();
                untilWave = Mathf.Lerp(1.6f, 0.9f, Mathf.Clamp01(Elapsed / 90f));
            }

            HandleSlicing();
            MoveThings(fdt);
            TickFades(pieces, dt);
            TickFades(trails, dt);
            TickFades(splats, dt);
        }

        // ----- spawning -----

        void SpawnWave()
        {
            var maxCount = Mathf.Clamp(1 + (int)(Elapsed / 15f), 1, 4);
            var count = Rand(1, maxCount + 1);
            var bombChance = Elapsed < 8f ? 0f : Mathf.Lerp(0.1f, 0.2f, Mathf.Clamp01((Elapsed - 8f) / 60f));
            var slot = 2f * (MaxX - 90f) / count; // one slot per object so a wave never overlaps itself
            for (var i = 0; i < count; i++)
            {
                var x0 = -(MaxX - 90f) + (i + Rand(0.15f, 0.85f)) * slot;
                var apex = Rand(100f, 650f);
                var vy = Mathf.Sqrt(2f * Gravity * (apex - LaunchY));
                var flight = 2f * vy / Gravity;
                var endX = Mathf.Clamp(x0 + Rand(-250f, 250f), -MaxX, MaxX);
                Spawn(new Vector2(x0, LaunchY), new Vector2((endX - x0) / flight, vy), PickKind(bombChance));
            }
        }

        Kind PickKind(float bombChance)
        {
            var r = Rng.NextDouble();
            if (r < bombChance) return Kind.Bomb;
            r = Rng.NextDouble();
            if (Elapsed > 5f && frenzy <= 0f && frost <= 0f)
            {
                if (r < 0.03) return Kind.Golden;
                if (r < 0.06) return Kind.Frost;
                if (r < 0.09) return Kind.Banana;
            }
            return (Kind)Rand(0, 3);
        }

        /// <summary>Frenzy: fruit fly in from both sides, no bombs.</summary>
        void StormFruit()
        {
            var side = Rng.NextDouble() < 0.5 ? -1f : 1f;
            var pos = new Vector2(side * 620f, Rand(-500f, 0f));
            var vel = new Vector2(-side * Rand(700f, 1100f), Rand(900f, 1500f));
            Spawn(pos, vel, (Kind)Rand(0, 3));
        }

        void Spawn(Vector2 pos, Vector2 vel, Kind kind)
        {
            var look = LookOf(kind);
            var t = new Thing { kind = kind, pos = pos, vel = vel, spin = Rand(-120f, 120f), radius = look.radius };
            if (kind == Kind.Bomb)
            {
                t.body = Disc(pos, look.radius * 2f, Theme.Dark);
                Ui.Disc(t.body.transform, Theme.Bad.Alpha(0.6f), Vector2.zero, look.radius * 1.2f);
                Ui.Box(t.body.transform, Theme.TextDim, new Vector2(0f, look.radius * 0.95f), new Vector2(14f, 36f), null, false);
                Sfx.Blip(90f, 0.2f, 0.12f); // the fuse hisses as it comes up
            }
            else if (kind == Kind.Banana)
            {
                t.body = Box(pos, new Vector2(look.radius * 2.4f, look.radius * 0.9f), look.skin);
                Ui.Box(t.body.transform, look.skin.Shade(0.75f), new Vector2(look.radius * 1.1f, 0f), new Vector2(18f, 22f), null, false);
            }
            else
            {
                t.body = Disc(pos, look.radius * 2f, look.skin);
                if (kind == Kind.Watermelon)
                    for (var s = -1; s <= 1; s++)
                        Ui.Box(t.body.transform, look.skin.Shade(0.7f), new Vector2(s * 50f, 0f), new Vector2(12f, look.radius * 1.6f), null, false);
                Ui.Disc(t.body.transform, Color.Lerp(look.skin, Color.white, 0.55f), new Vector2(-look.radius * 0.3f, look.radius * 0.3f), look.radius * 0.7f);
                if (kind == Kind.Golden) Ui.Disc(t.body.transform, Color.white.Alpha(0.5f), Vector2.zero, look.radius * 0.5f);
            }
            things.Add(t);
        }

        // ----- slicing -----

        void HandleSlicing()
        {
            if (!PointerHeld)
            {
                if (hasLast) EndSwipe();
                hasLast = false;
                return;
            }
            if (PointerDown || !hasLast)
            {
                hasLast = true;
                lastPointer = PointerPos;
                swipeCount = 0;
                return;
            }
            var from = lastPointer;
            var to = PointerPos;
            if ((to - from).sqrMagnitude < 16f) return;
            lastPointer = to;
            AddTrail(from, to);

            for (var i = things.Count - 1; i >= 0; i--)
            {
                var t = things[i];
                if (SegmentDistance(t.pos, from, to) > t.radius + (t.bomb ? 0f : SliceExtra)) continue;
                if (t.kind == Kind.Golden)
                {
                    HitGolden(t, to - from, i);
                    continue;
                }
                things.RemoveAt(i);
                if (t.bomb)
                {
                    HitBomb(t);
                    if (!Playing) return;
                }
                else SliceFruit(t, to - from);
            }
        }

        /// <summary>A swipe ended: 3 or more fruit in it is a combo.</summary>
        void EndSwipe()
        {
            if (swipeCount < 3) return;
            Score += swipeCount;
            Pop(swipeCount + " Fruit Combo +" + swipeCount, new Vector2(Mathf.Clamp(lastPointer.x, -250f, 250f), Mathf.Clamp(lastPointer.y + 120f, -500f, 600f)), Theme.Coin, 64);
            ShowCombo(swipeCount, "Combo x");
            HitStop(0.05f); // 3 frames
            Haptics.Medium();
            Sfx.Great();
            swipeCount = 0;
        }

        void SliceFruit(Thing t, Vector2 dir)
        {
            swipeCount++;
            Score += 1;
            Sfx.Rise(swipeCount - 1, 620f, 0.05f, 0.22f);
            Haptics.Light();
            var look = LookOf(t.kind);
            SplitHalves(t, dir, look);
            Splat(t.pos, look.flesh, t.radius);
            Burst(t.pos, look.flesh, 10, 600f, 18f, 0.45f, 1600f);
            if (swipeCount < 3) Pop("+1", t.pos, Theme.Text);

            if (t.kind == Kind.Frost)
            {
                frost = FrostSeconds;
                Pop("Freeze!", t.pos + new Vector2(0f, 90f), Theme.Diamond, 72);
                Sfx.Blip(1500f, 0.2f, 0.2f);
            }
            else if (t.kind == Kind.Banana)
            {
                frenzy = FrenzySeconds;
                frenzyTick = 0f;
                Pop("Frenzy!", t.pos + new Vector2(0f, 90f), Theme.Coin, 80);
                Flash(Theme.Coin, 0.25f);
                Sfx.Great();
            }
            Destroy(t.body.gameObject);
        }

        /// <summary>Golden fruit takes many slices: each one knocks it back up and pays, the last bursts it.</summary>
        void HitGolden(Thing t, Vector2 dir, int index)
        {
            t.hits++;
            swipeCount++;
            var last = t.hits >= GoldenHits;
            var points = last ? 10 : 2;
            Score += points;
            Pop("+" + points, t.pos + new Vector2(0f, 80f), Theme.Coin, last ? 80 : 56);
            Burst(t.pos, Theme.Coin, 6, 400f, 14f, 0.3f);
            Sfx.Rise(t.hits, 700f, 0.05f, 0.24f);
            Haptics.Light();
            if (!last)
            {
                t.vel = new Vector2(t.vel.x * 0.3f + dir.normalized.x * 120f, Mathf.Max(t.vel.y, 700f));
                t.body.SetScale(1.15f);
                return;
            }
            things.RemoveAt(index);
            SplitHalves(t, dir, LookOf(t.kind));
            Splat(t.pos, Theme.Coin, t.radius * 1.4f);
            Burst(t.pos, Theme.Coin, 20, 800f, 22f, 0.7f, 1200f);
            Flash(Theme.Coin, 0.3f);
            HitStop(0.06f);
            Destroy(t.body.gameObject);
        }

        /// <summary>The fruit splits along the swipe: two halves with a flesh-coloured cut face push apart along the swipe normal and spin.</summary>
        void SplitHalves(Thing t, Vector2 dir, Look look)
        {
            var d = dir.sqrMagnitude > 0.01f ? dir.normalized : Vector2.right;
            var normal = new Vector2(-d.y, d.x);
            var cutAngle = Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg;
            for (var s = -1; s <= 1; s += 2)
            {
                var half = Disc(t.pos + normal * s * 12f, t.radius * 2f, look.skin);
                half.type = Image.Type.Filled;
                half.fillMethod = Image.FillMethod.Radial360;
                half.fillAmount = 0.5f;
                half.fillOrigin = (int)Image.Origin360.Left;
                var face = Ui.Disc(half.transform, look.flesh, Vector2.zero, t.radius * 1.7f);
                face.type = Image.Type.Filled;
                face.fillMethod = Image.FillMethod.Radial360;
                face.fillAmount = 0.5f;
                face.fillOrigin = (int)Image.Origin360.Left;
                // the flat side of a half disc filled from the left lies along x; turn it onto the cut
                half.SetRot(cutAngle + (s > 0 ? 0f : 180f));
                pieces.Add(new Fade
                {
                    image = half, vel = t.vel * 0.25f + normal * s * 420f + Vector2.up * 120f, life = 0.9f,
                    colour = look.skin, gravity = true, spin = s * Rand(180f, 360f)
                });
            }
        }

        /// <summary>Juice in the fruit's colour on the background, fading over 2 seconds.</summary>
        void Splat(Vector2 at, Color colour, float size)
        {
            for (var i = 0; i < 4; i++)
            {
                var p = at + new Vector2(Rand(-size, size), Rand(-size, size)) * 0.6f;
                var img = Ui.Disc(splatLayer, colour.Alpha(0.45f), p, Rand(size * 0.5f, size * 1.3f));
                img.raycastTarget = false;
                splats.Add(new Fade { image = img, life = SplatLife, colour = colour.Alpha(0.45f) });
            }
        }

        void HitBomb(Thing t)
        {
            swipeCount = 0;
            Flash(Color.white, 0.95f); // the screen whites out
            Shake(30f, 0.45f);
            Haptics.Strong();
            Sfx.Blip(80f, 0.4f, 0.45f);
            Burst(t.pos, Theme.Flame, 24, 900f, 26f, 0.7f);
            Destroy(t.body.gameObject);
            if (Timed)
            {
                TimeLeft = Mathf.Max(0.01f, TimeLeft - BombPenalty);
                Pop("-10s", t.pos, Theme.Bad, 96);
                return;
            }
            Pop("Boom!", t.pos, Theme.Bad, 96);
            misses = MaxLives;
            RefreshHearts();
            EndRound();
        }

        /// <summary>The blade trail: a glowing streak that is thicker on faster swipes.</summary>
        void AddTrail(Vector2 from, Vector2 to)
        {
            var d = to - from;
            var speed = d.magnitude / Mathf.Max(Time.deltaTime, 0.001f);
            var width = Mathf.Clamp(speed / 260f, 8f, 34f);
            var angle = Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg;
            var glow = Box((from + to) * 0.5f, new Vector2(d.magnitude + width, width * 2.2f), Theme.Diamond.Alpha(0.35f), false);
            glow.SetRot(angle);
            glow.raycastTarget = false;
            trails.Add(new Fade { image = glow, life = TrailLife, colour = Theme.Diamond.Alpha(0.35f) });
            var core = Box((from + to) * 0.5f, new Vector2(d.magnitude + width, width), Color.white, false);
            core.SetRot(angle);
            core.raycastTarget = false;
            trails.Add(new Fade { image = core, life = TrailLife, colour = Color.white });
        }

        static float SegmentDistance(Vector2 p, Vector2 a, Vector2 b)
        {
            var ab = b - a;
            var t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude);
            return Vector2.Distance(p, a + ab * t);
        }

        // ----- motion -----

        void MoveThings(float dt)
        {
            for (var i = things.Count - 1; i >= 0; i--)
            {
                var t = things[i];
                t.vel.y -= Gravity * dt;
                t.pos += t.vel * dt;
                t.angle += t.spin * dt;
                t.body.SetPos(t.pos);
                t.body.SetRot(t.angle);
                if (t.body.transform.localScale.x > 1f) t.body.SetScale(Mathf.MoveTowards(t.body.transform.localScale.x, 1f, dt * 2f));
                if (t.bomb)
                {
                    // fuse sparkles
                    t.sparkTimer -= dt;
                    if (t.sparkTimer <= 0f)
                    {
                        t.sparkTimer = 0.07f;
                        var rad = (t.angle + 90f) * Mathf.Deg2Rad;
                        Burst(t.pos + new Vector2(Mathf.Cos(rad), Mathf.Sin(rad)) * (t.radius + 20f), Theme.Coin, 2, 160f, 10f, 0.25f);
                    }
                }
                if (t.vel.y >= 0f || t.pos.y > LaunchY - 60f) continue;

                things.RemoveAt(i);
                Destroy(t.body.gameObject);
                // bombs, specials and storm fruit falling away are never misses, and Timed mode has none
                if (t.bomb || Timed || t.kind == Kind.Golden || t.kind == Kind.Frost || t.kind == Kind.Banana || frenzy > 0f) continue;
                Pop("Miss", new Vector2(Mathf.Clamp(t.pos.x, -400f, 400f), -700f), Theme.Bad);
                Miss();
                if (misses >= MaxLives) return;
            }
        }

        void TickFades(List<Fade> list, float dt)
        {
            for (var i = list.Count - 1; i >= 0; i--)
            {
                var f = list[i];
                f.age += dt;
                if (f.age >= f.life)
                {
                    Destroy(f.image.gameObject);
                    list.RemoveAt(i);
                    continue;
                }
                if (f.gravity)
                {
                    f.vel.y -= Gravity * dt;
                    f.image.SetPos(f.image.GetPos() + f.vel * dt);
                    f.image.SetRot(f.image.transform.localEulerAngles.z + f.spin * dt);
                }
                var k = f.age / f.life;
                f.image.color = f.colour.Alpha(f.colour.a * (1f - k * k));
            }
        }

        // ----- lives -----

        void Miss()
        {
            if (misses >= MaxLives) return;
            misses++;
            Sfx.Bad();
            Haptics.Medium();
            RefreshHearts();
            if (misses >= MaxLives) EndRound();
        }

        void RefreshHearts()
        {
            for (var i = 0; i < hearts.Count; i++)
                hearts[i].color = i < MaxLives - misses ? Theme.Bad : Theme.PanelLight;
        }

        protected override void OnContinue()
        {
            foreach (var t in things) Destroy(t.body.gameObject);
            things.Clear();
            misses = MaxLives - 1;
            RefreshHearts();
            hasLast = false;
            untilWave = 1.2f;
        }
    }
}
