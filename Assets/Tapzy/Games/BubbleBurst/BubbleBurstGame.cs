using System.Collections.Generic;
using Tapzy.Contract;
using Tapzy.GameKit;
using Tapzy.UI;
using UnityEngine;
using UnityEngine.UI;

namespace Tapzy.Games.BubbleBurst
{
    /// <summary>
    /// Bubble Pop: aim and shoot; groups of 3 or more of one colour pop and whatever hangs loose falls.
    ///
    /// Every round is a new random level (<see cref="LevelPlan"/>), and the game opens straight into it: clear the board
    /// within the shot limit. Grey stone bubbles on the side edges never match: they only fall when cut loose. A clear
    /// calls "PERFECT CLEAR!", then fires every unused shot upward for a bonus, then shows the level card. Stars come from
    /// the star bar: one for the clear, two and three for scores past the bar's marks. 2 stars pay 1 diamond, 3 stars
    /// pay 2 (the round's own win, <see cref="MiniGameBase.OwnWin"/>). Out of shots ends the level (one revive: +5 shots).
    ///
    /// Score: 10 per popped bubble, 20 per dropped one; a level clear adds 500 plus 100 per unused shot.
    /// </summary>
    [MiniGame("bubble_burst", "Bubble Pop", Kind = "Arcade", Colour = "F24CB8", Order = 2, DiamondLimit = 5, Target1 = 600, Target2 = 1500,
        MaxScorePerSecond = 200f, ScoreBase = 2500f, MinDuration = 5f, MissionScore = 600)]
    public class BubbleBurstGame : MiniGameBase
    {
        /// <summary>Bubble colours from the Bubbles skin: same six hues, restyled.</summary>
        Color[] palette;
        string bubbleLook;

        const int Cols = LevelPlan.Cols;   // even rows; odd (shifted) rows hold Cols - 1
        const int DangerRow = 13;          // a bubble this low crosses the danger line
        const float D = 100f, R = 50f;
        const float RowH = 87f;
        const float CeilY = 700f;
        const float DangerY = -515f;
        const float ShooterY = -790f;
        const float AimMinY = -710f;
        const float Speed = 2400f;
        const float WallX = 540f - R;
        const int AimDots = 36;
        const float PopGap = 0.035f;
        const int ClearBonus = LevelPlan.ClearBonus, ShotBonus = LevelPlan.ShotBonus, ReviveShots = 5;
        const float MeterWidth = 560f;
        static readonly Vector2 ShooterPos = new Vector2(0f, ShooterY);
        static readonly Vector2 PreviewPos = new Vector2(170f, ShooterY - 20f);
        static readonly Vector2 PillPos = new Vector2(-200f, ShooterY - 20f);

        const int Stone = LevelPlan.Stone;
        static readonly Color Sand = Theme.Hex("F3CB8E");
        /// <summary>Beach, hills, snow, clouds and space: a level is played on one of them.</summary>
        static readonly Color[] Grounds = { Sand, Theme.Hex("BFE0A0"), Theme.Hex("B9DDF0"), Theme.Hex("A9C6F5"), Theme.Hex("C3B5EE") };
        static readonly Color Pill = Theme.Hex("2F5FD0");
        static readonly Color Orange = Theme.Hex("FF8A1F");
        static readonly Color SwapPink = Theme.Hex("FF5FA8");

        class Bubble
        {
            public Image img;
            public int color;
        }

        class Falling
        {
            public Image img;
            public Vector2 vel;
            public float age;
        }

        class PendingPop
        {
            public Image img;
            public float delay;
            public int step;
            public Color color;
        }

        /// <summary>A bubble shot off the top in the end-of-level bonus.</summary>
        class Rocket
        {
            public Image img;
            public Vector2 vel;
        }

        readonly List<Bubble[]> rows = new List<Bubble[]>(); // rows[0] hangs from the ceiling
        readonly List<Falling> falling = new List<Falling>();
        readonly List<PendingPop> popQueue = new List<PendingPop>();
        readonly List<Rocket> rockets = new List<Rocket>();
        readonly List<Image> dots = new List<Image>();
        readonly List<int> colours = new List<int>();        // palette indices used this level

        int shotLimit, shots, current, next, combo;
        float reload = 1f, dangerFlash, heartLeft;
        bool swapPress;
        int stars;
        Image shooter, preview, dangerLine, targetRing, arrow;
        Text pillCount;

        // the star bar: score marks for 1, 2 and 3 stars
        readonly int[] marks = new int[3];
        readonly Image[] meterStars = new Image[3];
        Image meterFill;
        int meterLit;

        // end of level: perfect clear, the bonus launch, the level card
        enum Ending { None, Perfect, Launch, Card }
        Ending ending;
        float endTimer, launchGap;
        int launchesLeft;
        Text skipLabel;

        bool flying;
        Image flightImg;
        Vector2 flightPos, flightDir;
        int flightColor;

        Vector2 devAim; // screenshot tool only: keep the aim line drawn

