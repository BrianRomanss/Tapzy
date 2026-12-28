using System.Collections.Generic;
using Tapzy.GameKit;
using Tapzy.UI;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

namespace Tapzy.Games.JuiceSlash
{
    /// <summary>
    /// Juice Slash: fruit is thrown up from the bottom; swipe to slice it.
    /// Classic: three missed fruit end the round, and slicing a bomb ends it at once.
    /// Timed (60 s): no misses; a bomb costs 10 seconds.
    ///
    /// Slicing 3 or more fruit in one swipe, each within a moment of the last, is a combo worth +1 per
    /// fruit. Now and then a cut is critical, most often one through a fruit's core: +10.
    /// Special fruit: golden (slice it again and again for a bonus), frost (slows everything for
    /// 3 s), frenzy banana (a fruit storm for 4 s: no bombs, and none of its fruit can be missed).
    /// About every 35 s everything else clears off for one giant pomegranate: the first cut makes it hang in the
    /// air, every further cut counts, and after 3 s (or 30 hits) it bursts.
    ///
    /// The fruit are the Blender models (Tools/Blender/fruit.py) on a fixed 2D play plane, seen by an
    /// orthographic camera lined up with the Field (1 unit = 100 px). A slice swaps the whole fruit for
    /// its two pre-cut halves, turned so the cut runs along the swipe, and throws them apart (GDD).
    ///
    /// Score: 1 per fruit, the combo bonus, 10 per critical, 2 per golden hit and 10 for its last, 1 per hit on the giant and
    /// 10 for its burst. The chances are set so an average round scores what it did before criticals and the giant.
    /// </summary>
    [MiniGame("juice_slash", "Juice Slash", Kind = "Arcade", Colour = "19B8B0", Order = 4, DiamondLimit = 3, Target1 = 250, Target2 = 500,
        Variants = "Classic,Timed 60s", MaxScorePerSecond = 15f, ScoreBase = 60f, MinDuration = 3f, MissionScore = 60)]
    public class JuiceSlashGame : MiniGameBase
    {
        const float PxPerUnit = 100f;   // the fruit models are sized so 1 unit is 100 px of the Field
        const float HalfLife = 1.1f;
        const float Gravity = 2200f;
        const float LaunchY = -1050f;
        const float SliceExtra = 20f;   // a little forgiving: a near miss with a thumb should still cut
        const float MaxX = 450f;
        const int MaxLives = 3;
        const float SplatLife = 3f;
        const int GoldenHits = 8;
        const float FrostSeconds = 3f, FrenzySeconds = 4f, BombPenalty = 10f;
        const float ComboGap = 0.3f;    // seconds between two fruit of the same combo
        const float CoreCritical = 0.04f, EdgeCritical = 0.008f; // chance of a critical: through the core, and anywhere else
        const int CriticalPoints = 10, BurstPoints = 10, GiantHits = 30;
        const float GiantSeconds = 3.2f, GiantGravity = Gravity * 0.4f;
        const float BlastAt = 0.5f, BlastSeconds = 1.45f; // a bomb's rays shoot out, then it goes off, then the round is over
        static readonly Vector2 GiantSpot = new Vector2(0f, 120f);
        static readonly Color CriticalBlue = Theme.Hex("45B6FF"), FrenzyPink = Theme.Hex("FF4FA3");

        // the plain fruit come first, then the special ones
        enum Kind { Watermelon, Orange, Apple, Lemon, Lime, Kiwi, Strawberry, Pear, Peach, Pineapple, Banana, Golden, Frost, Pomegranate, Bomb }
        const int Plain = (int)Kind.Banana;

        /// <summary>The colour of a fruit's juice, its size, and how glossy its skin is.</summary>
        struct Look { public Color juice; public float radius, gloss; }

        static readonly Dictionary<Kind, Look> Fruit = new Dictionary<Kind, Look>
        {
            { Kind.Watermelon, Of("FF4D6D", 95f) }, { Kind.Orange, Of("FFAE35", 75f) }, { Kind.Apple, Of("FFF3C4", 72f, 0.65f) },
            { Kind.Lemon, Of("FFE84A", 72f) }, { Kind.Lime, Of("A9E84F", 68f) }, { Kind.Kiwi, Of("86D436", 70f, 0.2f) },
            { Kind.Strawberry, Of("FF3350", 70f, 0.7f) }, { Kind.Pear, Of("F1F0A6", 74f) }, { Kind.Peach, Of("FF9445", 70f, 0.25f) },
            { Kind.Pineapple, Of("FFD52E", 84f, 0.35f) }, { Kind.Banana, Of("FFF3B0", 70f) }, { Kind.Golden, Of("FFC93C", 80f, 0.75f) },
            { Kind.Frost, Of("BDF0FF", 75f, 0.85f) }, { Kind.Pomegranate, Of("E8143F", 158f, 0.7f) }, { Kind.Bomb, Of("FF5A3C", 80f) }
        };

        static Look Of(string juice, float radius, float gloss = 0.55f) => new Look { juice = Theme.Hex(juice), radius = radius, gloss = gloss };

        static Look LookOf(Kind k) => Fruit[k];

        class Thing
        {
            public Kind kind;
            public Transform body;
            public Vector3 axis;        // tumble axis
            public Vector2 pos, vel;
            public float spin, angle, radius, sparkTimer;
            public int hits;
            public bool free;          // thrown up during a frenzy: falling away is never a miss
            // golden fruit: whether the blade is still in it, and where and which way it last cut
            public bool cutting;
            public float cutAt;
            public Vector2 cutDir;
            public bool core;          // the cut that split it went through the middle
            public Image shadow, halo; // on the board behind it; the halo is red for a bomb, gold or blue for special fruit
            public bool bomb => kind == Kind.Bomb;
        }

        class Fade
        {
            public Image image;
            public Vector2 vel;
            public float age, life;
            public Color colour;
            public float grow;          // how much bigger it is at the end
        }

        /// <summary>A ray of light shooting out from a point.</summary>
        class Ray
        {
            public Image image;
            public Color colour;
            public float delay, age, length;
        }

        /// <summary>A pre-cut half flying away after a slice.</summary>
        class Half
        {
            public Transform body;
            public Vector2 pos, vel;
            public Vector3 axis;
            public float spin, age;
        }

