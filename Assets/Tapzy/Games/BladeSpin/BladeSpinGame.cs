using System.Collections.Generic;
using Tapzy.GameKit;
using Tapzy.UI;
using UnityEngine;
using UnityEngine.UI;

namespace Tapzy.Games.BladeSpin
{
    /// <summary>
    /// Blade Spin: a log spins in the centre; tap to throw a blade into it. Hitting a blade already
    /// stuck ends the run. Each stage needs a set number of blades. Every 5th stage is a boss: six of them,
    /// each with its own face and its own way of turning (<see cref="LogMotion"/>); each boss beaten pays a
    /// diamond, up to 2 a run. From stage 11 the logs carry iron, thorns or a guard (BladeSpinTwists.cs).
    /// Apples on the log split for bonus points.
    ///
    /// Score: 1 per blade, 3 per apple, 5 per stage, 20 per boss log.
    ///
    /// Look (Dec 2026): cartoon art drawn by ArtPrompts/draw_blade.py, a night forest, a bar under the
    /// score that counts the stages down to the boss and then shows the boss's health, logs that crack
    /// as they fill up, and a log that shatters into its own pieces.
    /// </summary>
    [MiniGame("blade_spin", "Blade Spin", Kind = "Arcade", Colour = "57BE4E", Order = 3, DiamondLimit = 4,
        MaxScorePerSecond = 10f, ScoreBase = 60f, MinDuration = 2f, MissionScore = 30)]
    public partial class BladeSpinGame : MiniGameBase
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

        class Boss { public string name, note; public Turn turn; public Color chips, light; }

        /// <summary>In the order they come. The pictures are blade_boss_1 to _6; the note tells the player how to beat it.</summary>
        static readonly Boss[] Bosses =
        {
            new Boss { name = "The Grinder", note = "Winds up, then brakes", turn = Turn.WindUp, chips = Theme.Hex("AEB6C6"), light = Theme.Hex("FF9A3D") },
            new Boss { name = "Old Knotty", note = "Rocks back and forth", turn = Turn.Rock, chips = Theme.Hex("D59A58"), light = Theme.Hex("9BE05A") },
            new Boss { name = "Sawtooth", note = "Jumps, then rests", turn = Turn.Ticks, chips = Theme.Hex("D9E1EE"), light = Theme.Hex("FF5A6D") },
            new Boss { name = "The Stump", note = "Turns round at every hit", turn = Turn.TurnsOnHit, chips = Theme.Hex("C9D79A"), light = Theme.Hex("7BE08B") },
            new Boss { name = "Iron Bark", note = "Faster with every hit", turn = Turn.Faster, chips = Theme.Hex("8593B6"), light = Theme.Hex("5CF2FF") },
            new Boss { name = "Splinter King", note = "Knows every trick", turn = Turn.EveryTrick, chips = Theme.Hex("C9363F"), light = Theme.Hex("FF5A4D") }
        };
        // the log, changed by the Log skin (birch, stone); boss logs have their own. Chips fly in the light colour
        string logArt = "blade_log_oak";
        Color chips = Theme.Hex("EDB673");
        /// <summary>The player's blades, changed by the Blade skin.</summary>
        Color bladeColour = Theme.Text;
        static readonly Color Moonlight = Theme.Hex("FFE9B0");
        // the art files' own proportions
        const float LogArt = Radius * 2f / 0.97f;       // the picture is a little wider than the rim it shows
        static readonly Vector2 BladeArt = new Vector2(BladeLength * 0.25f, BladeLength);
        const float AppleSize = 92f;
        const int Pieces = 8;
        const float BarY = -250f, BarStep = 96f, HealthWidth = 400f;
        const float HurtTime = 0.28f; // how long a boss pulls a face after a hit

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
        readonly Image[] cracks = new Image[2];
        Image blade, streak;
        readonly Image[] stageDots = new Image[BossEvery];
        Text stageLabel;
        RectTransform stageRow, bossRow;
        Image bossFace, health, healthLost;
        Text bossLabel;
        string bossName;
        LogMotion motion;
        Vector2 bounceVel;
        Phase phase = Phase.Rearm;
        int stage, quota, thrown, bossesBeaten;
        float rot, kick, timer, dropIn, tilt, hurtLeft, healthShown, healthTrail;
        bool buffered, boss;

        protected override Color Background => Theme.Hex("173A56");
        protected override string Hint => "Tap to throw blades";
        protected override bool AllowContinue => true;