        protected override string Hint => "Drag to aim, release. Tap to swap.";
        protected override Color Background => Sand;
        protected override bool AllowContinue => true;
        protected override bool StartsAtOnce => true;

        // ----- grid maths -----

        static bool Shifted(int r) => (r & 1) == 1;
        static int ColsIn(int r) => LevelPlan.ColsIn(r);

        static Vector2 CellPos(int r, int c) => new Vector2((Shifted(r) ? -400f : -450f) + c * D, CeilY - R - r * RowH);

        Bubble Get(int r, int c) => r < 0 || r >= rows.Count || c < 0 || c >= ColsIn(r) ? null : rows[r][c];

        // Row r shifted right sits between columns c and c + 1 of its neighbours; otherwise between c - 1 and c.
        static Vector2Int[] Neighbours(int r, int c)
        {
            var a = Shifted(r) ? 0 : -1;
            return new[]
            {
                new Vector2Int(r, c - 1), new Vector2Int(r, c + 1),
                new Vector2Int(r - 1, c + a), new Vector2Int(r - 1, c + a + 1),
                new Vector2Int(r + 1, c + a), new Vector2Int(r + 1, c + a + 1)
            };
        }

        bool Attached(int r, int c)
        {
            if (r == 0) return true;
            foreach (var n in Neighbours(r, c))
                if (Get(n.x, n.y) != null) return true;
            return false;
        }

        void EnsureRow(int r)
        {
            while (rows.Count <= r) rows.Add(new Bubble[Cols]);
        }

        void TrimRows()
        {
            while (rows.Count > 0 && System.Array.TrueForAll(rows[rows.Count - 1], b => b == null))
                rows.RemoveAt(rows.Count - 1);
        }

        void Refresh()
        {
            for (var r = 0; r < rows.Count; r++)
            for (var c = 0; c < ColsIn(r); c++)
                if (rows[r][c] != null) rows[r][c].img.SetPos(CellPos(r, c));
        }

        int BubbleCount()
        {
            var n = 0;
            foreach (var row in rows)
                foreach (var b in row)
                    if (b != null) n++;
            return n;
        }

        int ShotsLeft => Mathf.Max(0, shotLimit - shots);

        // ----- setup -----

        /// <summary>Bubble skins restyle the six colours but keep each hue in its place, so colour matching never changes.</summary>
        void WearSkin()
        {
            bubbleLook = SkinOf("Bubbles");
            palette = Looks.Bubbles(bubbleLook);
        }

        protected override void OnStart()
        {
            WearSkin();
            OwnWin = true;
            Wash().color = Grounds[Rand(0, Grounds.Length)];

            DrawBackdrop();
            dangerLine = Box(new Vector2(0f, DangerY), new Vector2(1080f, 6f), Theme.Bad.Alpha(0.3f), false);

            for (var i = 0; i < AimDots; i++)
            {
                var dot = Disc(Vector2.zero, 18f, Color.white);
                dot.Show(false);
                dots.Add(dot);
            }
            targetRing = Kit.Ring(Field, Color.white, Vector2.zero, D + 6f);
            targetRing.Show(false);
            arrow = Box(ShooterPos, new Vector2(16f, 120f), Orange, false);
            arrow.rectTransform.pivot = new Vector2(0.5f, 0f);
            var tip = Ui.Box(arrow.transform, Orange, new Vector2(0f, 120f), new Vector2(40f, 40f), null, false);
            tip.SetRot(45f);
            arrow.Show(false);

            BuildLevel(new LevelPlan(Rng));
            BuildShooter();
            BuildMeter();
            current = PickColour();
            next = PickColour();
            ShowShooter();
            ShowInfo();
        }

        /// <summary>Warm sand with a few faint suns and a dashed line under the ceiling.</summary>
        void DrawBackdrop()
        {
            var rnd = new System.Random(5);
            for (var i = 0; i < 14; i++)
            {
                var pos = new Vector2(-480f + (i % 4) * 320f + (float)rnd.NextDouble() * 120f, 700f - (i / 4) * 460f - (float)rnd.NextDouble() * 160f);
                var sun = Disc(pos, 90f, Color.white.Alpha(0.1f));
                for (var k = 0; k < 8; k++)
                {
                    var ray = Ui.Box(sun.transform, Color.white.Alpha(0.1f), Vector2.zero, new Vector2(12f, 150f), null, false);
                    ray.SetRot(k * 22.5f);
                }
            }
            var ceiling = Ui.Node(Field, "Ceiling", new Vector2(0f, CeilY + 8f), new Vector2(1080f, 8f));
            for (var x = -520f; x <= 520f; x += 44f) Ui.Box(ceiling, Color.white.Alpha(0.85f), new Vector2(x, 0f), new Vector2(26f, 7f), null, false);
        }