        readonly List<Thing> things = new List<Thing>();
        readonly List<Half> halves = new List<Half>();
        readonly List<Fade> flashes = new List<Fade>(); // slash marks, rings and glints, over the fruit
        readonly List<Ray> rays = new List<Ray>();
        readonly List<Fade> splats = new List<Fade>();
        readonly List<Image> hearts = new List<Image>();
        RectTransform splatLayer, shadowLayer, rayLayer;
        BladeRibbon blade;
        Sprite[] splashes;
        Sprite raySprite, ringSprite;
        Image tint;
        int misses, swipeCount;
        float untilWave, frost, frenzy, frenzyTick;
        float comboLeft;     // time left to add another fruit to the combo
        float bladeTravel;   // how far the blade has moved, so golden hits depend on the swipe and not the frame rate
        bool hasLast;
        // feedback: the next swipe whoosh, the fuse hiss while a bomb is up, the frenzy drum
        float whooshLeft, hissLeft;
        int frenzyBeat;
        Vector2 lastPointer;
        // the giant fruit: when the next one is due, the one in the air, and how long it still hangs there
        Thing giant;
        float giantAt, giantLeft, giantJolt;
        bool giantDue;
        Text giantCount;
        // Classic: a bomb was cut and is going off; the round ends when this runs out
        float dying;
        Vector2 blastPos;
        bool blasted;
        float luck = 1f; // multiplies the chance of a critical (tests turn it off, or up)

        Camera cam;
        Color trailColour = Color.white;     // the Trail skin's glow
        bool fireTrail;                       // the epic Fire Trail also throws embers
        bool goldTrail;                       // the month's trail is gold and drops glints of its gem colour
        Transform world;
        ModelSet models;
        readonly Dictionary<string, Material> materials = new Dictionary<string, Material>();

        bool Timed => Variant == 1;
        protected override bool World3D => true;
        protected override float TimeLimit => Timed ? 60f : 0f;
        protected override bool AllowContinue => !Timed && Score > 0; // nothing to save at 0, so no ad
        protected override string Hint => "Swipe to slice fruit";

        /// <summary>Frost slows the fruit (not the clock or the blade).</summary>
        float FruitTime => frost > 0f ? 0.45f : 1f;

        protected override void OnCanvas()
        {
            BuildWorld();
            // the board and what stains it are behind the fruit: on a canvas the camera draws first
            var back = Ui.Canvas("BackCanvas", -10);
            back.renderMode = RenderMode.ScreenSpaceCamera;
            back.worldCamera = cam;
            back.planeDistance = 40f;
            Ui.Backdrop(Ui.Fill(back.transform, "Board").gameObject.AddComponent<Image>(), "bg_juice_slash");
            splatLayer = Ui.Node(back.transform, "Splats", Vector2.zero, new Vector2(Ui.W, Ui.H));
            shadowLayer = Ui.Node(back.transform, "Shadows", Vector2.zero, new Vector2(Ui.W, Ui.H));
        }

        protected override void OnStart()
        {
            trailColour = Looks.Trail(SkinColour("Trail"));
            fireTrail = SkinOf("Trail") == "fire_trail";
            goldTrail = SkinOf("Trail") == Looks.Month;
            splashes = new[] { Art.Get("juice_splat_1"), Art.Get("juice_splat_2"), Art.Get("juice_splat_3") };
            raySprite = Art.Get("juice_ray");
            ringSprite = Art.Get("juice_ring");
            rayLayer = Ui.Node(Field, "Rays", Vector2.zero, new Vector2(Ui.W, Ui.H));
            var ribbon = Ui.Node(Field, "Blade", Vector2.zero, new Vector2(Ui.W, Ui.H));
            blade = ribbon.gameObject.AddComponent<BladeRibbon>();
            blade.raycastTarget = false;
            blade.glow = trailColour.Alpha(0.75f);
            blade.core = goldTrail ? Looks.Gold : Color.white;
            giantAt = Rand(20f, 28f);
            tint = Wash();
            if (!Timed)
                for (var i = 0; i < MaxLives; i++)
                    hearts.Add(Kit.Draw(Field, Icon.Heart, new Vector2(-440f + i * 78f, 700f), 72f).GetComponent<Image>());
            untilWave = 0.6f;
        }

        /// <summary>A stroke through a fruit in the air.</summary>
        protected override bool Teach(out Lesson lesson)
        {
            lesson = default;
            if (dying > 0f || things.Exists(t => t.bomb)) return false;
            var fruit = things.Find(t => Mathf.Abs(t.pos.x) < 330f && t.pos.y > -450f && t.pos.y < 620f);
            if (fruit == null) return false;
            var stroke = new Vector2(230f, 90f);
            lesson = new Lesson { move = HandMove.Swipe, from = fruit.pos - stroke, to = fruit.pos + stroke, line = "Swipe to slice", at = new Vector2(0f, -700f) };
            return true;
        }

        protected override void OnTick(float dt)
        {
            TickEffects(dt);
            if (dying > 0f)
            {
                TickBlast(dt);
                return;
            }
            var fdt = dt * FruitTime;
            frost = Mathf.Max(0f, frost - dt);
            // the whole board turns icy blue in a freeze and hot pink in a frenzy (gold over the purple wood goes brown)
            if (frost > 0f) tint.color = Theme.Diamond.Alpha(0.12f + 0.04f * Mathf.Sin(Elapsed * 6f));
            else if (frenzy > 0f) tint.color = FrenzyPink.Alpha(0.15f + 0.05f * Mathf.Sin(Elapsed * 20f));
            else tint.color = tint.color.Alpha(Mathf.Max(0f, tint.color.a - dt));

            if (frenzy > 0f)
            {
                frenzy -= dt;
                DefuseBombs();
                frenzyTick -= dt;
                if (frenzyTick <= 0f)
                {
                    frenzyTick = 0.14f;
                    StormFruit();
                    if (frenzyBeat++ % 2 == 0) Sfx.Play(Cue.Thunk, 0.5f, 0.55f, false); // a drum under the storm
                }
            }

            whooshLeft -= dt;
            foreach (var h in hearts) h.SetScale(Mathf.MoveTowards(h.transform.localScale.x, 1f, dt * 3f));
            // the fuse hisses for as long as a bomb is in the air
            hissLeft -= dt;
            if (hissLeft <= 0f && things.Exists(x => x.bomb))
            {
                Sfx.Play(Cue.Hiss, 0.3f);
                hissLeft = 0.55f;
            }

            if (!giantDue && giant == null && frenzy <= 0f && Elapsed > giantAt) giantDue = true;
            if (giantDue)
            {
                if (things.Count == 0 && frenzy <= 0f) LaunchGiant(); // it has the board to itself
            }
            else if (giant == null) untilWave -= fdt;
            if (untilWave <= 0f)
            {
                SpawnWave();
                untilWave = Mathf.Lerp(1.6f, 0.9f, Mathf.Clamp01(Elapsed / 90f));
            }

            HandleSlicing();
            if (!Playing || dying > 0f) return;
            TickGiant(dt);
            comboLeft -= dt;
            if (comboLeft <= 0f) EndCombo(); // the finger may stay down, the combo does not
            MoveThings(fdt);
        }

