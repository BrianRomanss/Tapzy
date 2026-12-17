using System.Collections.Generic;
using Tapzy.GameKit;
using Tapzy.UI;
using UnityEngine;
using UnityEngine.UI;

namespace Tapzy.Games.BubbleBurst
{
    /// <summary>
    /// Bubble Pop: aim and shoot; groups of 3 or more of one colour pop and whatever hangs loose falls.
    /// The ceiling comes down one row every 6 shots; a bubble past the danger line ends the round.
    ///
    /// Levels (60 at launch, 1 to 3 stars): clear the board. Stars by shots used against the level's
    /// par; 2 stars pay 1 diamond, 3 stars pay 2 (the round's own win, <see cref="MiniGameBase.OwnWin"/>).
    /// Endless: new rows keep coming for the leaderboard; diamonds at 600 and 1,500 points.
    ///
    /// Special bubbles, earned by combos (pops on consecutive shots), never sold: bomb (clears a
    /// radius), rainbow (matches any colour), lightning (clears its row).
    ///
    /// Score: 10 per popped bubble, 20 per dropped one, 500 for clearing a level plus 50 per shot under par.
    /// </summary>
    [MiniGame("bubble_burst", "Bubble Pop", Kind = "Arcade", Colour = "B04AE0", Order = 2, DiamondLimit = 5, Target1 = 600, Target2 = 1500,
        Variants = "Levels,Endless", MaxScorePerSecond = 200f, ScoreBase = 2500f, MinDuration = 5f, MissionScore = 600)]
    public class BubbleBurstGame : MiniGameBase
    {
        /// <summary>Bubble colours from the Bubbles skin: same six hues, restyled.</summary>
        Color[] palette = Theme.Palette;

        static Color[] Hexes(params string[] hex) => System.Array.ConvertAll(hex, Theme.Hex);

        public const int LevelCount = 60;
        const string LevelKey = "tapzy_bubble_level";

        const int Cols = 10;               // even rows; odd (shifted) rows hold Cols - 1
        const int DangerRow = 14;          // a bubble this low crosses the danger line
        const float D = 100f, R = 50f;
        const float RowH = 87f;
        const float CeilY = 740f;
        const float DangerY = -560f;
        const float ShooterY = -780f;
        const float AimMinY = -700f;
        const float Speed = 2400f;
        const float WallX = 540f - R;
        const int ShotsPerDrop = 6;
        const int AimDots = 34;
        const float PopGap = 0.035f;
        static readonly Vector2 JarPos = new Vector2(390f, -830f);
        static readonly Vector2 PreviewPos = new Vector2(-170f, ShooterY - 10f);

        const int Bomb = -2, Rainbow = -3, Lightning = -4; // special "colours"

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

        readonly List<Bubble[]> rows = new List<Bubble[]>(); // rows[0] hangs from the ceiling
        readonly List<Falling> falling = new List<Falling>();
        readonly List<PendingPop> popQueue = new List<PendingPop>();
        readonly List<Image> dots = new List<Image>();
        readonly List<Image> shotPips = new List<Image>();
        readonly List<int> colours = new List<int>();        // palette indices used this round

        bool levels;
        int level, par;
        int parity;                  // flips every time a row is pushed in at the top, keeps the zig-zag stable
        int ceilingDrop;             // Levels: rows the ceiling has come down
        int shots, shotsSinceDrop, current, next, combo, jarCount;
        float slide, reload = 1f, dangerFlash, heartLeft;
        bool swapPress, ending;
        float endTimer;
        int stars;
        Image shooter, preview, ceiling, dangerLine, jar;
        Text info;

        bool flying;
        Image flightImg;
        Vector2 flightPos, flightDir;
        int flightColor;

        protected override string Hint => "Drag to aim, release. Tap to swap.";

        // ----- grid maths -----

        bool Shifted(int r) => ((r + parity) & 1) == 1;
        int ColsIn(int r) => Shifted(r) ? Cols - 1 : Cols;
        float Top => CeilY - ceilingDrop * RowH;