        void BuildShooter()
        {
            Disc(ShooterPos, 140f, Color.white.Alpha(0.35f));
            shooter = Disc(ShooterPos, D, Color.white);
            preview = Disc(PreviewPos, 64f, Color.white);
            // curved pink swap arrows around the next bubble
            for (var i = 0; i < 2; i++)
            {
                var arc = Kit.Ring(Field, SwapPink, PreviewPos, 110f);
                arc.type = Image.Type.Filled;
                arc.fillMethod = Image.FillMethod.Radial360;
                arc.fillAmount = 0.28f;
                arc.SetRot(i == 0 ? 40f : 220f);
            }
            // shots left in a blue pill
            var pill = Box(PillPos, new Vector2(120f, 96f), Pill);
            pillCount = Ui.Label(pill.transform, "", 56, Theme.Text, new Vector2(0f, 8f), new Vector2(120f, 70f), bold: true);
            Ui.Label(pill.transform, "SHOTS", 20, Theme.Text.Alpha(0.85f), new Vector2(0f, -32f), new Vector2(120f, 26f), bold: true);
        }

        /// <summary>A bar under the score that fills with the score, with a star at each mark.</summary>
        void BuildMeter()
        {
            var y = -235f;
            Ui.Box(HudRoot, Theme.Hex("1B1640").Alpha(0.55f), new Vector2(0f, y), new Vector2(MeterWidth + 16f, 34f), Ui.Top);
            meterFill = Ui.Box(HudRoot, Theme.Coin, new Vector2(-MeterWidth * 0.5f, y), new Vector2(0f, 22f), Ui.Top);
            meterFill.rectTransform.pivot = new Vector2(0f, 0.5f);
            var top = marks[2] * 1.12f;
            for (var i = 0; i < 3; i++)
            {
                var star = Ui.Box(HudRoot, Theme.Hex("6B6585"), new Vector2(-MeterWidth * 0.5f + MeterWidth * marks[i] / top, y), new Vector2(56f, 56f), Ui.Top, false);
                star.sprite = Tapzy.UI.Shapes.Star;
                meterStars[i] = star;
            }
        }

        /// <summary>Hangs up a level's board.</summary>
        void BuildLevel(LevelPlan plan)
        {
            colours.Clear();
            colours.AddRange(plan.colours);
            foreach (var cells in plan.rows)
            {
                var row = new Bubble[Cols];
                for (var c = 0; c < Cols; c++)
                    if (cells[c] != LevelPlan.Empty) row[c] = MakeBubble(cells[c], Vector2.zero);
                rows.Add(row);
            }
            shotLimit = plan.shotLimit;
            plan.marks.CopyTo(marks, 0);
            Refresh();
        }

        Bubble MakeBubble(int colour, Vector2 pos)
        {
            var b = new Bubble { color = colour, img = Disc(pos, D - 4f, Color.white) };
            Decorate(b.img, colour);
            return b;
        }

        /// <summary>Colours a bubble image (a glossy ball), and cracks the stones.</summary>
        void Decorate(Image img, int colour)
        {
            for (var i = img.transform.childCount - 1; i >= 0; i--) Destroy(img.transform.GetChild(i).gameObject);
            img.sprite = Tapzy.UI.Shapes.Ball;
            var size = img.rectTransform.sizeDelta.x / (D - 4f); // details scale with the bubble (the preview)
            if (colour == Stone)
            {
                img.color = Theme.Hex("8C9099");
                Ui.Box(img.transform, Theme.Hex("5E626B"), new Vector2(-6f, 4f) * size, new Vector2(30f, 5f) * size, null, false).SetRot(30f);
                Ui.Box(img.transform, Theme.Hex("5E626B"), new Vector2(10f, -12f) * size, new Vector2(22f, 5f) * size, null, false).SetRot(-40f);
            }
            else
            {
                img.color = palette[colour];
                Looks.BubbleRim(bubbleLook, img.transform, (D - 4f) * size);
            }
            // the gloss: untinted white highlights on top (a tint can only darken the ball sprite)
            Kit.Dot(img.transform, Color.white.Alpha(0.4f), new Vector2(-17f, 19f) * size, 36f * size).raycastTarget = false;
            Kit.Dot(img.transform, Color.white.Alpha(0.85f), new Vector2(-21f, 24f) * size, 14f * size).raycastTarget = false;
        }

        int PickColour()
        {
            var present = new List<int>();
            foreach (var row in rows)
                foreach (var b in row)
                    if (b != null && b.color != Stone && !present.Contains(b.color)) present.Add(b.color);
            return present.Count > 0 ? present[Rand(0, present.Count)] : colours[Rand(0, colours.Count)];
        }

        bool InGrid(int colour)
        {
            foreach (var row in rows)
                foreach (var b in row)
                    if (b != null && b.color == colour) return true;
            return false;
        }

        void ShowShooter()
        {
            Decorate(shooter, current);
            Decorate(preview, next);
        }

        void ShowInfo()
        {
            pillCount.text = ShotsLeft.ToString();
            pillCount.color = ShotsLeft <= 3 ? Theme.Hex("FFD54A") : Theme.Text;
        }