        void TickEffects(float dt)
        {
            blade.Tick(dt);
            TickHalves(dt);
            TickFades(flashes, dt);
            TickFades(splats, dt);
            TickRays(dt);
        }

        // ----- spawning -----

        void SpawnWave()
        {
            var maxCount = Mathf.Clamp(1 + (int)(Elapsed / 15f), 1, 4);
            var count = Rand(1, maxCount + 1);
            var bombChance = Elapsed < 8f || frenzy > 0f ? 0f : Mathf.Lerp(0.1f, 0.2f, Mathf.Clamp01((Elapsed - 8f) / 60f));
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
                if (r < 0.01) return Kind.Golden;
                if (r < 0.04) return Kind.Frost;
                if (r < 0.07) return Kind.Banana;
            }
            return (Kind)Rand(0, Plain);
        }

        /// <summary>Frenzy: fruit fly in from both sides, no bombs.</summary>
        void StormFruit()
        {
            var side = Rng.NextDouble() < 0.5 ? -1f : 1f;
            var pos = new Vector2(side * 620f, Rand(-500f, 0f));
            var vel = new Vector2(-side * Rand(700f, 1100f), Rand(900f, 1500f));
            Spawn(pos, vel, (Kind)Rand(0, Plain), true);
        }

        /// <summary>Bombs already in the air when a frenzy starts fizzle out.</summary>
        void DefuseBombs()
        {
            for (var i = things.Count - 1; i >= 0; i--)
            {
                var t = things[i];
                if (!t.bomb) continue;
                things.RemoveAt(i);
                Burst(t.pos, Theme.TextDim, 10, 300f, 26f, 0.5f);
                Clear(t);
            }
        }

        void Spawn(Vector2 pos, Vector2 vel, Kind kind, bool free = false)
        {
            var look = LookOf(kind);
            var t = new Thing { kind = kind, pos = pos, vel = vel, spin = Rand(-120f, 120f), radius = look.radius, free = free || frenzy > 0f };
            // a 3D tumble about a random axis, cosmetic, so Unity's random leaves the round's seed alone
            t.axis = Random.onUnitSphere;
            t.spin = Mathf.Sign(t.spin) * (120f + Mathf.Abs(t.spin) * 1.5f);
            t.body = SpawnModel(kind == Kind.Bomb ? "Bomb" : kind.ToString(), kind);
            t.body.localRotation = Random.rotation;
            t.body.localPosition = World(pos);
            t.shadow = Light(Theme.Hex("0A0518").Alpha(0.6f), t.radius * 2.9f);
            if (t.bomb) t.halo = Light(Theme.Bad, t.radius * 5f);
            else if ((int)kind >= Plain && kind != Kind.Pomegranate) t.halo = Light(kind == Kind.Frost ? Theme.Diamond : Theme.Coin, t.radius * 4f);
            PlaceShadow(t);
            things.Add(t);
        }

        /// <summary>A soft round patch on the board, behind the fruit.</summary>
        Image Light(Color colour, float size)
        {
            var img = Ui.Box(shadowLayer, colour, Vector2.zero, Vector2.one * size, null, false);
            img.sprite = Plates.Glow;
            img.raycastTarget = false;
            return img;
        }

        /// <summary>The shadow falls away from the light; the light behind a bomb or a special fruit throbs, a bomb's fast.</summary>
        void PlaceShadow(Thing t)
        {
            if (t.shadow != null) t.shadow.SetPos(t.pos + new Vector2(0.32f, -0.5f) * t.radius);
            if (t.halo == null) return;
            t.halo.SetPos(t.pos);
            t.halo.color = t.halo.color.Alpha(t.bomb ? 0.65f + 0.3f * Mathf.Sin(Elapsed * 14f) : 0.5f + 0.15f * Mathf.Sin(Elapsed * 5f));
        }

        /// <summary>Takes a fruit or bomb off the screen (not out of the list).</summary>
        void Clear(Thing t)
        {
            Destroy(t.body.gameObject);
            if (t.shadow != null) Destroy(t.shadow.gameObject);
            if (t.halo != null) Destroy(t.halo.gameObject);
        }

        // ----- slicing -----

        void HandleSlicing()
        {
            if (!PointerHeld)
            {
                if (hasLast) EndCombo();
                hasLast = false;
                return;
            }
            if (PointerDown || !hasLast)
            {
                hasLast = true;
                lastPointer = PointerPos;
                blade.Begin(PointerPos);
                swipeCount = 0;
                foreach (var t in things) t.cutting = false; // a new swipe may cut a golden fruit again at once
                bladeTravel += 1000f;
                return;
            }
            var from = lastPointer;
            var to = PointerPos;
            if ((to - from).sqrMagnitude < 16f) return;
            lastPointer = to;
            AddTrail(from, to);
            // the blade whooshes, louder and higher the faster it moves
            var speed = (to - from).magnitude / Mathf.Max(0.001f, Time.deltaTime);
            if (speed > 2500f && whooshLeft <= 0f)
            {
                var k = Mathf.Clamp01((speed - 2500f) / 6000f);
                Sfx.Play(Cue.Whoosh, 0.35f + 0.4f * k, 1.1f + 0.5f * k);
                whooshLeft = 0.18f;
            }
            Cut(from, to);
        }