        Vector2 CellPos(int r, int c) => new Vector2((Shifted(r) ? -400f : -450f) + c * D, Top - R - r * RowH);

        Bubble Get(int r, int c) => r < 0 || r >= rows.Count || c < 0 || c >= ColsIn(r) ? null : rows[r][c];

        // Row r shifted right sits between columns c and c + 1 of its neighbours; otherwise between c - 1 and c.
        Vector2Int[] Neighbours(int r, int c)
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
                if (rows[r][c] != null) rows[r][c].img.SetPos(CellPos(r, c) + new Vector2(0f, slide));
            ceiling.SetPos(0f, Top + 14f + slide);
        }

        int BubbleCount()
        {
            var n = 0;
            foreach (var row in rows)
                foreach (var b in row)
                    if (b != null) n++;
            return n;
        }

        // ----- setup -----

        protected override void OnStart()
        {
            // bubble skins restyle the six colours but keep each hue in its place (pink, blue, green,
            // yellow, purple, orange), so colour matching and the colour names never change
            palette = SkinOf("Bubbles") switch
            {
                "fruit_bubbles" => Hexes("E8304F", "3B5BDB", "8BD13A", "FFE03A", "7B3FA0", "FF8C1A"),
                "glass_bubbles" => Hexes("FF8FB5", "8FEAFF", "B5FF9A", "FFE98A", "CFAEFF", "FFC28A"),
                "planet_bubbles" => Hexes("D9467A", "2F80ED", "3FAE5A", "E8B93A", "7A4FD0", "E06A2C"),
                "candy_bubbles" => Hexes("FF6FB5", "6FD8FF", "8CF27A", "FFE66F", "C48CFF", "FFB36F"),
                "rainbow_bubbles" => Hexes("FF1F6B", "1FD1FF", "4DFF1F", "FFE600", "A64DFF", "FF7A00"),
                _ => Theme.Palette
            };
            levels = Variant == 0;
            OwnWin = levels;

            Box(new Vector2(0f, (CeilY + DangerY) * 0.5f - 20f), new Vector2(1080f, CeilY - DangerY + 40f), Theme.Panel.Alpha(0.5f), false);
            dangerLine = Box(new Vector2(0f, DangerY), new Vector2(1080f, 6f), Theme.Bad.Alpha(0.35f), false);
            ceiling = Box(new Vector2(0f, CeilY + 14f), new Vector2(1080f, 28f), Theme.Dark, false);

            for (var i = 0; i < AimDots; i++)
            {
                var dot = Disc(Vector2.zero, 16f, Color.white.Alpha(0.7f));
                dot.Show(false);
                dots.Add(dot);
            }
            for (var i = 0; i < ShotsPerDrop; i++)
                shotPips.Add(Disc(new Vector2(-480f + i * 30f, ShooterY - 10f), 20f, Theme.PanelLight));

            jar = Box(JarPos, new Vector2(190f, 120f), Theme.Inset);
            Ui.Label(jar.transform, "BONUS", 30, Theme.Coin, new Vector2(0f, -30f), new Vector2(190f, 40f), bold: true);
            info = Label("", new Vector2(0f, -900f), 34, Theme.TextDim, 1000f);

            if (levels)
            {
                level = Mathf.Clamp(PlayerPrefs.GetInt(LevelKey, 1), 1, LevelCount);
                BuildLevel(level);
            }
            else
            {
                PickColours(5, Rng);
                SpawnRows(6);
            }

            Disc(new Vector2(0f, ShooterY), 150f, Theme.Panel);
            shooter = Disc(new Vector2(0f, ShooterY), D, Color.white);
            preview = Disc(PreviewPos, 64f, Color.white);
            current = PickColour();
            next = PickColour();
            ShowShooter();
            ShowInfo();
        }

        void PickColours(int count, System.Random rng)
        {
            colours.Clear();
            var all = new List<int>();
            for (var i = 0; i < Theme.Palette.Length; i++) all.Add(i);
            while (colours.Count < count && all.Count > 0)
            {
                var k = rng.Next(all.Count);
                colours.Add(all[k]);
                all.RemoveAt(k);
            }
        }

