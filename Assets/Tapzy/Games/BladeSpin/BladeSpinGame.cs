using System.Collections.Generic;
using Tapzy.GameKit;
using Tapzy.UI;
using UnityEngine;
using UnityEngine.UI;

namespace Tapzy.Games.BladeSpin
{
    /// <summary>
    /// Blade Spin: a log spins in the centre; tap to throw a blade into it. Hitting a blade already
    /// stuck ends the run. Each stage needs a set number of blades. Every 5th stage is a boss log with
    /// a name, a red tint and an irregular, reversing spin; each boss beaten pays a diamond, up to 2 a run.
    /// Apples on the log split for bonus points.
    ///
    /// Score: 1 per blade, 3 per apple, 5 per stage, 20 per boss log.
    /// </summary>
    [MiniGame("blade_spin", "Blade Spin", Kind = "Arcade", Colour = "8B5A2B", Order = 3, DiamondLimit = 4,
        MaxScorePerSecond = 10f, ScoreBase = 60f, MinDuration = 2f, MissionScore = 30)]
    public class BladeSpinGame : MiniGameBase
    {
        const float Radius = 210f;
        const float BladeLength = 190f;
        const float Buried = 80f;            // how far the tip sits inside the rim once stuck
        const float RestY = -640f;
        const float FlySpeed = 4200f;
        const float ImpactY = 330f - Radius - BladeLength * 0.5f; // centre y when the tip touches the rim
        // degrees between blade centres. A blade is about 7 degrees wide at the rim, so 9 reads as a fair touch
        // and still leaves room on late stages (up to 12 blades in the log at once).
        const float MinGap = 9f;
        const float AppleGap = 7f;
        const float RearmDelay = 0.2f;
        const int BossEvery = 5;
        static readonly Vector2 TargetPos = new Vector2(0f, 330f);
        static readonly string[] BossNames = { "The Grinder", "Old Knotty", "Sawtooth", "The Stump", "Iron Bark", "Splinter King" };
        // the log's wood, changed by the Log skin (birch, stone); boss logs keep their own red
        Color wood = Theme.Hex("B9783F"), woodDark = Theme.Hex("7A4A22"), woodLight = Theme.Hex("D9A066");
        /// <summary>The player's blades, changed by the Blade skin.</summary>
        Color bladeColour = Theme.Text;
        static readonly Color BossWood = Theme.Hex("B23A3A"), BossDark = Theme.Hex("6E1E24"), BossLight = Theme.Hex("E0605A");

        enum Phase { Rearm, Idle, Flying, Bounce, Between }

        class Apple { public float angle; public Image image; }
        class Debris { public Image image; public Vector2 vel; public float spin, age; }

        readonly List<float> angles = new List<float>();   // local angles of every stuck blade
        readonly List<Image> stuck = new List<Image>();
        readonly List<Image> markers = new List<Image>();
        readonly List<Apple> apples = new List<Apple>();
        readonly List<Debris> debris = new List<Debris>();
        RectTransform target;
        Image rim, ring, core;
        Image blade;
        Text bossBanner;
        Vector2 bounceVel;
        Phase phase = Phase.Rearm;
        int stage, quota, thrown, mode, bossesBeaten;
        float rot, spin, baseSpeed, dir, freq, shift, flipTimer, kick, timer, dropIn, tilt, bannerLeft;
        bool buffered, boss;

        protected override string Hint => "Tap to throw blades";
        protected override bool AllowContinue => true;

        bool IsBoss(int n) => n % BossEvery == 0;

