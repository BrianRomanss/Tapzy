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
    ///
    /// Look (Dec 2026): cartoon art drawn by ArtPrompts/draw_blade.py, a night forest, a bar under the
    /// score that counts the stages down to the boss, and a log that shatters into its own pieces.
    /// </summary>
    [MiniGame("blade_spin", "Blade Spin", Kind = "Arcade", Colour = "57BE4E", Order = 3, DiamondLimit = 4,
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
        // the log, changed by the Log skin (birch, stone); boss logs have their own. Chips fly in the light colour
        string logArt = "blade_log_oak";
        Color chips = Theme.Hex("EDB673");
        /// <summary>The player's blades, changed by the Blade skin.</summary>
        Color bladeColour = Theme.Text;
        static readonly Color BossChips = Theme.Hex("E0605A");
        /// <summary>A shade for each boss, in the order of their names.</summary>
        static readonly Color[] BossTints = { Color.white, Theme.Hex("FFD29A"), Theme.Hex("C9B8FF"), Theme.Hex("FFB0D8"), Theme.Hex("A8E6FF"), Theme.Hex("C8FFB0") };
        static readonly Color Moonlight = Theme.Hex("FFE9B0"), Danger = Theme.Hex("FF5A4D");
        // the art files' own proportions
        const float LogArt = Radius * 2f / 0.97f;       // the picture is a little wider than the rim it shows
        static readonly Vector2 BladeArt = new Vector2(BladeLength * 0.25f, BladeLength);
        const float AppleSize = 92f;
        const int Pieces = 8;
        const float BarY = -250f, BarStep = 96f;

        enum Phase { Rearm, Idle, Flying, Bounce, Between }

        class Apple { public float angle; public Image image; }
        class Debris { public Image image; public Vector2 vel; public float spin, age; }

        readonly List<float> angles = new List<float>();   // local angles of every stuck blade
        readonly List<Image> stuck = new List<Image>();
        readonly List<Image> markers = new List<Image>();
        readonly List<Apple> apples = new List<Apple>();
        readonly List<Debris> debris = new List<Debris>();
        RectTransform target;
        Image face, glow, shadow;
        Image blade, streak;
        readonly Image[] stageDots = new Image[BossEvery];
        Text stageLabel;
        string bossName;
        Vector2 bounceVel;
        Phase phase = Phase.Rearm;
        int stage, quota, thrown, mode, bossesBeaten;
        float rot, spin, baseSpeed, dir, freq, shift, flipTimer, kick, timer, dropIn, tilt;
        bool buffered, boss;

        protected override Color Background => Theme.Hex("173A56");
        protected override string Hint => "Tap to throw blades";
        protected override bool AllowContinue => true;

        bool IsBoss(int n) => n % BossEvery == 0;

        protected override void OnStart()
        {
            bladeColour = Looks.Blade(SkinOf("Blade"), SkinColour("Blade"));
            logArt = Looks.Log(SkinOf("Log"), out chips);
            glow = Picture(Field, "blade_glow", TargetPos, new Vector2(1040f, 1040f), Moonlight.Alpha(0.5f));
            shadow = Kit.Dot(Field, Color.black.Alpha(0.35f), TargetPos, Radius * 2.06f);
            target = Ui.Node(Field, "Log", TargetPos, new Vector2(Radius * 2f, Radius * 2f));
            face = Picture(target, logArt, Vector2.zero, new Vector2(LogArt, LogArt), Color.white);
            streak = Box(Vector2.zero, new Vector2(18f, 260f), Color.white.Alpha(0.35f));
            streak.Show(false);
            BuildStageBar();
            rot = Rand(0f, 360f);
            StartStage(1);
        }

        /// <summary>One of the game's pictures; a plain rounded shape while the file is missing.</summary>
        static Image Picture(Transform parent, string art, Vector2 pos, Vector2 size, Color tint)
        {
            var img = Ui.Box(parent, tint, pos, size);
            var sprite = Art.Get(art);
            if (sprite == null) return img;
            img.sprite = sprite;
            img.type = Image.Type.Simple;
            return img;
        }

        /// <summary>Under the score: a dot for each stage and the boss at the end of the row.</summary>
        void BuildStageBar()
        {
            stageLabel = Ui.Label(HudRoot, "", 40, Theme.Text, new Vector2(-330f, -110f), new Vector2(260f, 60f), TextAnchor.MiddleLeft, Ui.Top, true);
            var left = -BarStep * (BossEvery - 1) * 0.5f;
            Ui.Box(HudRoot, Theme.Hex("0B1B33").Alpha(0.75f), new Vector2(0f, BarY), new Vector2(BarStep * (BossEvery - 1) + 40f, 14f), Ui.Top);
            for (var i = 0; i < BossEvery; i++)
            {
                var at = new Vector2(left + BarStep * i, BarY);
                if (i < BossEvery - 1)
                {
                    stageDots[i] = Ui.Disc(HudRoot, Color.white, at, 40f, Ui.Top);
                    continue;
                }
                stageDots[i] = Picture(HudRoot, "blade_log_boss", Vector2.zero, new Vector2(84f, 84f), Color.white);
                stageDots[i].rectTransform.anchorMin = stageDots[i].rectTransform.anchorMax = Ui.Top;
                stageDots[i].SetPos(at);
            }
        }

        void ShowStage()
        {
            stageLabel.text = "Stage " + stage;
            var step = (stage - 1) % BossEvery;
            for (var i = 0; i < BossEvery; i++)
            {
                var isBoss = i == BossEvery - 1;
                stageDots[i].color = i < step ? Theme.Good : i == step ? (isBoss ? Color.white : Theme.Coin)
                    : isBoss ? Theme.Hex("8C8CA0") : Theme.Hex("3B5A78");
                stageDots[i].SetScale(i == step ? 1.5f : 1f); // the new stage lands with a punch, see Spin
            }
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

            // a boss log is red, scowls, and announces itself
            var which = (n / BossEvery - 1) % BossNames.Length;
            var art = Art.Get(boss ? "blade_log_boss" : logArt);
            if (art != null) face.sprite = art;
            face.color = boss ? BossTints[which] : Color.white;
            face.Show(true);
            ShowStage();
            if (boss)
            {
                bossName = BossNames[which];
                Banner(bossName, BannerKind.Combo, "Boss stage", -170f, 0.8f, false);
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
                    var img = Picture(target, "blade_apple", new Vector2(Mathf.Cos(rad), Mathf.Sin(rad)) * (Radius + 30f), new Vector2(AppleSize, AppleSize), Color.white);
                    img.SetRot(a - 90f); // the stalk points away from the log
                    img.transform.SetAsFirstSibling();
                    apples.Add(new Apple { angle = a, image = img });
                    break;
                }

            foreach (var m in markers) Destroy(m.gameObject);
            markers.Clear();
            for (var i = 0; i < quota; i++)
            {
                var m = MakeBlade(Field, bladeColour);
                m.SetPos(-470f, -700f + i * 52f);
                m.SetRot(-90f);
                m.SetScale(0.46f);
                markers.Add(m);
            }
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

        /// <summary>A knife, tip up: the metal takes the colour, the grip lies over it.</summary>
        static Image MakeBlade(Transform parent, Color metal)
        {
            var img = Picture(parent, "blade_metal", Vector2.zero, BladeArt, metal);
            Picture(img.transform, "blade_grip", Vector2.zero, BladeArt, Color.white);
            return img;
        }

        static void Fade(Image knife, float alpha)
        {
            foreach (var part in knife.GetComponentsInChildren<Image>(true)) part.color = part.color.Alpha(alpha);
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
                // thrown blades stay as faint shapes, so the size of the stage is always clear
                var show = i < left;
                if (!show && markers[i].color.a > 0.9f) Burst(markers[i].GetPos(), Theme.Text, 4, 200f, 10f, 0.3f);
                Fade(markers[i], show ? 1f : 0.22f);
            }
        }

        protected override bool Teach(out Lesson lesson)
        {
            lesson = new Lesson { move = HandMove.Tap, from = new Vector2(190f, RestY + 70f), line = "Tap to throw. Don't hit a blade!", at = new Vector2(0f, RestY + 290f) };
            return phase == Phase.Idle;
        }

        protected override void OnTick(float dt)
        {
            if (PointerDown) buffered = true;
            Spin(dt);
            TickDebris(dt);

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
                            Say("LAST ONE!", new Vector2(0f, RestY + 220f), Theme.Coin, 56);
                            Sfx.Play(Cue.Tick, 0.7f, 1.4f, false);
                        }
                    }
                    break;
                case Phase.Idle:
                    if (buffered)
                    {
                        buffered = false;
                        Learned();
                        phase = Phase.Flying;
                        ShowMarkers(true);
                        Sfx.Play(Cue.Whoosh, 0.55f, 1.35f);
                    }
                    break;
                case Phase.Flying:
                    var y = blade.GetPos().y + FlySpeed * dt;
                    blade.SetPos(0f, y);
                    streak.Show(true);
                    streak.SetPos(0f, y - 190f);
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
            glow.SetRot(Elapsed * 8f);
            glow.color = (boss ? Danger : Moonlight).Alpha(boss ? 0.5f + 0.15f * Mathf.Sin(Elapsed * 5f) : 0.5f);
            var now = stageDots[(stage - 1) % BossEvery];
            now.SetScale(Mathf.MoveTowards(now.transform.localScale.x, 1.15f, dt * 1.5f));
            // drop-in after a stage clear
            if (dropIn > 0f)
            {
                dropIn = Mathf.MoveTowards(dropIn, 0f, dt * 3.2f);
                target.SetPos(TargetPos + new Vector2(0f, 900f * dropIn * dropIn));
            }
            else target.SetPos(TargetPos + new Vector2(0f, 10f * kick)); // a tiny wobble when a blade lands
            shadow.Show(face.gameObject.activeSelf);
            shadow.SetPos(target.GetPos() + new Vector2(0f, -18f));
        }

        void Impact()
        {
            streak.Show(false);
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
            Burst(hitAt, boss ? BossChips : chips, 9, 420f, 14f, 0.35f, 1500f); // wood chips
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
                var half = Picture(Field, "blade_apple_half", at + new Vector2(s * 12f, 0f), new Vector2(AppleSize, AppleSize), Color.white);
                half.transform.localScale = new Vector3(-s, 1f, 1f); // the picture is the left half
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
                Banner(bossName + " beaten!", BannerKind.Gold, "+20", -170f, 0.9f, false);
                Confetti();
                Flash(Theme.Coin, 0.35f);
                Haptics.Strong();
            }
            else Say("Stage " + stage + " clear!", TargetPos, Theme.Coin, 84);
            // the log shatters: a crunch, a thump and a stinger
            Sfx.Play(Cue.Thunk, 1f, 0.7f);
            Sfx.Play(Cue.Boom, 0.35f, 1.4f);
            Sfx.Play(boss ? Cue.Win : Cue.Jingle, 0.85f);
            if (boss) Sfx.Coin();
            Shake(boss ? 20f : 12f, 0.25f);
            Haptics.Medium();
            HitStop(0.05f);

            // the log breaks into eight wedges of its own picture, which fly off with the stuck blades
            var centre = target.GetPos();
            for (var i = 0; i < Pieces; i++)
            {
                // two wedges on each side of the bottom, right, top and left spokes, so every piece of the picture is used once
                var clockwise = i % 2 == 1;
                var local = (i / 2 * 90f - 90f + (clockwise ? -22.5f : 22.5f)) * Mathf.Deg2Rad;
                var middle = new Vector2(Mathf.Cos(local), Mathf.Sin(local)) * 0.3f;
                var world = (local * Mathf.Rad2Deg + rot) * Mathf.Deg2Rad;
                var outward = new Vector2(Mathf.Cos(world), Mathf.Sin(world));
                var chunk = Box(Vector2.zero, new Vector2(LogArt, LogArt), face.color, false);
                chunk.name = "LogPiece";
                chunk.sprite = face.sprite;
                chunk.type = Image.Type.Filled;
                chunk.fillMethod = Image.FillMethod.Radial360;
                chunk.fillOrigin = i / 2; // Image.Origin360: bottom, right, top, left
                chunk.fillClockwise = clockwise;
                chunk.fillAmount = 1f / Pieces;
                chunk.rectTransform.pivot = new Vector2(0.5f, 0.5f) + middle; // it tumbles about its own middle
                chunk.SetPos(centre + outward * (0.3f * LogArt));
                chunk.SetRot(rot);
                debris.Add(new Debris { image = chunk, vel = outward * Rand(700f, 1100f) + Vector2.up * 300f, spin = Rand(-300f, 300f) });
            }
            face.Show(false);
            Burst(centre, boss ? BossChips : chips, 26, 1000f, 24f, 0.7f, 1500f);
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

        protected override void OnContinue()
        {
            Time.timeScale = 1f;
            tilt = 0f;
            Field.localEulerAngles = Vector3.zero;
            if (blade != null) Destroy(blade.gameObject);
            blade = null;
            streak.Show(false);
            buffered = false;
            phase = Phase.Rearm;
            timer = 0.3f;
        }

        /// <summary>Screenshot tool only (DevCapture): jumps to a stage with a few blades already thrown.</summary>
        void DevStage(int n, int throws)
        {
            foreach (var s in stuck) Destroy(s.gameObject);
            foreach (var a in apples) Destroy(a.image.gameObject);
            stuck.Clear();
            angles.Clear();
            apples.Clear();
            if (blade != null) Destroy(blade.gameObject);
            blade = null;
            StartStage(n);
            for (var i = 0; i < 40 && thrown < throws; i++)
            {
                var a = i * 47f;
                if (Clashes(a, MinGap * 1.5f)) continue;
                Stick(a, bladeColour);
                thrown++;
            }
        }

        void DevShowcase() => DevStage(4, 4);

        /// <summary>Screenshot tool only: the boss arrives, then a moment later its log shatters.</summary>
        void DevFinish()
        {
            DevStage(5, 5);
            StartCoroutine(Break());
            System.Collections.IEnumerator Break()
            {
                yield return new WaitForSecondsRealtime(3.2f);
                if (blade != null) Destroy(blade.gameObject);
                blade = null;
                ClearStage();
                yield return new WaitForSecondsRealtime(0.3f);
                Time.timeScale = 0.02f; // hold the pieces in the air for the picture
                yield return new WaitForSecondsRealtime(3f);
                Time.timeScale = 1f;
            }
        }

        void OnDestroy() => Time.timeScale = 1f;
    }
}