        /// <summary>
        /// Level layouts come from the level number alone (not the round seed), so level 12 is the same
        /// board every time and for everyone. Harder levels have more rows, more colours and tighter pars.
        /// </summary>
        void BuildLevel(int n)
        {
            var rng = new System.Random(n * 7919 + 13);
            PickColours(Mathf.Min(6, 3 + n / 12), rng);
            var rowCount = Mathf.Min(10, 4 + n / 6);
            var pattern = n % 5;
            for (var r = 0; r < rowCount; r++)
            {
                var row = new Bubble[Cols];
                for (var c = 0; c < ColsIn(r); c++)
                {
                    bool keep;
                    switch (pattern)
                    {
                        case 1: keep = (r + c) % 4 != 3 || r == 0; break;                                // speckled gaps
                        case 2: keep = Mathf.Abs(c - (ColsIn(r) - 1) * 0.5f) <= rowCount - r + 1.5f; break; // hanging triangle
                        case 3: keep = r % 3 != 2 || c % 2 == 0 || r == 0; break;                         // shelves
                        case 4: keep = Mathf.Abs(c - 4.5f) > 1.2f || r < 2; break;                        // split curtains
                        default: keep = true; break;
                    }
                    if (!keep) continue;
                    // short runs of one colour, so a level reads as designed rather than noise
                    var colour = c > 0 && row[c - 1] != null && rng.NextDouble() < 0.45 ? row[c - 1].color : colours[rng.Next(colours.Count)];
                    row[c] = MakeBubble(colour, Vector2.zero);
                }
                rows.Add(row);
            }
            // anything that does not reach the ceiling would fall at once: drop it from the design
            foreach (var cell in Loose())
            {
                Destroy(rows[cell.x][cell.y].img.gameObject);
                rows[cell.x][cell.y] = null;
            }
            TrimRows();
            par = Mathf.Max(8, Mathf.RoundToInt(BubbleCount() / (2.6f + n * 0.01f)));
            Refresh();
        }

        Bubble[] NewRow(int r)
        {
            var row = new Bubble[Cols];
            for (var c = 0; c < ColsIn(r); c++) row[c] = MakeBubble(colours[Rand(0, colours.Count)], Vector2.zero);
            return row;
        }

        Bubble MakeBubble(int colour, Vector2 pos)
        {
            var b = new Bubble { color = colour, img = Disc(pos, D - 4f, Color.white) };
            Decorate(b.img, colour);
            return b;
        }

        /// <summary>Colours a bubble image, and marks specials so they read at a glance.</summary>
        void Decorate(Image img, int colour)
        {
            for (var i = img.transform.childCount - 1; i >= 0; i--) Destroy(img.transform.GetChild(i).gameObject);
            switch (colour)
            {
                case Bomb:
                    img.color = Theme.Dark;
                    Ui.Disc(img.transform, Theme.Bad, Vector2.zero, 44f);
                    Ui.Box(img.transform, Theme.Coin, new Vector2(18f, 38f), new Vector2(10f, 26f), null, false).SetRot(-30f); // fuse
                    break;
                case Rainbow:
                    img.color = Color.white;
                    for (var i = 0; i < 6; i++)
                    {
                        var a = i * Mathf.PI / 3f;
                        Ui.Disc(img.transform, palette[i], new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * 24f, 26f);
                    }
                    break;
                case Lightning:
                    img.color = Theme.Diamond;
                    Ui.Box(img.transform, Color.white, new Vector2(6f, 12f), new Vector2(12f, 40f), null, false).SetRot(-25f);
                    Ui.Box(img.transform, Color.white, new Vector2(-6f, -12f), new Vector2(12f, 40f), null, false).SetRot(-25f);
                    Ui.Box(img.transform, Color.white, Vector2.zero, new Vector2(30f, 10f), null, false);
                    break;
                default:
                    img.color = palette[colour];
                    Ui.Disc(img.transform, Color.white.Alpha(0.35f), new Vector2(-16f, 16f), 26f); // shine
                    break;
            }
        }