        /// <summary>Slices everything the blade touches on its way between two points.</summary>
        void Cut(Vector2 from, Vector2 to)
        {
            bladeTravel += (to - from).magnitude;
            for (var i = things.Count - 1; i >= 0; i--)
            {
                var t = things[i];
                var off = SegmentDistance(t.pos, from, to);
                if (off > t.radius + (t.bomb ? 0f : SliceExtra))
                {
                    t.cutting = false;
                    continue;
                }
                if (t.kind == Kind.Golden || t.kind == Kind.Pomegranate)
                {
                    // one hit per pass: the blade has to leave the fruit, or turn back across it
                    var again = !t.cutting || Vector2.Dot(to - from, t.cutDir) < 0f;
                    t.cutting = true;
                    if (!again || (t.hits > 0 && bladeTravel - t.cutAt < Mathf.Min(t.radius, 80f))) continue;
                    t.cutAt = bladeTravel;
                    t.cutDir = to - from;
                    if (t.kind == Kind.Golden) HitGolden(t, to - from, i);
                    else HitGiant(t, to - from);
                    continue;
                }
                if (t.bomb && frenzy > 0f) continue; // about to fizzle
                things.RemoveAt(i);
                if (t.bomb)
                {
                    HitBomb(t);
                    if (!Playing || dying > 0f) return;
                    continue;
                }
                t.core = off < t.radius * 0.35f;
                SliceFruit(t, to - from);
            }
        }

        /// <summary>The swipe or its combo time ended: 3 or more fruit in it is a combo.</summary>
        void EndCombo()
        {
            if (swipeCount < 3)
            {
                swipeCount = 0;
                return;
            }
            Score += swipeCount;
            var over = new Vector2(Mathf.Clamp(lastPointer.x, -150f, 150f), Mathf.Clamp(lastPointer.y + 120f, -500f, 600f));
            Burst(over, Theme.Coin, 8 + swipeCount, 640f, 18f, 0.5f);
            Stars(over, 4 + Mathf.Min(swipeCount, 8));
            Say(swipeCount + " Fruit Combo +" + swipeCount, over, Theme.Coin, 60 + 4 * Mathf.Min(swipeCount, 8));
            HitStop(0.05f); // 3 frames
            Haptics.Medium();
            Sfx.Play(Cue.Jingle, 0.8f);
            swipeCount = 0;
        }

        void SliceFruit(Thing t, Vector2 dir)
        {
            swipeCount++;
            if (swipeCount == 1) Learned();
            comboLeft = ComboGap;
            Score += 1;
            Sfx.Play(Cue.Slice, 0.8f);
            Sfx.Play(Cue.Splat, 0.55f, 1.1f); // wet
            Sfx.Rise(swipeCount - 1, 620f, 0.05f, 0.18f);
            Haptics.Light();
            var look = LookOf(t.kind);
            var critical = !t.free && (int)t.kind < Plain && Rng.NextDouble() < luck * (t.core ? CoreCritical : EdgeCritical);
            SplitHalves(t, dir, critical ? 1.7f : 1f);
            SlashMark(t.pos, dir, t.radius * 3.4f, critical ? CriticalBlue : Color.white);
            Splat(t.pos, look.juice, t.radius * (critical ? 1.4f : 1f));
            Burst(t.pos, look.juice, 12, 640f, 20f, 0.5f, 1600f);
            if (critical) Critical(t.pos);
            else if (swipeCount < 3) Pop("+1", t.pos, Theme.Text);

            if (t.kind == Kind.Frost)
            {
                frost = FrostSeconds;
                Say("Freeze!", t.pos + new Vector2(0f, 90f), Theme.Diamond, 72);
                // an icy shimmer
                Sfx.Play(Cue.Glass, 0.8f, 1.4f);
                Sfx.Play(Cue.Whoosh, 0.5f, 0.6f);
                Flash(Theme.Diamond, 0.3f);
                Haptics.Medium();
            }
            else if (t.kind == Kind.Banana)
            {
                frenzy = FrenzySeconds;
                frenzyTick = 0f;
                Say("Frenzy!", t.pos + new Vector2(0f, 90f), Theme.Coin, 80);
                Flash(Theme.Coin, 0.25f);
                Sfx.Play(Cue.PowerUp, 0.85f);
                Haptics.Medium();
                frenzyBeat = 0;
            }
            Clear(t);
        }

        /// <summary>A critical hit: +10, a blue flash of sparks and a bright metal ring.</summary>
        void Critical(Vector2 at)
        {
            Score += CriticalPoints;
            Say("CRITICAL +" + CriticalPoints, new Vector2(Mathf.Clamp(at.x, -230f, 230f), Mathf.Clamp(at.y + 130f, -500f, 600f)), CriticalBlue, 88);
            Ring(at, CriticalBlue, 160f, 2.4f, 0.4f);
            Shine(at, CriticalBlue, 420f, 0.35f);
            Burst(at, CriticalBlue, 16, 900f, 18f, 0.6f);
            Burst(at, Color.white, 8, 560f, 12f, 0.45f);
            RayBurst(at, CriticalBlue.Alpha(0.5f), 7, 420f, 90f, 0f);
            Flash(CriticalBlue, 0.16f);
            HitStop(0.07f);
            Haptics.Strong();
            Sfx.Play(Cue.Clang, 0.7f, 1.7f);
            Sfx.Play(Cue.Glass, 0.7f, 1.6f);
        }

        // ----- the giant fruit -----

        void LaunchGiant()
        {
            giantDue = false;
            var apex = GiantSpot.y + 60f;
            var from = new Vector2(Rand(-120f, 120f), LaunchY - 120f);
            var vy = Mathf.Sqrt(2f * GiantGravity * (apex - from.y));
            Spawn(from, new Vector2((GiantSpot.x - from.x) / (vy / GiantGravity), vy), Kind.Pomegranate);
            giant = things[things.Count - 1];
            giant.spin = 70f;
            giantLeft = GiantSeconds;
            giantJolt = 0f;
            Say("GIANT FRUIT!", new Vector2(0f, 540f), Theme.Coin, 100, 1.1f, true);
            Sfx.Play(Cue.Rumble, 0.7f, 1.2f);
            Sfx.Play(Cue.PowerUp, 0.6f, 0.8f);
            Haptics.Medium();
        }