        protected override void OnStart()
        {
            bladeColour = SkinColour("Blade") ?? Theme.Text;
            switch (SkinOf("Log"))
            {
                case "birch_log":
                    wood = Theme.Hex("E8DCC2");
                    woodDark = Theme.Hex("B9A27A");
                    woodLight = Theme.Hex("F6EFE0");
                    break;
                case "stone_log":
                    wood = Theme.Hex("8A8F99");
                    woodDark = Theme.Hex("5E636C");
                    woodLight = Theme.Hex("B4B9C2");
                    break;
            }
            target = Ui.Node(Field, "Log", TargetPos, new Vector2(Radius * 2f, Radius * 2f));
            rim = Ui.Disc(target, wood, Vector2.zero, Radius * 2f);
            ring = Ui.Disc(target, woodLight, Vector2.zero, 340f);
            core = Ui.Disc(target, woodDark, Vector2.zero, 250f);
            Ui.Disc(target, woodDark.Shade(0.8f), new Vector2(0f, 110f), 46f);   // knots make the spin readable
            Ui.Disc(target, woodDark.Shade(0.8f), new Vector2(-95f, -60f), 30f);
            bossBanner = Ui.Label(Field, "", 76, Theme.Bad, new Vector2(0f, 640f), new Vector2(1000f, 110f), bold: true);
            bossBanner.Show(false);
            rot = Rand(0f, 360f);
            StartStage(1);
        }

        void StartStage(int n)
        {
            stage = n;
            boss = IsBoss(n);
            quota = boss ? Mathf.Min(12, 7 + n / 5) : Mathf.Min(10, 4 + n % BossEvery + n / BossEvery);
            thrown = 0;

            baseSpeed = n == 1 ? 110f : Mathf.Clamp(Mathf.Lerp(110f, 260f, (n - 1) / 8f) + Rand(-15f, 15f), 110f, 260f);
            dir = n > 1 && Rng.NextDouble() < 0.5 ? -1f : 1f;
            mode = boss ? 3 : n < 3 ? 0 : Rand(1, 3); // 0 steady, 1 sinusoidal, 2 periodic reversals, 3 boss
            freq = Rand(1.5f, 3f);
            shift = Rand(0f, 6.28f);
            flipTimer = Rand(1.2f, 2.2f);
            spin = dir * baseSpeed;

            // a boss log is red and announces itself
            rim.color = boss ? BossWood : wood;
            ring.color = boss ? BossLight : woodLight;
            core.color = boss ? BossDark : woodDark;
            if (boss)
            {
                bossBanner.text = BossNames[(n / BossEvery - 1) % BossNames.Length];
                bossBanner.Show(true);
                bossBanner.SetScale(1.6f);
                bannerLeft = 2.2f;
                // the boss arrives with a drum hit and the ground shaking
                Sfx.Play(Cue.Boom, 0.55f, 0.8f);
                Sfx.Play(Cue.Rumble, 0.7f);
                Shake(16f, 0.5f);
                Haptics.Medium();
                Flash(Theme.Bad, 0.3f);
            }

            if (n >= 2)
            {
                var count = Rand(1, Mathf.Min(quota >= 9 ? 2 : 3, n) + 1);
                for (var i = 0; i < count; i++)
                    for (var tries = 0; tries < 30; tries++)
                    {
                        var a = Rand(-180f, 180f);
                        if (Clashes(a, MinGap * 2f)) continue;
                        Stick(a, Theme.TextDim);
                        break;
                    }
            }

            // apples sit on the rim, clear of the blades
            var appleCount = n == 1 ? 1 : Rand(0, 3);
            for (var i = 0; i < appleCount; i++)
                for (var tries = 0; tries < 30; tries++)
                {
                    var a = Rand(-180f, 180f);
                    if (Clashes(a, MinGap * 1.5f) || apples.Exists(x => Mathf.Abs(Mathf.DeltaAngle(x.angle, a)) < 25f)) continue;
                    var rad = a * Mathf.Deg2Rad;
                    var img = Ui.Disc(target, Theme.Bad, new Vector2(Mathf.Cos(rad), Mathf.Sin(rad)) * (Radius + 30f), 64f);
                    Ui.Box(img.transform, Theme.Good, new Vector2(8f, 34f), new Vector2(12f, 22f), null, false).SetRot(-20f);
                    apples.Add(new Apple { angle = a, image = img });
                    break;
                }

            foreach (var m in markers) Destroy(m.gameObject);
            markers.Clear();
            for (var i = 0; i < quota; i++)
                markers.Add(Box(new Vector2(-460f, -700f + i * 52f), new Vector2(18f, 38f), Theme.Text));
            phase = Phase.Rearm;
            timer = 0.1f;
            buffered = false; // a tap made before the new obstacles were visible must not throw
        }