        static bool Special(int colour) => colour < 0;

        void SpawnRows(int count)
        {
            // rows are inserted at the top, so the layout stays parity-correct after each insert
            for (var i = 0; i < count; i++)
            {
                parity ^= 1;
                rows.Insert(0, NewRow(0));
            }
            Refresh();
        }

        int PickColour()
        {
            var present = new List<int>();
            foreach (var row in rows)
                foreach (var b in row)
                    if (b != null && !Special(b.color) && !present.Contains(b.color)) present.Add(b.color);
            return present.Count > 0 ? present[Rand(0, present.Count)] : colours[Rand(0, colours.Count)];
        }

        bool InGrid(int colour)
        {
            if (Special(colour)) return true;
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
            var left = ShotsPerDrop - shotsSinceDrop;
            info.text = levels
                ? "Level " + level + "   Shots " + shots + " / par " + par + "   Ceiling in " + left
                : "Endless   New row in " + left;
            for (var i = 0; i < shotPips.Count; i++) shotPips[i].color = i < shotsSinceDrop ? Theme.Flame : Theme.PanelLight;
        }

        // ----- tick -----

        protected override void OnTick(float dt)
        {
            TickPops(dt);
            TickFalling(dt);
            TickDangerLine(dt);
            if (slide > 0f)
            {
                slide = Mathf.Max(0f, slide - RowH * 6f * dt);
                Refresh();
            }
            reload = Mathf.Min(1f, reload + dt * 6f);
            shooter.SetScale(Mathf.Lerp(0.4f, 1f, reload));

            if (ending)
            {
                HideAim();
                endTimer -= dt;
                if (endTimer <= 0f) EndRound(true);
                return;
            }
            if (flying)
            {
                HideAim();
                StepFlight(dt);
                return;
            }

            // a tap on the shooter or the next bubble swaps them
            if (PointerDown && (Vector2.Distance(PointerDownPos, PreviewPos) < 90f || Vector2.Distance(PointerDownPos, new Vector2(0f, ShooterY)) < 90f))
            {
                swapPress = true;
                (current, next) = (next, current);
                ShowShooter();
                preview.SetScale(1.3f);
                Sfx.Play(Cue.Swish, 0.5f, 1.3f);
                Haptics.Light();
            }
            preview.SetScale(Mathf.MoveTowards(preview.transform.localScale.x, 1f, dt * 3f));

            var aiming = !swapPress && PointerHeld && PointerPos.y > AimMinY;
            if (aiming) DrawAim(AimDir(PointerPos));
            else HideAim();
            if (PointerUp)
            {
                if (!swapPress && PointerPos.y > AimMinY) Fire(AimDir(PointerPos));
                swapPress = false;
            }
        }

        static Vector2 AimDir(Vector2 pointer)
        {
            var v = pointer - new Vector2(0f, ShooterY);
            var angle = Mathf.Clamp(Mathf.Atan2(v.y, v.x) * Mathf.Rad2Deg, 12f, 168f) * Mathf.Deg2Rad;
            return new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
        }

        /// <summary>Dotted aim line that shows one wall bounce and stops there.</summary>
        void DrawAim(Vector2 dir)
        {
            var p = new Vector2(0f, ShooterY);
            var stopped = false;
            var bounces = 0;
            for (var i = 0; i < AimDots; i++)
            {
                if (!stopped)
                {
                    p += dir * 48f;
                    if (Mathf.Abs(p.x) > WallX)
                    {
                        bounces++;
                        if (bounces > 1) stopped = true;
                        p.x = Mathf.Sign(p.x) * (2f * WallX - Mathf.Abs(p.x));
                        dir.x = -dir.x;
                    }
                    if (p.y >= Top - R || Touches(p)) stopped = true;
                }
                dots[i].Show(!stopped);
                dots[i].SetPos(p);
                dots[i].color = Color.white.Alpha(0.75f - 0.4f * i / AimDots);
            }
        }

        void HideAim()
        {
            foreach (var d in dots) d.Show(false);
        }

        // ----- shooting -----