        /// <summary>From its first cut the giant hangs in the air until its time is up.</summary>
        void TickGiant(float dt)
        {
            if (giant == null) return;
            giantJolt = Mathf.Max(0f, giantJolt - dt * 5f);
            if (giantCount != null) giantCount.SetScale(1f + 0.45f * giantJolt);
            if (giant.hits == 0) return;
            giantLeft -= dt;
            if (giantLeft <= 0f) BurstGiant();
        }

        void HitGiant(Thing t, Vector2 dir)
        {
            t.hits++;
            Score += 1;
            giantJolt = 1f;
            var k = t.hits / (float)GiantHits;
            if (giantCount == null)
            {
                giantCount = Ui.Label(Field, "", 110, Theme.Text, GiantSpot + new Vector2(0f, 330f), new Vector2(700f, 170f), bold: true);
                giantCount.raycastTarget = false;
            }
            giantCount.text = t.hits == 1 ? "1 HIT" : t.hits + " HITS";
            giantCount.color = k < 0.4f ? Color.Lerp(Theme.Text, Theme.Coin, k / 0.4f) : Color.Lerp(Theme.Coin, Theme.Flame, (k - 0.4f) / 0.6f);
            var d = dir.normalized;
            var side = new Vector2(-d.y, d.x) * Random.Range(-60f, 60f);
            var juice = LookOf(t.kind).juice;
            SlashMark(t.pos + side, dir, 520f, Color.white);
            Burst(t.pos + side, juice, 8, 820f, 24f, 0.55f, 1500f);
            Splat(t.pos + Random.insideUnitCircle * 260f, juice, 60f + 50f * k);
            t.vel = d * 420f; // knocked along the cut; it swings back
            t.spin = Mathf.Min(420f, 90f + 14f * t.hits) * (t.hits % 2 == 0 ? 1f : -1f);
            Shake(6f + 8f * k, 0.12f);
            Haptics.Light();
            Sfx.Play(Cue.Slice, 0.7f, 0.9f + 0.4f * k);
            Sfx.Play(Cue.Splat, 0.5f, 0.9f + 0.5f * k);
            Sfx.Rise(t.hits, 420f, 0.05f, 0.2f);
            if (t.hits >= GiantHits) BurstGiant();
        }

        void BurstGiant()
        {
            var t = giant;
            var juice = LookOf(t.kind).juice;
            things.Remove(t);
            Score += BurstPoints;
            SplitHalves(t, t.cutDir, 2.2f);
            // juice all over the board, thrown outwards from the middle
            Splat(t.pos, juice, 300f);
            for (var i = 0; i < 14; i++)
            {
                var a = (i + Random.value * 0.7f) / 14f * Mathf.PI * 2f;
                Splat(t.pos + new Vector2(Mathf.Cos(a), Mathf.Sin(a) * 1.35f) * Random.Range(230f, 520f), juice, Random.Range(55f, 120f));
            }
            RayBurst(t.pos, juice.Alpha(0.75f), 14, 1300f, 190f, 0.1f);
            Ring(t.pos, Color.white, 300f, 3.2f, 0.5f);
            Shine(t.pos, Theme.Hex("FFD0D8"), 900f, 0.25f);
            Burst(t.pos, juice, 34, 1500f, 34f, 0.9f, 1300f);
            Burst(t.pos, Theme.Hex("FF8AA0"), 18, 1100f, 20f, 0.8f, 1300f);
            Flash(juice, 0.35f);
            Shake(26f, 0.4f);
            HitStop(0.1f);
            Haptics.Strong();
            Sfx.Play(Cue.Boom, 0.6f, 1.4f);
            Sfx.Play(Cue.Splat, 1f, 0.7f);
            Sfx.Play(Cue.Jingle, 0.85f);
            Say(t.hits + (t.hits == 1 ? " HIT" : " HITS") + "! +" + (t.hits + BurstPoints), GiantSpot + new Vector2(0f, 330f), Theme.Coin, 116, 1.3f, true);
            EndGiant();
            Clear(t);
        }

        /// <summary>The giant is gone, burst or fallen away: ordinary fruit again.</summary>
        void EndGiant()
        {
            giant = null;
            giantAt = Elapsed + Rand(32f, 40f);
            untilWave = Mathf.Max(untilWave, 0.7f);
            if (giantCount != null) Destroy(giantCount.gameObject);
            giantCount = null;
        }

        /// <summary>Golden fruit takes many slices: each one knocks it back up and pays, the last bursts it.</summary>
        void HitGolden(Thing t, Vector2 dir, int index)
        {
            t.hits++;
            swipeCount++;
            comboLeft = ComboGap;
            var last = t.hits >= GoldenHits;
            var points = last ? 10 : 2;
            Score += points;
            Pop("+" + points, t.pos + new Vector2(0f, 80f), Theme.Coin, last ? 80 : 56);
            Burst(t.pos, Theme.Coin, 6, 400f, 14f, 0.3f);
            Sfx.Rise(t.hits, 700f, 0.05f, 0.24f);
            Sfx.Coin();
            Haptics.Light();
            if (!last)
            {
                t.vel = new Vector2(t.vel.x * 0.3f + dir.normalized.x * 120f, Mathf.Max(t.vel.y, 700f));
                t.body.localScale = Vector3.one * 1.15f;
                return;
            }
            things.RemoveAt(index);
            SplitHalves(t, dir, 1.4f);
            Splat(t.pos, Theme.Coin, t.radius * 1.4f);
            RayBurst(t.pos, Theme.Coin.Alpha(0.6f), 9, 560f, 110f, 0f);
            Ring(t.pos, Theme.Coin, 180f, 2.4f, 0.4f);
            Burst(t.pos, Theme.Coin, 20, 800f, 22f, 0.7f, 1200f);
            Flash(Theme.Coin, 0.3f);
            HitStop(0.06f);
            Sfx.Play(Cue.Jingle, 0.85f);
            Haptics.Medium();
            Clear(t);
        }