        bool Clashes(float angle, float gap)
        {
            foreach (var a in angles)
                if (Mathf.Abs(Mathf.DeltaAngle(a, angle)) < gap) return true;
            return false;
        }

        Image MakeBlade(Transform parent, Color body)
        {
            var img = Ui.Box(parent, body, Vector2.zero, new Vector2(26f, BladeLength));
            Ui.Box(img.transform, Theme.Dark.Shade(1.6f), new Vector2(0f, -60f), new Vector2(30f, 70f));
            return img;
        }

        // Puts a blade into the log at a local angle (degrees, counter-clockwise from +x), pointing at the centre.
        void Stick(float angle, Color body)
        {
            var img = MakeBlade(target, body);
            var rad = angle * Mathf.Deg2Rad;
            img.SetPos(new Vector2(Mathf.Cos(rad), Mathf.Sin(rad)) * (Radius + BladeLength * 0.5f - Buried));
            img.SetRot(angle + 90f); // the image's tip faces +y at rotation 0, which is angle 90
            img.transform.SetAsFirstSibling(); // blades sit behind the log face
            angles.Add(angle);
            stuck.Add(img);
        }

        void ShowMarkers(bool inFlight)
        {
            var left = quota - thrown - (inFlight ? 1 : 0);
            for (var i = 0; i < markers.Count; i++)
            {
                var show = i < left;
                if (!show && markers[i].gameObject.activeSelf) Burst(markers[i].GetPos(), Theme.Text, 4, 200f, 10f, 0.3f);
                markers[i].Show(show);
            }
        }

        protected override void OnTick(float dt)
        {
            if (PointerDown) buffered = true;
            Spin(dt);
            TickDebris(dt);
            TickBanner(dt);

            switch (phase)
            {
                case Phase.Rearm:
                    timer -= dt;
                    if (timer <= 0f)
                    {
                        blade = MakeBlade(Field, bladeColour);
                        blade.SetPos(0f, RestY);
                        ShowMarkers(false);
                        phase = Phase.Idle;
                        Sfx.Play(Cue.Draw, 0.3f, 1.2f); // the next blade is drawn
                        if (quota - thrown == 1 && quota > 1)
                        {
                            // the last blade of the stage: a little tension
                            Pop("LAST ONE!", new Vector2(0f, RestY + 220f), Theme.Coin, 56);
                            Sfx.Play(Cue.Tick, 0.7f, 1.4f, false);
                        }
                    }
                    break;
                case Phase.Idle:
                    if (buffered)
                    {
                        buffered = false;
                        phase = Phase.Flying;
                        ShowMarkers(true);
                        Sfx.Play(Cue.Whoosh, 0.55f, 1.35f);
                    }
                    break;
                case Phase.Flying:
                    var y = blade.GetPos().y + FlySpeed * dt;
                    blade.SetPos(0f, y);
                    if (y >= ImpactY) Impact();
                    break;
                case Phase.Bounce:
                    // slow motion while the blade clatters away, then the run ends
                    timer -= Time.unscaledDeltaTime;
                    blade.SetPos(blade.GetPos() + bounceVel * dt);
                    blade.SetRot(blade.transform.localEulerAngles.z + 900f * dt);
                    bounceVel.y -= 2500f * dt;
                    tilt = Mathf.MoveTowards(tilt, 4f, Time.unscaledDeltaTime * 12f);
                    Field.localEulerAngles = new Vector3(0f, 0f, tilt);
                    if (timer <= 0f)
                    {
                        Time.timeScale = 1f;
                        EndRound();
                    }
                    break;
                case Phase.Between:
                    timer -= dt;
                    if (timer <= 0f) StartStage(stage + 1);
                    break;
            }
        }