        // ----- tick -----

        protected override void OnTick(float dt)
        {
            TickPops(dt);
            TickFalling(dt);
            TickRockets(dt);
            TickDangerLine(dt);
            reload = Mathf.Min(1f, reload + dt * 6f);
            shooter.SetScale(Mathf.Lerp(0.4f, 1f, reload));

            if (ending != Ending.None)
            {
                HideAim();
                TickEnding(dt);
                return;
            }
            if (flying)
            {
                HideAim();
                StepFlight(dt);
                return;
            }

            // a tap on the shooter or the next bubble swaps them
            if (PointerDown && (Vector2.Distance(PointerDownPos, PreviewPos) < 90f || Vector2.Distance(PointerDownPos, ShooterPos) < 90f))
            {
                swapPress = true;
                (current, next) = (next, current);
                ShowShooter();
                preview.SetScale(1.3f);
                shooter.SetScale(0.7f);
                Sfx.Play(Cue.Swish, 0.5f, 1.3f);
                Haptics.Light();
            }
            preview.SetScale(Mathf.MoveTowards(preview.transform.localScale.x, 1f, dt * 3f));

            var aiming = !swapPress && PointerHeld && PointerPos.y > AimMinY;
            if (aiming) DrawAim(AimDir(PointerPos));
            else if (devAim != Vector2.zero) DrawAim(devAim);
            else HideAim();
            if (PointerUp)
            {
                if (!swapPress && PointerPos.y > AimMinY)
                {
                    Learned();
                    Fire(AimDir(PointerPos));
                }
                swapPress = false;
            }
        }

        protected override bool Teach(out Lesson lesson)
        {
            lesson = new Lesson
            {
                move = HandMove.Drag, from = ShooterPos + new Vector2(150f, 230f), to = ShooterPos + new Vector2(-190f, 560f),
                line = "Drag to aim, let go to shoot", at = ShooterPos + new Vector2(0f, 670f)
            };
            return ending == Ending.None && !flying && reload >= 1f;
        }

        static Vector2 AimDir(Vector2 pointer)
        {
            var v = pointer - ShooterPos;
            var angle = Mathf.Clamp(Mathf.Atan2(v.y, v.x) * Mathf.Rad2Deg, 12f, 168f) * Mathf.Deg2Rad;
            return new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
        }

        /// <summary>
        /// The aim: a dotted line in the bubble's colour (one wall bounce shown), an orange arrow at the
        /// shooter, and a white ring on the cell the bubble will settle in.
        /// </summary>
        void DrawAim(Vector2 dir)
        {
            var p = ShooterPos;
            var d = dir;
            var stopped = false;
            var bounces = 0;
            var tint = palette[current];
            var end = p;
            for (var i = 0; i < AimDots; i++)
            {
                if (!stopped)
                {
                    p += d * 48f;
                    if (Mathf.Abs(p.x) > WallX)
                    {
                        bounces++;
                        if (bounces > 1) stopped = true;
                        p.x = Mathf.Sign(p.x) * (2f * WallX - Mathf.Abs(p.x));
                        d.x = -d.x;
                    }
                    if (p.y >= CeilY - R || Touches(p)) stopped = true;
                    if (!stopped) end = p;
                }
                dots[i].Show(!stopped && i > 0);
                dots[i].SetPos(p);
                dots[i].color = Color.Lerp(tint, Color.white, 0.15f).Alpha(0.95f - 0.45f * i / AimDots);
            }

            var cell = bounces <= 1 ? FreeCellNear(p) : new Vector2Int(-1, -1);
            targetRing.Show(cell.x >= 0);
            if (cell.x >= 0) targetRing.SetPos(CellPos(cell.x, cell.y));

            arrow.Show(true);
            arrow.SetRot(Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg - 90f);
        }

        void HideAim()
        {
            foreach (var d in dots) d.Show(false);
            targetRing.Show(false);
            arrow.Show(false);
        }

        // ----- shooting -----

        void Fire(Vector2 dir)
        {
            flying = true;
            flightColor = current;
            flightDir = dir;
            flightPos = ShooterPos;
            flightImg = Disc(flightPos, D - 4f, Color.white);
            Decorate(flightImg, flightColor);
            Sfx.Play(Cue.Whoosh, 0.5f, 1.5f);
            Haptics.Light();
            devAim = Vector2.zero;

            current = next;
            next = PickColour();
            reload = 0f;
            ShowShooter();
        }

        void StepFlight(float dt)
        {
            var remaining = Speed * dt;
            while (remaining > 0f && flying)
            {
                var s = Mathf.Min(remaining, 20f); // small steps so it can never tunnel through a bubble
                remaining -= s;
                flightPos += flightDir * s;
                if (flightPos.x > WallX) { flightPos.x = 2f * WallX - flightPos.x; flightDir.x = -flightDir.x; Sfx.Play(Cue.Tick, 0.4f, 1.6f); Haptics.Tick(); }
                else if (flightPos.x < -WallX) { flightPos.x = -2f * WallX - flightPos.x; flightDir.x = -flightDir.x; Sfx.Play(Cue.Tick, 0.4f, 1.6f); Haptics.Tick(); }
                if (flightPos.y >= CeilY - R || Touches(flightPos)) Land();
            }
            if (flying) flightImg.SetPos(flightPos);
        }

