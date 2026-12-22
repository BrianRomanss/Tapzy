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
    /// fruit. Special fruit: golden (slice it again and again for a bonus), frost (slows everything for
    /// 3 s), frenzy banana (a fruit storm for 4 s: no bombs, and none of its fruit can be missed).
    ///
    /// The fruit are the Blender models (Tools/Blender/fruit.py) on a fixed 2D play plane, seen by an
    /// orthographic camera lined up with the Field (1 unit = 100 px). A slice swaps the whole fruit for
    /// its two pre-cut halves, turned so the cut runs along the swipe, and throws them apart (GDD).
    ///
    /// Score: 1 per fruit, the combo bonus, 2 per golden hit and 10 for its last.
    /// </summary>
    [MiniGame("juice_slash", "Juice Slash", Kind = "Arcade", Colour = "FF7A2F", Order = 4, DiamondLimit = 3, Target1 = 250, Target2 = 500,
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
        const float TrailLife = 0.18f;
        const float SplatLife = 2f;
        const int GoldenHits = 8;
        const float FrostSeconds = 3f, FrenzySeconds = 4f, BombPenalty = 10f;
        const float ComboGap = 0.3f;    // seconds between two fruit of the same combo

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
        readonly List<Fade> trails = new List<Fade>();
        readonly List<Fade> splats = new List<Fade>();
        readonly List<Image> hearts = new List<Image>();
        RectTransform splatLayer;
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

        Camera cam;
        Color trailColour = Theme.Diamond;   // the Trail skin's glow
        bool fireTrail;                       // the epic Fire Trail also throws embers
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

        protected override void OnStart()
        {
            trailColour = SkinColour("Trail") ?? Theme.Diamond;
            fireTrail = SkinOf("Trail") == "fire_trail";
            BuildWorld();
            // juice splats stain the background, behind the fruit: on a canvas the camera draws first
            var back = Ui.Canvas("BackCanvas", -10);
            back.renderMode = RenderMode.ScreenSpaceCamera;
            back.worldCamera = cam;
            back.planeDistance = 40f;
            splatLayer = Ui.Node(back.transform, "Splats", Vector2.zero, new Vector2(Ui.W, Ui.H));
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

            untilWave -= fdt;
            if (untilWave <= 0f)
            {
                SpawnWave();
                untilWave = Mathf.Lerp(1.6f, 0.9f, Mathf.Clamp01(Elapsed / 90f));
            }

            HandleSlicing();
            if (!Playing) return;
            comboLeft -= dt;
            if (comboLeft <= 0f) EndCombo(); // the finger may stay down, the combo does not
            MoveThings(fdt);
            TickHalves(dt);
            TickFades(trails, dt);
            TickFades(splats, dt);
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
            Spawn(pos, vel, (Kind)Rand(0, 3), true);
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
                Destroy(t.body.gameObject);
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
            things.Add(t);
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
                if (SegmentDistance(t.pos, from, to) > t.radius + (t.bomb ? 0f : SliceExtra))
                {
                    t.cutting = false;
                    continue;
                }
                if (t.kind == Kind.Golden)
                {
                    // one hit per pass: the blade has to leave the fruit, or turn back across it
                    var again = !t.cutting || Vector2.Dot(to - from, t.cutDir) < 0f;
                    t.cutting = true;
                    if (!again || (t.hits > 0 && bladeTravel - t.cutAt < t.radius)) continue;
                    t.cutAt = bladeTravel;
                    t.cutDir = to - from;
                    HitGolden(t, to - from, i);
                    continue;
                }
                if (t.bomb && frenzy > 0f) continue; // about to fizzle
                things.RemoveAt(i);
                if (t.bomb)
                {
                    HitBomb(t);
                    if (!Playing) return;
                }
                else SliceFruit(t, to - from);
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
            Pop(swipeCount + " Fruit Combo +" + swipeCount, new Vector2(Mathf.Clamp(lastPointer.x, -250f, 250f), Mathf.Clamp(lastPointer.y + 120f, -500f, 600f)), Theme.Coin, 64);
            ShowCombo(swipeCount, "Combo x");
            HitStop(0.05f); // 3 frames
            Haptics.Medium();
            Sfx.Play(Cue.Jingle, 0.8f);
            swipeCount = 0;
        }

        void SliceFruit(Thing t, Vector2 dir)
        {
            swipeCount++;
            comboLeft = ComboGap;
            Score += 1;
            Sfx.Play(Cue.Slice, 0.8f);
            Sfx.Play(Cue.Splat, 0.55f, 1.1f); // wet
            Sfx.Rise(swipeCount - 1, 620f, 0.05f, 0.18f);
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
                Pop("Frenzy!", t.pos + new Vector2(0f, 90f), Theme.Coin, 80);
                Flash(Theme.Coin, 0.25f);
                Sfx.Play(Cue.PowerUp, 0.85f);
                Haptics.Medium();
                frenzyBeat = 0;
            }
            Destroy(t.body.gameObject);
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
            SplitHalves(t, dir, LookOf(t.kind));
            Splat(t.pos, Theme.Coin, t.radius * 1.4f);
            Burst(t.pos, Theme.Coin, 20, 800f, 22f, 0.7f, 1200f);
            Flash(Theme.Coin, 0.3f);
            HitStop(0.06f);
            Sfx.Play(Cue.Jingle, 0.85f);
            Haptics.Medium();
            Destroy(t.body.gameObject);
        }

        /// <summary>
        /// The fruit splits along the swipe: its two pre-cut halves take its place, turned so the cut runs
        /// along the swipe and tipped so both juicy faces show, then fly apart and tumble under gravity.
        /// </summary>
        void SplitHalves(Thing t, Vector2 dir, Look look)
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
                    vel = t.vel * 0.25f + new Vector2(away.x, away.y).normalized * 420f + Vector2.up * 160f,
                    axis = swipe, spin = s * Random.Range(160f, 300f)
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

        void LateUpdate() => FrameCamera();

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
                m = kind == Kind.Golden ? models.Material(models.Texture("juice_golden_skin"), 0.8f, 0.75f)
                    : models.Material(models.Texture("juice_" + id + "_skin"), kind == Kind.Frost ? 0.85f : 0.55f);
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
            Sfx.Play(Cue.Boom, 1f);
            Sfx.Play(Cue.Rumble, 0.6f, 1.3f);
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
            var glow = Box((from + to) * 0.5f, new Vector2(d.magnitude + width, width * 2.2f), trailColour.Alpha(0.35f), false);
            glow.SetRot(angle);
            glow.raycastTarget = false;
            trails.Add(new Fade { image = glow, life = TrailLife, colour = trailColour.Alpha(0.35f) });
            if (fireTrail && Random.value < 0.6f) Burst(to, Random.value < 0.5f ? Theme.Flame : Theme.Coin, 2, 160f, 14f, 0.3f, -400f); // embers rise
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
                t.body.localPosition = World(t.pos);
                t.body.localRotation = Quaternion.AngleAxis(t.spin * dt, t.axis) * t.body.localRotation;
                if (t.body.localScale.x > 1f) t.body.localScale = Vector3.one * Mathf.MoveTowards(t.body.localScale.x, 1f, dt * 2f);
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
                Destroy(t.body.gameObject);
                // bombs, specials and storm fruit falling away are never misses, and Timed mode has none
                if (t.bomb || t.free || Timed || t.kind == Kind.Golden || t.kind == Kind.Frost || t.kind == Kind.Banana || frenzy > 0f) continue;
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
            base.OnTimeUp();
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