        static bool IsBoss(int n) => n % BossEvery == 0;
        /// <summary>The boss at the end of the row stage n is in.</summary>
        static int BossOf(int n) => (n - 1) / BossEvery % Bosses.Length;
        static Sprite BossArt(int which, bool hurt) => Art.Get("blade_boss_" + (which + 1) + (hurt ? "_hurt" : ""));

        protected override void OnStart()
        {
            bladeColour = Looks.Blade(SkinOf("Blade"), SkinColour("Blade"));
            logArt = Looks.Log(SkinOf("Log"), out chips);
            glow = Picture(Field, "blade_glow", TargetPos, new Vector2(1040f, 1040f), Moonlight.Alpha(0.5f));
            shadow = Kit.Dot(Field, Color.black.Alpha(0.35f), TargetPos, Radius * 2.06f);
            target = Ui.Node(Field, "Log", TargetPos, new Vector2(Radius * 2f, Radius * 2f));
            face = Picture(target, logArt, Vector2.zero, new Vector2(LogArt, LogArt), Color.white);
            for (var i = 0; i < cracks.Length; i++)
            {
                cracks[i] = Picture(face.transform, "blade_cracks_" + (i + 1), Vector2.zero, new Vector2(LogArt, LogArt), Color.white.Alpha(0.6f));
                cracks[i].Show(false);
            }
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

        /// <summary>Under the score: a dot for each stage and the boss at the end of the row. In a boss stage, its health instead.</summary>
        void BuildStageBar()
        {
            stageLabel = Ui.Label(HudRoot, "", 40, Theme.Text, new Vector2(-330f, -110f), new Vector2(260f, 60f), TextAnchor.MiddleLeft, Ui.Top, true);
            stageRow = Ui.Node(HudRoot, "Stages", new Vector2(0f, BarY), new Vector2(600f, 90f), Ui.Top);
            var left = -BarStep * (BossEvery - 1) * 0.5f;
            Ui.Box(stageRow, Theme.Hex("0B1B33").Alpha(0.75f), Vector2.zero, new Vector2(BarStep * (BossEvery - 1) + 40f, 14f));
            for (var i = 0; i < BossEvery; i++)
            {
                var at = new Vector2(left + BarStep * i, 0f);
                stageDots[i] = i < BossEvery - 1 ? Ui.Disc(stageRow, Color.white, at, 40f) : Picture(stageRow, "blade_boss_1", at, new Vector2(84f, 84f), Color.white);
            }

            bossRow = Ui.Node(HudRoot, "BossHealth", new Vector2(0f, BarY), new Vector2(600f, 100f), Ui.Top);
            Kit.Plate(bossRow, Theme.Hex("0B1B33"), new Vector2(40f, 0f), new Vector2(HealthWidth + 24f, 60f), 30f, null, 8f, false);
            healthLost = HealthBar(Theme.Hex("FFE9B0"));
            health = HealthBar(Theme.Bad);
            bossLabel = Ui.Label(bossRow, "", 32, Theme.Text, new Vector2(50f, 1f), new Vector2(HealthWidth, 48f), bold: true);
            bossFace = Picture(bossRow, "blade_boss_1", new Vector2(-HealthWidth * 0.5f + 10f, 0f), new Vector2(108f, 108f), Color.white);
            bossRow.Show(false);
        }

        Image HealthBar(Color colour)
        {
            var bar = Kit.Shape(bossRow, colour, new Vector2(40f - HealthWidth * 0.5f, 0f), new Vector2(HealthWidth, 40f), 20f);
            bar.rectTransform.pivot = new Vector2(0f, 0.5f);
            return bar;
        }

        void ShowStage()
        {
            stageLabel.text = "Stage " + stage;
            stageRow.Show(!boss);
            bossRow.Show(boss);
            var step = (stage - 1) % BossEvery;
            for (var i = 0; i < BossEvery; i++)
            {
                var isBoss = i == BossEvery - 1;
                stageDots[i].color = i < step ? Theme.Good : i == step ? (isBoss ? Color.white : Theme.Coin)
                    : isBoss ? Theme.Hex("9A9AAE") : Theme.Hex("3B5A78");
                stageDots[i].SetScale(i == step ? 1.5f : 1f); // the new stage lands with a punch, see Spin
            }
            var art = BossArt(BossOf(stage), false); // who is waiting at the end of the row
            if (art != null) stageDots[BossEvery - 1].sprite = bossFace.sprite = art;
        }

        /// <summary>The boss's health follows the blades still to land; what was just lost stays pale for a moment.</summary>
        void TickBossBar(float dt)
        {
            if (!boss) return;
            var now = 1f - thrown / (float)Mathf.Max(1, quota);
            healthShown = Mathf.MoveTowards(healthShown, now, dt * 2.5f);
            healthTrail = healthTrail < healthShown ? healthShown : Mathf.MoveTowards(healthTrail, healthShown, dt * 0.35f);
            Fill(health, healthShown);
            Fill(healthLost, healthTrail);
            bossFace.SetScale(1f + 0.18f * kick);

            void Fill(Image bar, float share)
            {
                bar.Show(share > 0.02f);
                bar.SetSize(Mathf.Max(40f, HealthWidth * share), 40f); // never narrower than its round ends
            }
        }

        void StartStage(int n)
        {
            stage = n;
            boss = IsBoss(n);
            quota = boss ? Mathf.Min(12, 7 + n / 5) : Mathf.Min(10, 4 + n % BossEvery + n / BossEvery);
            thrown = 0;

            // faster until stage 9, then new things to watch instead (see BladeSpinTwists), and a little faster again after the last boss
            var speed = n == 1 ? 110f : Mathf.Clamp(Mathf.Lerp(110f, 260f, (n - 1) / 8f) + Rand(-15f, 15f), 110f, 260f) + Mathf.Clamp((n - 30) * 2f, 0f, 40f);
            var which = BossOf(n);
            var turn = boss ? Bosses[which].turn : n < 3 ? Turn.Steady : Rand(0, 2) == 0 ? Turn.Wave : Turn.Flips;
            motion = new LogMotion(turn, speed, n > 1 && Rng.NextDouble() < 0.5, Rng);

            var art = boss ? BossArt(which, false) : Art.Get(logArt);
            if (art != null) face.sprite = art;
            face.color = Color.white;
            face.Show(true);
            hurtLeft = 0f;
            ShowCracks();
            ShowStage();
            BuildExtras(n);
            if (boss)
            {
                BossArt(which, true); // loaded now, so the first hit doesn't wait for it
                var round = (n - 1) / (BossEvery * Bosses.Length); // stage 35 on: they come back
                bossName = Bosses[which].name + (round == 0 ? "" : " " + (round + 1));
                bossLabel.text = bossName;
                healthShown = healthTrail = 0f; // fills up as the boss arrives
                Banner(bossName, BannerKind.Combo, Bosses[which].note, -170f, 1.1f, false);
                // the boss arrives with a drum hit and the ground shaking
                Sfx.Play(Cue.Boom, 0.55f, 0.8f);
                Sfx.Play(Cue.Rumble, 0.7f);
                Shake(16f, 0.5f);
                Haptics.Medium();
                Flash(Bosses[which].light, 0.3f);
            }

            if (n >= 2)
            {
                var count = extras != Extra.None ? 1 : Rand(1, Mathf.Min(quota >= 9 ? 2 : 3, n) + 1);
                for (var i = 0; i < count; i++)
                    for (var tries = 0; tries < 30; tries++)
                    {
                        var a = Rand(-180f, 180f);
                        if (!Free(a, MinGap * 2f)) continue;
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
                    if (!Free(a, MinGap * 1.5f) || apples.Exists(x => Mathf.Abs(Mathf.DeltaAngle(x.angle, a)) < 25f)) continue;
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
            TickExtras(dt);
            TickBossBar(dt);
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
                    var from = blade.GetPos().y;
                    var y = from + FlySpeed * dt;
                    blade.SetPos(0f, y);
                    streak.Show(true);
                    streak.SetPos(0f, y - 190f);
                    if (GuardStops(from + BladeLength * 0.5f, y + BladeLength * 0.5f))
                    {
                        blade.SetPos(0f, target.GetPos().y - GuardOuter - BladeLength * 0.5f);
                        Bounce();
                    }
                    else if (y >= ImpactY) Impact();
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
            var speed = motion.Step(dt, thrown, quota);
            rot = Mathf.Repeat(rot + speed * dt, 360f);
            target.SetRot(rot);

            kick = Mathf.MoveTowards(kick, 0f, 5f * dt);
            target.SetScale(1f + 0.06f * kick);
            glow.SetRot(Elapsed * 8f);
            glow.color = (boss ? Bosses[BossOf(stage)].light : Moonlight).Alpha(boss ? 0.5f + 0.15f * Mathf.Sin(Elapsed * 5f) : 0.5f);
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

            if (hurtLeft > 0f)
            {
                hurtLeft -= dt;
                if (hurtLeft <= 0f && boss) face.sprite = BossArt(BossOf(stage), false);
            }
            if (boss && dropIn <= 0f && phase != Phase.Between && phase != Phase.Bounce) BossMoves();
        }

        /// <summary>What a boss's movement looks and sounds like, so that it can be learnt by ear as well.</summary>
        void BossMoves()
        {
            if (motion.NewTrick)
            {
                Burst(TargetPos, Theme.Coin, 16, 620f, 20f, 0.6f);
                Flash(Theme.Coin, 0.15f);
                Sfx.Play(Cue.PowerUp, 0.45f, 0.8f);
            }
            if (!motion.Beat) return;
            switch (motion.Now)
            {
                case Turn.WindUp:
                    // sparks off the brake, on both sides
                    Burst(TargetPos + new Vector2(-Radius, 0f), Sparks, 6, 420f, 12f, 0.35f, 900f);
                    Burst(TargetPos + new Vector2(Radius, 0f), Sparks, 6, 420f, 12f, 0.35f, 900f);
                    Sfx.Play(Cue.Hiss, 0.3f, 1.3f);
                    break;
                case Turn.Rock:
                    Sfx.Play(Cue.Swish, 0.25f, 0.7f);
                    break;
                case Turn.Ticks:
                    kick = Mathf.Max(kick, 0.5f);
                    Sfx.Play(Cue.Tick, 0.5f, 0.8f, false);
                    break;
                case Turn.TurnsOnHit:
                    Sfx.Play(Cue.Rumble, 0.35f, 1.2f);
                    break;
            }
        }

        void ShowCracks()
        {
            var full = thrown / (float)Mathf.Max(1, quota);
            cracks[0].Show(full >= 0.4f && full < 0.75f);
            cracks[1].Show(full >= 0.75f);
        }

        /// <summary>The blade met something hard and clatters away: the end of the run.</summary>
        void Bounce()
        {
            // metal clang, slow motion, a slight tilt
            streak.Show(false);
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
        }

        void Impact()
        {
            streak.Show(false);
            // The blade always arrives from straight below (world angle -90); undo the log's rotation.
            var local = Mathf.DeltaAngle(0f, -90f - rot);
            if (Clashes(local, MinGap) || OnPlate(local, BladeHalf) || ThornsOut && NearThorn(local, ThornHalf))
            {
                Bounce();
                return;
            }

            var hitAt = blade.GetPos() + new Vector2(0f, BladeLength * 0.5f);
            Destroy(blade.gameObject);
            blade = null;
            Stick(local, bladeColour);
            thrown++;
            Score += 1;
            kick = 1f;
            Burst(hitAt, ChipColour, 9, 420f, 14f, 0.35f, 1500f); // wood chips
            BreakThorns(local, hitAt);
            ShowCracks();
            if (boss)
            {
                var ouch = BossArt(BossOf(stage), true);
                if (ouch != null) face.sprite = ouch;
                hurtLeft = HurtTime;
            }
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

        Color ChipColour => boss ? Bosses[BossOf(stage)].chips : chips;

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
            Burst(centre, ChipColour, 26, 1000f, 24f, 0.7f, 1500f);
            foreach (var s in stuck) Fling(s, 800f, 1200f, 700f);
            FlingExtras();
            foreach (var a in apples) Destroy(a.image.gameObject);
            apples.Clear();
            stuck.Clear();
            angles.Clear();
            dropIn = 1f;
            phase = Phase.Between;
            timer = 0.5f;
        }

        /// <summary>Something that was on the log flies off, away from its middle.</summary>
        void Fling(Image img, float slow, float fast, float tumble)
        {
            var world = (Vector2)Field.InverseTransformPoint(img.transform.position);
            var z = img.transform.eulerAngles.z;
            img.transform.SetParent(Field, false);
            img.SetPos(world);
            img.SetRot(z);
            debris.Add(new Debris { image = img, vel = (world - TargetPos).normalized * Rand(slow, fast), spin = Rand(-tumble, tumble) });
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
                if (!Free(a, MinGap * 1.5f)) continue;
                Stick(a, bladeColour);
                thrown++;
            }
            ShowCracks();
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