        bool Touches(Vector2 p)
        {
            var limit = D * 0.9f * D * 0.9f;
            foreach (var row in rows)
                foreach (var b in row)
                    if (b != null && (b.img.GetPos() - p).sqrMagnitude < limit) return true;
            return false;
        }

        /// <summary>The free cell, touching the ceiling or a bubble, nearest to where a shot stops. (-1,-1) if none.</summary>
        Vector2Int FreeCellNear(Vector2 at)
        {
            var r0 = Mathf.RoundToInt((CeilY - R - at.y) / RowH);
            var best = new Vector2Int(-1, -1);
            var bestD = float.MaxValue;
            for (var r = Mathf.Max(0, r0 - 2); r <= r0 + 2; r++)
            for (var c = 0; c < ColsIn(r); c++)
            {
                if (Get(r, c) != null || !Attached(r, c)) continue;
                var d = (CellPos(r, c) - at).sqrMagnitude;
                if (d < bestD) { bestD = d; best = new Vector2Int(r, c); }
            }
            return best;
        }

        void Land()
        {
            flying = false;
            var best = FreeCellNear(flightPos);
            if (best.x < 0) // no free cell nearby; cannot normally happen
            {
                Destroy(flightImg.gameObject);
                AfterShot(false);
                return;
            }

            EnsureRow(best.x);
            rows[best.x][best.y] = new Bubble { img = flightImg, color = flightColor };
            flightImg.SetPos(CellPos(best.x, best.y));
            Resolve(best.x, best.y);
        }

        void Resolve(int r, int c)
        {
            var group = Group(r, c, rows[r][c].color);
            var any = group.Count >= 3;
            if (any) PopCells(group, CellPos(r, c));
            AfterShot(any);
        }

        /// <summary>Pops these cells in sequence outwards from <paramref name="at"/>, then drops everything left hanging.</summary>
        void PopCells(List<Vector2Int> popped, Vector2 at)
        {
            popped.Sort((a, b) => (CellPos(a.x, a.y) - at).sqrMagnitude.CompareTo((CellPos(b.x, b.y) - at).sqrMagnitude));
            var step = 0;
            foreach (var g in popped)
            {
                var b = rows[g.x][g.y];
                rows[g.x][g.y] = null;
                popQueue.Add(new PendingPop { img = b.img, delay = step * PopGap, step = step, color = palette[b.color] });
                step++;
            }
            Score += step * 10;
            var popAt = new Vector2(Mathf.Clamp(at.x, -380f, 380f), at.y + 40f);
            Pop("+" + step * 10, popAt, Theme.Text, 60);

            var loose = Loose();
            var shown = 0;
            foreach (var g in loose)
            {
                var b = rows[g.x][g.y];
                rows[g.x][g.y] = null;
                falling.Add(new Falling { img = b.img, vel = new Vector2(Rand(-160f, 160f), Rand(120f, 360f)) });
                if (shown++ < 10) Pop("20", b.img.GetPos(), Theme.Hex("FFE27A"), 40, 0.6f); // each dropped bubble shows its points
            }
            if (loose.Count > 0) Score += loose.Count * 20;
            if (loose.Count >= 10)
            {
                Say("Avalanche!", new Vector2(0f, 260f), Theme.Flame, 110, 1f);
                Sfx.Play(Cue.Rumble, 0.8f, 1.2f);
                HitStop(0.07f);
                Shake(20f, 0.35f);
                Haptics.Strong();
            }
            var total = step + loose.Count;
            if (total >= 8) Praise(Mathf.Min((total - 8) / 5, 4), new Vector2(0f, 120f));
            else Haptics.Light();
            TrimRows();
            if (step >= 6) Sfx.Play(Cue.Jingle, 0.75f);
            UpdateMeter();
        }

        void AfterShot(bool popped)
        {
            shots++;

            if (popped)
            {
                combo++;
                if (combo >= 2)
                {
                    ShowCombo(combo, "COMBO ");
                    Haptics.Ramp(combo);
                }
            }
            else
            {
                Sfx.Play(Cue.Pop, 0.5f, 0.65f); // it settles with a soft plop
                Haptics.Light();
                if (combo >= 2) BreakCombo();
                combo = 0;
            }

            if (rows.Count == 0)
            {
                LevelCleared();
                return;
            }

            ShowInfo();
            if (CheckDanger()) return;
            if (ShotsLeft <= 0)
            {
                Say("Out of shots!", new Vector2(0f, 100f), Theme.Bad, 96, 1.1f, true);
                EndRound();
                return;
            }
            if (ShotsLeft == 3) Toast("3 shots left!", -470f, 1.4f);
            if (!InGrid(current)) current = PickColour();
            if (!InGrid(next)) next = PickColour();
            ShowShooter();
        }