        void Fire(Vector2 dir)
        {
            flying = true;
            flightColor = current;
            flightDir = dir;
            flightPos = new Vector2(0f, ShooterY);
            flightImg = Disc(flightPos, D - 4f, Color.white);
            Decorate(flightImg, flightColor);
            Sfx.Play(Cue.Whoosh, 0.5f, 1.5f);
            Haptics.Light();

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
                if (flightPos.x > WallX) { flightPos.x = 2f * WallX - flightPos.x; flightDir.x = -flightDir.x; Sfx.Play(Cue.Tick, 0.4f, 1.6f); }
                else if (flightPos.x < -WallX) { flightPos.x = -2f * WallX - flightPos.x; flightDir.x = -flightDir.x; Sfx.Play(Cue.Tick, 0.4f, 1.6f); }
                if (flightPos.y >= Top - R || Touches(flightPos)) Land();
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

        void Land()
        {
            flying = false;
            // while a pushed row is still sliding in, bubbles are drawn `slide` above their cells
            var landed = flightPos - new Vector2(0f, slide);
            var r0 = Mathf.RoundToInt((Top - R - landed.y) / RowH);
            var best = new Vector2Int(-1, -1);
            var bestD = float.MaxValue;
            for (var r = Mathf.Max(0, r0 - 2); r <= r0 + 2; r++)
            for (var c = 0; c < ColsIn(r); c++)
            {
                if (Get(r, c) != null || !Attached(r, c)) continue;
                var d = (CellPos(r, c) - landed).sqrMagnitude;
                if (d < bestD) { bestD = d; best = new Vector2Int(r, c); }
            }

            if (best.x < 0) // no free cell nearby; cannot normally happen
            {
                Destroy(flightImg.gameObject);
                AfterShot(false);
                return;
            }

            EnsureRow(best.x);
            rows[best.x][best.y] = new Bubble { img = flightImg, color = flightColor };
            flightImg.SetPos(CellPos(best.x, best.y) + new Vector2(0f, slide));
            Resolve(best.x, best.y);
        }

        void Resolve(int r, int c)
        {
            var colour = rows[r][c].color;
            var at = CellPos(r, c);
            var popped = new List<Vector2Int>();

            if (colour == Bomb)
            {
                for (var rr = 0; rr < rows.Count; rr++)
                for (var cc = 0; cc < ColsIn(rr); cc++)
                    if (rows[rr][cc] != null && (CellPos(rr, cc) - at).sqrMagnitude <= (D * 1.75f) * (D * 1.75f))
                        popped.Add(new Vector2Int(rr, cc));
                Pop("BOOM!", at + new Vector2(0f, 60f), Theme.Flame, 84);
                Sfx.Play(Cue.Boom, 0.8f);
                Flash(Theme.Flame, 0.3f);
                Shake(18f, 0.3f);
                Haptics.Strong();
            }
            else if (colour == Lightning)
            {
                for (var cc = 0; cc < ColsIn(r); cc++)
                    if (rows[r][cc] != null) popped.Add(new Vector2Int(r, cc));
                Flash(Theme.Diamond, 0.3f);
                Pop("ZAP!", at + new Vector2(0f, 60f), Theme.Diamond, 84);
                Sfx.Play(Cue.Whoosh, 0.7f, 2.2f);
                Sfx.Play(Cue.Glass, 0.8f, 0.7f);
                Shake(8f, 0.2f);
                Haptics.Medium();
            }
            else if (colour == Rainbow)
            {
                // the rainbow joins every neighbouring colour; each group of 3+ that includes it pops
                var seen = new HashSet<int>();
                foreach (var n in Neighbours(r, c))
                {
                    var b = Get(n.x, n.y);
                    if (b == null || Special(b.color) || !seen.Add(b.color)) continue;
                    var group = Group(n.x, n.y, b.color);
                    if (group.Count + 1 >= 3) popped.AddRange(group);
                }
                if (popped.Count > 0) popped.Add(new Vector2Int(r, c));
                else
                {
                    rows[r][c].color = PickColour(); // nothing to join: it settles as a plain bubble
                    Decorate(rows[r][c].img, rows[r][c].color);
                }
            }
            else
            {
                var group = Group(r, c, colour);
                if (group.Count >= 3) popped.AddRange(group);
            }

            var any = popped.Count > 0;
            if (any)
            {
                // pop in sequence outwards from the landing spot, each a note higher
                popped.Sort((a, b) => (CellPos(a.x, a.y) - at).sqrMagnitude.CompareTo((CellPos(b.x, b.y) - at).sqrMagnitude));
                var unique = new HashSet<Vector2Int>();
                var step = 0;
                foreach (var g in popped)
                {
                    if (!unique.Add(g) || rows[g.x][g.y] == null) continue;
                    var b = rows[g.x][g.y];
                    rows[g.x][g.y] = null;
                    popQueue.Add(new PendingPop { img = b.img, delay = step * PopGap, step = step, color = b.color >= 0 ? palette[b.color] : Color.white });
                    step++;
                }
                Score += step * 10;

                var loose = Loose();
                foreach (var g in loose)
                {
                    var b = rows[g.x][g.y];
                    rows[g.x][g.y] = null;
                    falling.Add(new Falling { img = b.img, vel = new Vector2(Rand(-140f, 140f), Rand(100f, 320f)) });
                }
                if (loose.Count > 0)
                {
                    Score += loose.Count * 20;
                    Pop("+" + loose.Count * 20, new Vector2(Mathf.Clamp(at.x, -380f, 380f), at.y - 40f), Theme.Coin, 56);
                }
                if (loose.Count >= 10)
                {
                    Pop("Avalanche!", new Vector2(0f, 200f), Theme.Flame, 110);
                    Sfx.Play(Cue.Rumble, 0.8f, 1.2f);
                    HitStop(0.07f);
                    Shake(20f, 0.35f);
                    Haptics.Strong();
                }
                Pop("+" + step * 10, new Vector2(Mathf.Clamp(at.x, -380f, 380f), at.y + 40f), Theme.Text);
                TrimRows();
                if (step >= 6) Sfx.Play(Cue.Jingle, 0.75f);
                else Haptics.Light();
            }
            AfterShot(any);
        }

        void AfterShot(bool popped)
        {
            shots++;
            shotsSinceDrop++;

            if (popped)
            {
                combo++;
                if (combo >= 2) ShowCombo(combo);
                if (combo % 3 == 0)
                {
                    // combos earn a special bubble, loaded next
                    var kinds = new[] { Bomb, Rainbow, Lightning };
                    next = kinds[Rand(0, kinds.Length)];
                    Pop(next == Bomb ? "Bomb ready!" : next == Rainbow ? "Rainbow ready!" : "Lightning ready!", PreviewPos + new Vector2(120f, 110f), Theme.Coin, 52);
                    Sfx.Play(Cue.PowerUp, 0.8f);
                    Burst(PreviewPos, Theme.Coin, 12, 420f, 18f, 0.5f);
                    preview.SetScale(1.5f);
                    Haptics.Medium();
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
                if (levels)
                {
                    LevelCleared();
                    return;
                }
                Score += 200;
                Pop("CLEARED +200", new Vector2(0f, 300f), Theme.Good, 72);
                Sfx.Play(Cue.Win, 0.85f);
                Haptics.Strong();
                parity = 0;
                SpawnRows(5);
            }

            if (shotsSinceDrop >= ShotsPerDrop) DropCeiling();
            ShowInfo();
            if (CheckDanger()) return;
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

        /// <summary>Loose bubbles fall with gravity, bounce, and drop into the bonus jar with a chime each.</summary>
        void TickFalling(float dt)
        {
            for (var i = falling.Count - 1; i >= 0; i--)
            {
                var f = falling[i];
                f.age += dt;
                f.vel.y -= 3000f * dt;
                f.vel.x += (JarPos.x - f.img.GetPos().x) * 2.2f * dt; // drift towards the jar
                var pos = f.img.GetPos() + f.vel * dt;
                if (pos.y < -870f && f.vel.y < 0f && f.age < 1.2f && Mathf.Abs(pos.x - JarPos.x) > 110f)
                {
                    pos.y = -870f;
                    f.vel.y = -f.vel.y * 0.45f; // bounce off the floor
                }
                f.img.SetPos(pos);
                var inJar = Mathf.Abs(pos.x - JarPos.x) < 95f && pos.y < JarPos.y + 60f;
                if (inJar || f.age > 2.5f)
                {
                    if (inJar)
                    {
                        jarCount++;
                        Sfx.Rise(jarCount % 16, 880f, 0.05f, 0.15f);
                        jar.SetScale(1.12f);
                    }
                    Destroy(f.img.gameObject);
                    falling.RemoveAt(i);
                }
            }
            jar.SetScale(Mathf.MoveTowards(jar.transform.localScale.x, 1f, dt * 1.5f));
        }

        // ----- pressure -----

        /// <summary>Every 6 shots: Levels lower the ceiling a row; Endless pushes a new row in at the top.</summary>
        void DropCeiling()
        {
            shotsSinceDrop = 0;
            if (levels) ceilingDrop++;
            else
            {
                parity ^= 1; // old rows move down one row and must keep their horizontal shift
                rows.Insert(0, NewRow(0));
            }
            slide = RowH;
            Refresh();
            Shake(10f, 0.2f);
            Sfx.Play(Cue.Rumble, 0.6f);
            Sfx.Play(Cue.Thunk, 0.7f, 0.6f);
            Haptics.Medium();
        }

        int LowestRow()
        {
            for (var r = rows.Count - 1; r >= 0; r--)
                foreach (var b in rows[r])
                    if (b != null) return r + ceilingDrop;
            return -1;
        }

        /// <summary>The danger line flashes while bubbles are within two rows of it.</summary>
        void TickDangerLine(float dt)
        {
            var close = LowestRow() >= DangerRow - 2;
            dangerFlash = close ? dangerFlash + dt : 0f;
            var a = close ? 0.45f + 0.45f * Mathf.Abs(Mathf.Sin(dangerFlash * 8f)) : 0.35f;
            dangerLine.color = Theme.Bad.Alpha(a);
            dangerLine.SetSize(1080f, close ? 10f : 6f);
            heartLeft -= dt;
            if (close && !ending && heartLeft <= 0f)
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

        // ----- level end -----

        void LevelCleared()
        {
            stars = shots <= par ? 3 : shots <= Mathf.CeilToInt(par * 1.5f) ? 2 : 1;
            Tier = stars >= 3 ? 2 : stars == 2 ? 1 : 0;
            var bonus = 500 + Mathf.Max(0, par - shots) * 50;
            Score += bonus;
            PlayerPrefs.SetInt(LevelKey, Mathf.Min(LevelCount, level + 1));

            Box(new Vector2(0f, 220f), new Vector2(900f, 420f), Theme.Dark.Alpha(0.92f));
            Label("Level " + level + " clear!", new Vector2(0f, 360f), 80, Theme.Coin, 900f);
            Label("+" + bonus.ToString("N0"), new Vector2(0f, 70f), 56, Theme.Good, 900f);
            for (var i = 0; i < 3; i++)
            {
                var star = Box(new Vector2(-200f + i * 200f, 210f), new Vector2(130f, 130f), i < stars ? Theme.Coin : Theme.PanelLight);
                star.SetRot(45f);
                star.SetScale(0f);
                StartCoroutine(StarIn(star, 0.35f + i * 0.35f, i < stars ? i : -1));
            }
            ending = true;
            endTimer = 2.6f;
            HideAim();
            Flash(Theme.Good, 0.3f);
            Haptics.Strong();
            Sfx.Play(Cue.Jingle, 0.85f);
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
                Burst(star.GetPos(), Theme.Coin, 10, 500f, 20f, 0.5f);
            }
            while (t < 0.25f && star != null)
            {
                t += Time.deltaTime;
                star.SetScale(Mathf.Lerp(0f, 1.15f, t / 0.25f));
                yield return null;
            }
            if (star != null) star.SetScale(1f);
        }
    }
}