        void Spin(float dt)
        {
            var goal = dir * baseSpeed;
            if (mode == 1) goal *= 1f + 0.6f * Mathf.Sin(Elapsed * freq + shift);
            else if (mode == 2 || mode == 3)
            {
                flipTimer -= dt;
                if (flipTimer <= 0f)
                {
                    dir = -dir;
                    // a boss lurches: short, uneven bursts in both directions
                    flipTimer = mode == 3 ? Rand(0.5f, 1.4f) : Rand(1.2f, 2.2f);
                }
                goal = dir * baseSpeed;
                if (mode == 3) goal *= 1.15f + 0.55f * Mathf.Sin(Elapsed * freq * 1.7f + shift);
            }
            spin = Mathf.MoveTowards(spin, goal, (mode == 3 ? 1400f : 900f) * dt);
            rot = Mathf.Repeat(rot + spin * dt, 360f);
            target.SetRot(rot);

            kick = Mathf.MoveTowards(kick, 0f, 5f * dt);
            target.SetScale(1f + 0.06f * kick);
            // drop-in after a stage clear
            if (dropIn > 0f)
            {
                dropIn = Mathf.MoveTowards(dropIn, 0f, dt * 3.2f);
                target.SetPos(TargetPos + new Vector2(0f, 900f * dropIn * dropIn));
            }
            else target.SetPos(TargetPos + new Vector2(0f, 10f * kick)); // a tiny wobble when a blade lands
        }

        void Impact()
        {
            // The blade always arrives from straight below (world angle -90); undo the log's rotation.
            var local = Mathf.DeltaAngle(0f, -90f - rot);
            if (Clashes(local, MinGap))
            {
                // metal clang, slow motion, a slight tilt
                Sfx.Play(Cue.Clang, 1f);
                Sfx.Play(Cue.Clang, 0.6f, 1.6f); // a bright ring over the clang
                Shake(18f, 0.3f);
                Flash(Color.white, 0.3f);
                Haptics.Strong();
                Burst(blade.GetPos() + new Vector2(0f, BladeLength * 0.5f), Color.white, 10, 500f, 12f, 0.35f);
                bounceVel = new Vector2(Rand(-700f, 700f), -900f);
                phase = Phase.Bounce;
                timer = 0.8f;
                Time.timeScale = 0.35f;
                buffered = false;
                return;
            }

            var hitAt = blade.GetPos() + new Vector2(0f, BladeLength * 0.5f);
            Destroy(blade.gameObject);
            blade = null;
            Stick(local, bladeColour);
            thrown++;
            Score += 1;
            kick = 1f;
            Burst(hitAt, woodLight, 7, 380f, 14f, 0.35f, 1500f); // wood chips
            Sfx.Play(Cue.Thunk, 0.85f, 0.9f + 0.25f * thrown / Mathf.Max(1, quota)); // thunk, a touch higher as the stage fills
            Haptics.Light();
            ShowMarkers(false);

            for (var i = apples.Count - 1; i >= 0; i--)
            {
                if (Mathf.Abs(Mathf.DeltaAngle(apples[i].angle, local)) > AppleGap + 4f) continue;
                SplitApple(apples[i], hitAt);
                apples.RemoveAt(i);
            }

            if (thrown < quota)
            {
                phase = Phase.Rearm;
                timer = RearmDelay;
                return;
            }
            ClearStage();
        }