        List<Vector2Int> Group(int r, int c, int colour)
        {
            var seen = new HashSet<Vector2Int> { new Vector2Int(r, c) };
            var list = new List<Vector2Int> { new Vector2Int(r, c) };
            for (var i = 0; i < list.Count; i++)
                foreach (var n in Neighbours(list[i].x, list[i].y))
                {
                    var b = Get(n.x, n.y);
                    if (b != null && b.color == colour && seen.Add(n)) list.Add(n);
                }
            return list;
        }

        // Everything not reachable from the ceiling row.
        List<Vector2Int> Loose()
        {
            var seen = new HashSet<Vector2Int>();
            var list = new List<Vector2Int>();
            if (rows.Count > 0)
                for (var c = 0; c < ColsIn(0); c++)
                    if (rows[0][c] != null && seen.Add(new Vector2Int(0, c))) list.Add(new Vector2Int(0, c));
            for (var i = 0; i < list.Count; i++)
                foreach (var n in Neighbours(list[i].x, list[i].y))
                    if (Get(n.x, n.y) != null && seen.Add(n)) list.Add(n);

            var loose = new List<Vector2Int>();
            for (var r = 0; r < rows.Count; r++)
            for (var c = 0; c < ColsIn(r); c++)
                if (rows[r][c] != null && !seen.Contains(new Vector2Int(r, c))) loose.Add(new Vector2Int(r, c));
            return loose;
        }

        void TickPops(float dt)
        {
            for (var i = popQueue.Count - 1; i >= 0; i--)
            {
                var p = popQueue[i];
                p.delay -= dt;
                if (p.delay > 0f)
                {
                    p.img.SetScale(1f + 0.1f * Mathf.Sin(p.delay * 60f)); // a little squish before it goes
                    continue;
                }
                popQueue.RemoveAt(i);
                Burst(p.img.GetPos(), p.color, 7, 420f, 20f, 0.4f);
                Sfx.Rise(p.step, 392f, 0.045f, 0.18f);
                Sfx.Play(Cue.Pop, 0.45f, 1f + 0.04f * Mathf.Min(p.step, 20));
                Destroy(p.img.gameObject);
            }
        }

        /// <summary>Loose bubbles fall with gravity and drop off the bottom with a chime each.</summary>
        void TickFalling(float dt)
        {
            for (var i = falling.Count - 1; i >= 0; i--)
            {
                var f = falling[i];
                f.age += dt;
                f.vel.y -= 3000f * dt;
                var pos = f.img.GetPos() + f.vel * dt;
                f.img.SetPos(pos);
                f.img.SetRot(f.age * 200f * Mathf.Sign(f.vel.x));
                if (pos.y < -1020f || f.age > 2.5f)
                {
                    Sfx.Rise(i % 16, 880f, 0.04f, 0.1f);
                    Haptics.Tick();
                    Destroy(f.img.gameObject);
                    falling.RemoveAt(i);
                }
            }
        }

        // ----- pressure -----

        int LowestRow()
        {
            for (var r = rows.Count - 1; r >= 0; r--)
                foreach (var b in rows[r])
                    if (b != null) return r;
            return -1;
        }

        /// <summary>The danger line flashes while bubbles are within two rows of it.</summary>
        void TickDangerLine(float dt)
        {
            var close = LowestRow() >= DangerRow - 2;
            dangerFlash = close ? dangerFlash + dt : 0f;
            var a = close ? 0.45f + 0.45f * Mathf.Abs(Mathf.Sin(dangerFlash * 8f)) : 0.25f;
            dangerLine.color = Theme.Bad.Alpha(a);
            dangerLine.SetSize(1080f, close ? 10f : 6f);
            heartLeft -= dt;
            if (close && ending == Ending.None && heartLeft <= 0f)
            {
                Sfx.Play(Cue.Heartbeat, 0.6f, 1.05f, false);
                heartLeft = 0.8f;
            }
        }

        bool CheckDanger()
        {
            if (LowestRow() < DangerRow) return false; // the round's own fail sound follows
            EndRound();
            return true;
        }

        /// <summary>The revive: the lowest three rows fall away if they are near the line, and five more shots.</summary>
        protected override void OnContinue()
        {
            if (LowestRow() >= DangerRow - 3)
            {
                var lowest = LowestRow();
                for (var r = lowest; r > lowest - 3 && r >= 1; r--)
                for (var c = 0; c < ColsIn(r); c++)
                {
                    var b = rows[r][c];
                    if (b == null) continue;
                    rows[r][c] = null;
                    falling.Add(new Falling { img = b.img, vel = new Vector2(Rand(-160f, 160f), Rand(120f, 360f)) });
                }
                foreach (var g in Loose())
                {
                    var b = rows[g.x][g.y];
                    rows[g.x][g.y] = null;
                    falling.Add(new Falling { img = b.img, vel = new Vector2(Rand(-160f, 160f), Rand(120f, 360f)) });
                }
                TrimRows();
            }
            shotLimit += ReviveShots;
            Pop("+" + ReviveShots + " shots", PillPos + new Vector2(0f, 120f), Theme.Good, 64, 1.2f);
            ShowInfo();
            if (!InGrid(current)) current = PickColour();
            if (!InGrid(next)) next = PickColour();
            ShowShooter();
            if (rows.Count == 0) LevelCleared();
        }