        /// <summary>
        /// The fruit splits along the swipe: its two pre-cut halves take its place, turned so the cut runs
        /// along the swipe and tipped so both juicy faces show, then fly apart and tumble under gravity.
        /// </summary>
        void SplitHalves(Thing t, Vector2 dir, float force)
        {
            var d = dir.sqrMagnitude > 0.01f ? dir.normalized : Vector2.right;
            var swipe = new Vector3(d.x, d.y, 0f);
            // the halves separate along the model's x axis: point it across the swipe, with y along it
            var cut = Quaternion.LookRotation(Vector3.forward, swipe);
            var name = t.kind.ToString();
            for (var s = -1; s <= 1; s += 2)
            {
                var half = SpawnModel(name + (s < 0 ? "_HalfA" : "_HalfB"), t.kind);
                // half A's cut face looks along +x, half B's along -x: opposite tips turn both towards the camera
                half.localRotation = cut * Quaternion.AngleAxis(s < 0 ? 40f : -40f, Vector3.up);
                half.localPosition = World(t.pos);
                half.localScale = t.body.localScale;
                var away = half.localRotation * (s < 0 ? Vector3.left : Vector3.right);
                halves.Add(new Half
                {
                    body = half, pos = t.pos,
                    vel = t.vel * 0.25f + new Vector2(away.x, away.y).normalized * (420f * force) + Vector2.up * 160f,
                    axis = swipe, spin = -s * Random.Range(45f, 105f) // on round to face the camera: the flesh shows until it is gone
                });
            }
        }

        void TickHalves(float dt)
        {
            for (var i = halves.Count - 1; i >= 0; i--)
            {
                var h = halves[i];
                h.age += dt;
                if (h.age >= HalfLife || h.pos.y < LaunchY - 200f)
                {
                    Destroy(h.body.gameObject);
                    halves.RemoveAt(i);
                    continue;
                }
                h.vel.y -= Gravity * dt;
                h.pos += h.vel * dt;
                h.body.localPosition = World(h.pos);
                h.body.localRotation = Quaternion.AngleAxis(h.spin * dt, h.axis) * h.body.localRotation;
                var k = h.age / HalfLife;
                if (k > 0.75f) h.body.localScale = Vector3.one * Mathf.Lerp(1f, 0.2f, (k - 0.75f) / 0.25f);
            }
        }

        // ----- the 3D scene -----

        static Vector3 World(Vector2 field) => new Vector3(field.x / PxPerUnit, field.y / PxPerUnit, 0f);

        void BuildWorld()
        {
            cam = Camera.main;
            if (cam == null) cam = new GameObject("Main Camera") { tag = "MainCamera" }.AddComponent<Camera>();
            cam.orthographic = true;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 100f;
            cam.transform.rotation = Quaternion.identity;

            world = new GameObject("Fruit3D").transform;
            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.intensity = 1.3f;
            sun.transform.rotation = Quaternion.Euler(35f, -25f, 0f);
            sun.transform.SetParent(world, true);
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.55f, 0.52f, 0.6f);