        void SplitApple(Apple a, Vector2 at)
        {
            Score += 3;
            Pop("+3", at + new Vector2(0f, 70f), Theme.Good, 60);
            Burst(at, Theme.Bad, 12, 520f, 18f, 0.5f, 1200f); // juice
            Sfx.Play(Cue.Splat, 0.8f, 1.2f);
            Sfx.Rise(7, 660f, 0.08f, 0.25f);
            Haptics.Medium();
            for (var s = -1; s <= 1; s += 2)
            {
                var half = Box(at, new Vector2(30f, 60f), Theme.Bad);
                debris.Add(new Debris { image = half, vel = new Vector2(s * 320f, 520f), spin = s * 400f });
            }
            Destroy(a.image.gameObject);
        }

        void ClearStage()
        {
            Score += boss ? 20 : 5;
            if (boss)
            {
                bossesBeaten++;
                Tier = Mathf.Min(2, bossesBeaten);
                Pop(bossBanner.text + " beaten!", TargetPos + new Vector2(0f, 320f), Theme.Coin, 72);
                Flash(Theme.Coin, 0.35f);
                Haptics.Strong();
                bossBanner.Show(false);
            }
            else Pop("Stage " + stage, TargetPos + new Vector2(0f, 300f), Theme.Coin, 72);
            // the log shatters: a crunch, a thump and a stinger
            Sfx.Play(Cue.Thunk, 1f, 0.7f);
            Sfx.Play(Cue.Boom, 0.35f, 1.4f);
            Sfx.Play(boss ? Cue.Win : Cue.Jingle, 0.85f);
            if (boss) Sfx.Coin();
            Shake(boss ? 20f : 12f, 0.25f);
            Haptics.Medium();
            HitStop(0.05f);

            // the log bursts into pieces that fly off with the stuck blades
            var colour = rim.color;
            for (var i = 0; i < 8; i++)
            {
                var a = i * Mathf.PI / 4f + Rand(-0.2f, 0.2f);
                var outward = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                var chunk = Box(TargetPos + outward * 90f, new Vector2(120f, 90f), i % 2 == 0 ? colour : core.color);
                chunk.SetRot(a * Mathf.Rad2Deg);
                debris.Add(new Debris { image = chunk, vel = outward * Rand(700f, 1100f) + Vector2.up * 300f, spin = Rand(-500f, 500f) });
            }
            foreach (var s in stuck)
            {
                var world = (Vector2)Field.InverseTransformPoint(s.transform.position);
                var z = s.transform.eulerAngles.z;
                s.transform.SetParent(Field, false);
                s.SetPos(world);
                s.SetRot(z);
                var outward = (world - TargetPos).normalized;
                debris.Add(new Debris { image = s, vel = outward * Rand(800f, 1200f), spin = Rand(-700f, 700f) });
            }
            foreach (var a in apples) Destroy(a.image.gameObject);
            apples.Clear();
            stuck.Clear();
            angles.Clear();
            dropIn = 1f;
            phase = Phase.Between;
            timer = 0.5f;
        }

        void TickDebris(float dt)
        {
            for (var i = debris.Count - 1; i >= 0; i--)
            {
                var d = debris[i];
                d.age += dt;
                d.vel.y -= 2600f * dt;
                d.image.SetPos(d.image.GetPos() + d.vel * dt);
                d.image.SetRot(d.image.transform.localEulerAngles.z + d.spin * dt);
                if (d.age < 1.4f) continue;
                Destroy(d.image.gameObject);
                debris.RemoveAt(i);
            }
        }

        void TickBanner(float dt)
        {
            if (bannerLeft <= 0f) return;
            bannerLeft -= dt;
            bossBanner.SetScale(Mathf.MoveTowards(bossBanner.transform.localScale.x, 1f, dt * 3f));
            if (bannerLeft <= 0f && !boss) bossBanner.Show(false);
        }

        protected override void OnContinue()
        {
            Time.timeScale = 1f;
            tilt = 0f;
            Field.localEulerAngles = Vector3.zero;
            if (blade != null) Destroy(blade.gameObject);
            blade = null;
            buffered = false;
            phase = Phase.Rearm;
            timer = 0.3f;
        }

        void OnDestroy() => Time.timeScale = 1f;
    }
}