        // ----- the star bar -----

        void UpdateMeter()
        {
            var top = marks[2] * 1.12f;
            meterFill.SetSize(MeterWidth * Mathf.Clamp01(Score / top), 22f);
            while (meterLit < 3 && Score >= marks[meterLit])
            {
                meterStars[meterLit].color = Theme.Coin;
                meterStars[meterLit].SetScale(1.4f);
                StartCoroutine(Settle(meterStars[meterLit]));
                Sfx.Rise(new[] { 0, 4, 7 }[meterLit], 660f, 0.12f, 0.25f);
                Burst(WorldOfHud(meterStars[meterLit]), Theme.Coin, 10, 420f, 16f, 0.5f);
                meterLit++;
            }
        }

        /// <summary>Where a HUD element sits, in Field coordinates.</summary>
        Vector2 WorldOfHud(Component c)
        {
            RectTransformUtility.ScreenPointToLocalPointInRectangle(Field, RectTransformUtility.WorldToScreenPoint(null, c.transform.position), null, out var local);
            return local;
        }

        static System.Collections.IEnumerator Settle(Image img)
        {
            while (img != null && img.transform.localScale.x > 1f)
            {
                img.SetScale(Mathf.MoveTowards(img.transform.localScale.x, 1f, Time.deltaTime * 2f));
                yield return null;
            }
        }

        // ----- level end -----

        void LevelCleared()
        {
            ending = Ending.Perfect;
            endTimer = 1.4f;
            HideAim();
            Score += ClearBonus;
            UpdateMeter();
            Banner("PERFECT CLEAR!", BannerKind.Gold, "+" + ClearBonus, 160f, 1.0f);
            var star = Box(new Vector2(0f, 420f), new Vector2(260f, 260f), Theme.Coin, false);
            star.sprite = Tapzy.UI.Shapes.Star;
            star.SetScale(0.1f);
            StartCoroutine(BigStar(star));
            Flash(Theme.Coin, 0.3f);
        }

        System.Collections.IEnumerator BigStar(Image star)
        {
            var t = 0f;
            while (t < 1.4f && star != null)
            {
                t += Time.deltaTime;
                var grow = Mathf.Clamp01(t / 0.25f);
                star.SetScale(Mathf.Lerp(0.1f, 1f, grow) * (1f + 0.06f * Mathf.Sin(t * 10f)));
                star.SetRot(t * 40f);
                star.color = Theme.Coin.Alpha(t > 1.1f ? (1.4f - t) / 0.3f : 1f);
                yield return null;
            }
            if (star != null) Destroy(star.gameObject);
        }

        void TickEnding(float dt)
        {
            endTimer -= dt;
            switch (ending)
            {
                case Ending.Perfect:
                    if (endTimer > 0f) return;
                    launchesLeft = ShotsLeft;
                    ending = Ending.Launch;
                    launchGap = 0f;
                    if (launchesLeft > 0)
                        skipLabel = Label("Tap to skip", new Vector2(0f, -470f), 52, Theme.Text, 700f);
                    break;
                case Ending.Launch:
                    if (PointerDown && launchesLeft > 0)
                    {
                        // skip: the rest of the bonus lands at once
                        Score += launchesLeft * ShotBonus;
                        Pop("+" + (launchesLeft * ShotBonus).ToString("N0"), new Vector2(0f, 300f), Theme.Coin, 96, 1f);
                        Sfx.Play(Cue.Coin, 0.8f);
                        launchesLeft = 0;
                        shots = shotLimit;
                        ShowInfo();
                        UpdateMeter();
                    }
                    launchGap -= dt;
                    if (launchesLeft > 0 && launchGap <= 0f)
                    {
                        launchGap = 0.09f;
                        LaunchOne();
                    }
                    if (launchesLeft == 0 && rockets.Count == 0)
                    {
                        if (skipLabel != null) Destroy(skipLabel.gameObject);
                        ShowCard();
                    }
                    break;
                case Ending.Card:
                    if (endTimer > 0f && !(PointerDown && endTimer < 1.6f)) return;
                    EndRound(true);
                    break;
            }
        }

        /// <summary>One unused shot flies up off the top for the bonus.</summary>
        void LaunchOne()
        {
            launchesLeft--;
            shots++;
            ShowInfo();
            var img = Disc(ShooterPos, D - 10f, Color.white);
            Decorate(img, colours[Rand(0, colours.Count)]);
            var angle = Rand(70f, 110f) * Mathf.Deg2Rad;
            rockets.Add(new Rocket { img = img, vel = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * 2600f });
            Score += ShotBonus;
            UpdateMeter();
            Sfx.Rise(Mathf.Min(ShotLimitSoFar(), 20), 523f, 0.04f, 0.16f);
            Haptics.Tick();
        }