            models = ModelSet.Load("JuiceSlash");
            if (models == null) Debug.LogError("Juice Slash: no model set. Run Tapzy > Setup Project.");
            FrameCamera();
        }

        /// <summary>Lines the orthographic camera up with the Field, so a fruit at Field (x, y) sits at world (x, y) / 100.</summary>
        void FrameCamera()
        {
            if (cam == null) return;
            var top = FieldToScreen(new Vector2(0f, Ui.H * 0.5f));
            var bottom = FieldToScreen(new Vector2(0f, -Ui.H * 0.5f));
            var pixelsPerUnit = Mathf.Max(1f, top.y - bottom.y) / (Ui.H / PxPerUnit);
            cam.orthographicSize = Screen.height * 0.5f / pixelsPerUnit;
            var centre = FieldToScreen(Vector2.zero);
            var offset = (new Vector2(Screen.width, Screen.height) * 0.5f - centre) / pixelsPerUnit;
            cam.transform.position = new Vector3(offset.x, offset.y, -20f); // follows the Field, shake included
        }

        void LateUpdate()
        {
            FrameCamera();
            if (Playing || blade == null) return;
            // the round is over or paused: light still on the screen goes out instead of hanging behind the menu
            blade.Tick(Time.deltaTime);
            TickFades(flashes, Time.deltaTime);
            TickRays(Time.deltaTime);
        }

        Transform SpawnModel(string mesh, Kind kind)
        {
            if (models == null) return new GameObject(mesh).transform;
            var slots = models.Slots(mesh);
            var mats = new Material[Mathf.Max(1, slots.Length)];
            for (var i = 0; i < mats.Length; i++) mats[i] = MaterialFor(i < slots.Length ? slots[i] : "", kind);
            var go = models.Spawn(mesh, mats, world);
            go.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
            return go.transform;
        }

        /// <summary>One material per Blender slot name: skin and flesh take the fruit's painted textures.</summary>
        Material MaterialFor(string slot, Kind kind)
        {
            var key = kind + "/" + slot;
            if (materials.TryGetValue(key, out var m)) return m;
            var id = kind.ToString().ToLowerInvariant();
            if (slot.Contains("Skin"))
                m = kind == Kind.Golden ? models.Material(models.Texture("juice_golden_skin"), 0.8f, 0.2f)
                    : models.Material(models.Texture("juice_" + id + "_skin"), LookOf(kind).gloss);
            else if (slot.Contains("Flesh")) m = models.Material(models.Texture("juice_" + id + "_flesh"), 0.65f);
            else if (slot.Contains("Leaf")) m = models.Material(null, 0.4f, 0f, Theme.Hex("43A047"));
            else if (slot.Contains("Fuse")) m = models.Material(null, 0.2f, 0f, Theme.Hex("C8A26B"));
            else if (slot.Contains("Metal")) m = models.Material(null, 0.7f, 0.9f, Theme.Hex("8C8C99"));
            else if (slot.Contains("Spark")) m = models.Material(null, 0.5f, 0f, Theme.Hex("FFE066"));
            else if (slot.Contains("Bomb")) m = models.Material(models.Texture("juice_bomb"), 0.7f, 0.3f);
            else m = models.Material(null, 0.3f, 0f, Theme.Hex(kind == Kind.Banana ? "4A3018" : "5D3A1A")); // stems and stalks
            materials[key] = m;
            return m;
        }

        /// <summary>Juice in the fruit's colour on the board: it runs down a little and fades over 3 seconds.</summary>
        void Splat(Vector2 at, Color colour, float size)
        {
            var img = Ui.Box(splatLayer, colour.Alpha(0.8f), at + Random.insideUnitCircle * size * 0.25f, Vector2.one * size * Random.Range(3.4f, 4.4f), null, false);
            img.sprite = splashes[Random.Range(0, splashes.Length)];
            img.raycastTarget = false;
            img.SetRot(Random.Range(0f, 360f));
            splats.Add(new Fade { image = img, life = SplatLife * Random.Range(0.85f, 1.15f), colour = img.color, vel = new Vector2(0f, -9f) });
        }

        /// <summary>The bright line a cut leaves for an instant.</summary>
        void SlashMark(Vector2 at, Vector2 dir, float length, Color colour)
        {
            var mark = Ui.Box(Field, colour, at, new Vector2(length, 34f), null, false);
            mark.sprite = Plates.Glow;
            mark.raycastTarget = false;
            mark.SetRot(Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg);
            flashes.Add(new Fade { image = mark, life = 0.16f, colour = colour });
        }

        /// <summary>Stars popping out round a combo's words.</summary>
        void Stars(Vector2 at, int count)
        {
            for (var i = 0; i < count; i++)
            {
                var a = (i + Random.Range(-0.3f, 0.3f)) / count * Mathf.PI * 2f;
                var way = new Vector2(Mathf.Cos(a) * 1.5f, Mathf.Sin(a));
                var star = Kit.Draw(Field, Icon.Star, at + way * 110f, Random.Range(34f, 62f)).GetComponent<Image>();
                star.raycastTarget = false;
                flashes.Add(new Fade { image = star, life = Random.Range(0.45f, 0.75f), colour = Color.white, vel = way * 260f, grow = -0.5f });
            }
        }

        /// <summary>A shock wave: a thin bright ring that races outwards.</summary>
        void Ring(Vector2 at, Color colour, float size, float grow, float life)
        {
            var ring = Ui.Box(Field, colour, at, Vector2.one * size, null, false);
            ring.sprite = ringSprite;
            ring.raycastTarget = false;
            flashes.Add(new Fade { image = ring, life = life, colour = colour, grow = grow });
        }

        void Shine(Vector2 at, Color colour, float size, float life)
        {
            var shine = Ui.Box(Field, colour, at, Vector2.one * size, null, false);
            shine.sprite = Plates.Glow;
            shine.raycastTarget = false;
            flashes.Add(new Fade { image = shine, life = life, colour = colour, grow = 0.4f });
        }

        /// <summary>Thick rays of light shooting out from a point, one just after the other when <paramref name="spread"/> is set.</summary>
        void RayBurst(Vector2 at, Color colour, int count, float length, float width, float spread)
        {
            var turn = Random.Range(0f, 360f);
            for (var i = 0; i < count; i++)
            {
                var ray = Ui.Box(rayLayer, Color.clear, at, new Vector2(width * Random.Range(0.6f, 1.25f), length), null, false);
                ray.sprite = raySprite;
                ray.raycastTarget = false;
                ray.rectTransform.pivot = new Vector2(0.5f, 0f);
                ray.rectTransform.anchoredPosition = at;
                ray.SetRot(turn + (i * 5 % count + Random.Range(-0.3f, 0.3f)) * 360f / count);
                rays.Add(new Ray { image = ray, colour = colour, delay = spread * i / count, length = Random.Range(0.75f, 1.1f) });
            }
        }

        void TickRays(float dt)
        {
            const float life = 0.55f;
            for (var i = rays.Count - 1; i >= 0; i--)
            {
                var r = rays[i];
                if ((r.delay -= dt) > 0f) continue;
                r.age += dt;
                if (r.age >= life)
                {
                    Destroy(r.image.gameObject);
                    rays.RemoveAt(i);
                    continue;
                }
                var k = r.age / life;
                var reach = 1f - Mathf.Pow(1f - Mathf.Min(1f, k * 1.6f), 3f);
                r.image.transform.localScale = new Vector3(0.5f + 0.7f * k, r.length * reach, 1f);
                r.image.color = r.colour.Alpha(r.colour.a * Mathf.Clamp01((1f - k) / 0.45f));
            }
        }

        // ----- bombs -----

        /// <summary>
        /// A bomb was cut. Classic: everything freezes, white rays shoot out of it, then it goes off and the round is over.
        /// Timed: it goes off at once and costs time.
        /// </summary>
        void HitBomb(Thing t)
        {
            swipeCount = 0;
            blastPos = t.pos;
            RayBurst(t.pos, Color.white, 14, 2100f, 330f, Timed ? 0.05f : BlastAt * 0.9f);
            Haptics.Strong();
            Clear(t);
            if (Timed)
            {
                Blast();
                TimeLeft = Mathf.Max(0.01f, TimeLeft - BombPenalty);
                Say("-10s", t.pos, Theme.Bad, 96, must: true);
                return;
            }
            dying = BlastSeconds;
            blasted = false;
            hasLast = false;
            HitStop(0.12f);
            Shine(t.pos, Color.white, 700f, BlastAt);
            Shake(10f, BlastAt);
            Sfx.Play(Cue.Clang, 0.8f, 0.45f); // a gong
            Sfx.Play(Cue.Hiss, 0.7f, 1.3f);
        }

        void TickBlast(float dt)
        {
            dying -= dt;
            if (!blasted && dying <= BlastSeconds - BlastAt)
            {
                blasted = true;
                Blast();
                Say("BOOM!", new Vector2(Mathf.Clamp(blastPos.x, -300f, 300f), Mathf.Clamp(blastPos.y, -500f, 500f)), Theme.Flame, 130, must: true);
                misses = MaxLives;
                RefreshHearts();
            }
            if (blasted) MoveThings(dt);
            if (dying <= 0f) EndRound();
        }

        /// <summary>The bomb goes off: fire, smoke, a burnt mark on the board, and everything near it is blown away.</summary>
        void Blast()
        {
            Flash(Theme.Hex("FFF1D6"), Timed ? 0.4f : 0.6f);
            Shake(34f, 0.5f);
            Haptics.Strong();
            Sfx.Play(Cue.Boom, 1f);
            Sfx.Play(Cue.Rumble, 0.6f, 1.3f);
            // the fireball, hottest in the middle, with two shock waves racing off it
            Burst(blastPos, Theme.Hex("4A4358"), 16, 520f, 90f, 0.9f, -200f); // smoke rises
            Shine(blastPos, Theme.Hex("FF4B1F"), 1200f, 0.7f);
            Shine(blastPos, Theme.Flame, 850f, 0.6f);
            Shine(blastPos, Theme.Hex("FFE27A"), 560f, 0.5f);
            Ring(blastPos, Color.white, 300f, 6f, 0.5f);
            Ring(blastPos, Theme.Coin, 220f, 4f, 0.65f);
            Burst(blastPos, Theme.Flame, 26, 1300f, 34f, 0.7f, 600f);
            Burst(blastPos, Theme.Coin, 18, 1000f, 20f, 0.6f, 600f);
            Splat(blastPos, Theme.Hex("0E0918"), 150f);
            foreach (var t in things)
            {
                var away = t.pos - blastPos;
                var near = Mathf.Clamp01(1.3f - away.magnitude / 900f);
                t.vel += (away.sqrMagnitude > 1f ? away.normalized : Vector2.up) * (1500f * near);
                t.spin *= 1f + 2f * near;
            }
        }

        /// <summary>The blade trail: thicker on faster swipes; some trails throw embers or glints.</summary>
        void AddTrail(Vector2 from, Vector2 to)
        {
            var speed = (to - from).magnitude / Mathf.Max(Time.deltaTime, 0.001f);
            blade.Add(to, Mathf.Clamp(speed / 170f, 12f, 40f));
            if (fireTrail && Random.value < 0.6f) Burst(to, Random.value < 0.5f ? Theme.Flame : Theme.Coin, 2, 160f, 14f, 0.3f, -400f); // embers rise
            if (goldTrail && Random.value < 0.6f) Burst(to, Random.value < 0.5f ? trailColour : Looks.Gold, 2, 160f, 14f, 0.35f, 500f); // glints fall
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
                if (t == giant && t.hits > 0)
                {
                    // hangs in the air: each cut knocks it aside and it swings back to its spot
                    t.vel += ((GiantSpot - t.pos) * 90f - t.vel * 9f) * dt;
                    t.body.localScale = Vector3.one * (1f + 0.22f * t.hits / GiantHits + 0.09f * giantJolt);
                }
                else t.vel.y -= (t == giant ? GiantGravity : Gravity) * dt;
                t.pos += t.vel * dt;
                t.angle += t.spin * dt;
                t.body.localPosition = World(t.pos);
                t.body.localRotation = Quaternion.AngleAxis(t.spin * dt, t.axis) * t.body.localRotation;
                PlaceShadow(t);
                if (t != giant && t.body.localScale.x > 1f) t.body.localScale = Vector3.one * Mathf.MoveTowards(t.body.localScale.x, 1f, dt * 2f);
                if (t.bomb)
                {
                    // fuse sparkles
                    t.sparkTimer -= dt;
                    if (t.sparkTimer <= 0f)
                    {
                        t.sparkTimer = 0.07f;
                        // from the tip of the fuse, wherever the tumble has turned it
                        var tip = t.body.TransformPoint(new Vector3(0f, 1.27f, 0f)) * PxPerUnit;
                        Burst(new Vector2(tip.x, tip.y), Theme.Coin, 2, 160f, 10f, 0.25f);
                    }
                }
                if (t.vel.y >= 0f || t.pos.y > LaunchY - 60f) continue;

                things.RemoveAt(i);
                Clear(t);
                if (t == giant) EndGiant();
                // bombs, specials and storm fruit falling away are never misses, and Timed mode has none
                if ((int)t.kind >= Plain || t.free || Timed || frenzy > 0f || dying > 0f) continue;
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
                var k = f.age / f.life;
                if (f.vel != Vector2.zero) f.image.SetPos(f.image.GetPos() + f.vel * dt);
                if (f.grow != 0f) f.image.SetScale(1f + f.grow * (1f - (1f - k) * (1f - k)));
                f.image.color = f.colour.Alpha(f.colour.a * (1f - k * k));
            }
        }

        // ----- lives -----

        void Miss()
        {
            if (misses >= MaxLives) return;
            misses++;
            Sfx.Play(Cue.Thunk, 0.6f, 0.6f); // the fruit thuds out of sight
            Sfx.Play(Cue.Error, 0.5f, 0.9f);
            Haptics.Medium();
            // the lost heart cracks: it bursts and jolts
            if (hearts.Count > 0)
            {
                var heart = hearts[Mathf.Clamp(MaxLives - misses, 0, hearts.Count - 1)];
                Burst(heart.GetPos(), Theme.Bad, 10, 360f, 14f, 0.45f, 900f);
                heart.SetScale(1.6f);
            }
            Flash(Theme.Bad, 0.15f);
            RefreshHearts();
            if (misses < MaxLives) return;
            EndCombo(); // a combo still running is paid before the round closes
            EndRound();
        }

        protected override void OnTimeUp()
        {
            EndCombo();
            if (giant != null && giant.hits > 0) BurstGiant(); // what was earned is not lost to the clock
            base.OnTimeUp();
        }

        void RefreshHearts()
        {
            for (var i = 0; i < hearts.Count; i++)
                hearts[i].color = i < MaxLives - misses ? Color.white : Theme.Dark.Alpha(0.75f);
        }

        protected override void OnContinue()
        {
            foreach (var t in things) Clear(t);
            things.Clear();
            if (giant != null) EndGiant();
            giantDue = false;
            dying = 0f;
            misses = MaxLives - 1;
            RefreshHearts();
            hasLast = false;
            untilWave = 1.2f;
        }
    }
}