        int ShotLimitSoFar() => shotLimit - ShotsLeft;

        void TickRockets(float dt)
        {
            for (var i = rockets.Count - 1; i >= 0; i--)
            {
                var k = rockets[i];
                var pos = k.img.GetPos() + k.vel * dt;
                k.img.SetPos(pos);
                if (pos.y < 820f) continue;
                Pop("+" + ShotBonus, new Vector2(Mathf.Clamp(pos.x, -400f, 400f), 700f), Theme.Palette[i % Theme.Palette.Length], 56, 0.6f);
                Burst(new Vector2(pos.x, 760f), k.img.color, 8, 420f, 18f, 0.4f);
                Destroy(k.img.gameObject);
                rockets.RemoveAt(i);
            }
        }

        /// <summary>The level card: the stars earned and the score.</summary>
        void ShowCard()
        {
            ending = Ending.Card;
            endTimer = 3.2f;
            stars = meterLit;
            for (var i = 0; i < 3; i++) if (Score >= marks[i]) stars = Mathf.Max(stars, i + 1);
            stars = Mathf.Clamp(stars, 1, 3);
            Tier = stars - 1;

            // on its own layer over the Field: the Field is 1920 high and would leave bright bands on taller phones
            var layer = Ui.Fill(Field.parent, "LevelCard");
            layer.SetSiblingIndex(Field.GetSiblingIndex() + 1);
            var dim = layer.gameObject.AddComponent<Image>();
            dim.color = Color.black.Alpha(0.45f);
            dim.raycastTarget = false;
            var card = Ui.Box(Ui.Node(layer, "Card", Vector2.zero, new Vector2(Ui.W, Ui.H)), Theme.Hex("FFF4DE"), new Vector2(0f, 160f), new Vector2(820f, 640f));
            Ui.Box(card.transform, Theme.Hex("2F5FD0"), new Vector2(0f, 250f), new Vector2(820f, 140f));
            Ui.Label(card.transform, "Level clear!", 84, Theme.Text, new Vector2(0f, 250f), new Vector2(800f, 120f), bold: true);
            for (var i = 0; i < 3; i++)
            {
                var star = Ui.Box(card.transform, i < stars ? Theme.Coin : Theme.Hex("D8CDB8"), new Vector2(-220f + i * 220f, i == 1 ? 70f : 40f), Vector2.one * 190f, null, false);
                star.sprite = Art.Get("bubble_star") ?? Tapzy.UI.Shapes.Star;
                star.SetScale(0f);
                StartCoroutine(StarIn(star, 0.25f + i * 0.3f, i < stars ? i : -1));
            }
            Ui.Label(card.transform, "Score: " + Score.ToString("N0"), 64, Theme.Hex("3A2A1A"), new Vector2(0f, -110f), new Vector2(800f, 90f), bold: true);
            Ui.Label(card.transform, stars == 3 ? "All three stars!" : "Save more shots for more stars", 44, Theme.Hex("7A6A55"), new Vector2(0f, -210f), new Vector2(800f, 70f));
            Sfx.Play(Cue.Jingle, 0.85f);
            Haptics.Celebrate();
        }

        /// <summary>Stars fly in one at a time, each a step up a chord.</summary>
        System.Collections.IEnumerator StarIn(Image star, float delay, int note)
        {
            yield return new WaitForSeconds(delay);
            var t = 0f;
            if (note >= 0)
            {
                Sfx.Rise(new[] { 0, 4, 7 }[note], 523f, 0.18f, 0.3f);
                Sfx.Play(Cue.Glass, 0.8f, 1f + 0.15f * note, false); // each star rings a step higher
                Haptics.Light();
                if (star != null) Burst(WorldOfHud(star), Theme.Coin, 10, 500f, 20f, 0.5f);
            }
            while (t < 0.25f && star != null)
            {
                t += Time.deltaTime;
                star.SetScale(Mathf.Lerp(0f, 1.15f, t / 0.25f));
                yield return null;
            }
            if (star != null) star.SetScale(1f);
        }

        /// <summary>Screenshot tool only (DevCapture): the board vanishes with shots to spare, so the level ending plays.</summary>
        void DevFinish()
        {
            foreach (var row in rows)
                foreach (var b in row)
                    if (b != null) Destroy(b.img.gameObject);
            rows.Clear();
            devAim = Vector2.zero;
            Score += BubbleCount() + marks[0] - ClearBonus;
            LevelCleared();
        }

        /// <summary>Screenshot tool only (DevCapture): an aim line drawn.</summary>
        void DevShowcase()
        {
            devAim = new Vector2(0.45f, 0.89f).normalized;
        }
    }
}
