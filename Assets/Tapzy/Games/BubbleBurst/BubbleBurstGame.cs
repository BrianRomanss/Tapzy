using System.Collections.Generic;
using Tapzy.GameKit;
using Tapzy.UI;
using UnityEngine;
using UnityEngine.UI;

namespace Tapzy.Games.BubbleBurst
{
    /// <summary>
    /// Bubble Pop: aim and shoot; groups of 3 or more of one colour pop and whatever hangs loose falls.
    ///
    /// Levels (60 at launch, 1 to 3 stars): clear the board within the level's shot limit. Grey stone
    /// bubbles on the side edges (level 3 on) never match: they only fall when cut loose. A clear calls
    /// "PERFECT CLEAR!", then fires every unused shot upward for a bonus, then shows the level card.
    /// Stars come from the star bar: one for the clear, two and three for scores past the bar's marks.
    /// 2 stars pay 1 diamond, 3 stars pay 2 (the round's own win, <see cref="MiniGameBase.OwnWin"/>).
    /// Out of shots ends the level (one revive: +5 shots).
    ///
    /// Endless: a new row is pushed in every 6 shots; a bubble past the danger line ends the round.
    /// Diamonds at 600 and 1,500 points.
    ///
    /// Boosters (look pass, Dec 2026), a tray of three, never sold: Bomb (clears a radius; the second
    /// one earned becomes a bigger hazard bomb), Rainbow (matches any colour), FireBall (burns straight
    /// through to the top). One of each per round; every third combo step earns another, marked FREE.
    ///
    /// Score: 10 per popped bubble, 20 per dropped one; a level clear adds 500 plus 100 per unused shot.
    /// </summary>
    [MiniGame("bubble_burst", "Bubble Pop", Kind = "Arcade", Colour = "B04AE0", Order = 2, DiamondLimit = 5, Target1 = 600, Target2 = 1500,
        Variants = "Levels,Endless", MaxScorePerSecond = 200f, ScoreBase = 2500f, MinDuration = 5f, MissionScore = 600)]
    public class BubbleBurstGame : MiniGameBase
    {
        /// <summary>The default bubbles: six glossy, saturated colours that read well on sand.</summary>
        static readonly Color[] Glossy = Hexes("E8364A", "2E6CE6", "3DBA4A", "F4B41A", "9B4DDB", "33C8F0");

        /// <summary>Bubble colours from the Bubbles skin: same six hues, restyled.</summary>
        Color[] palette = Glossy;

        static Color[] Hexes(params string[] hex) => System.Array.ConvertAll(hex, Theme.Hex);

        public const int LevelCount = 60;
        const int LayoutCount = 15, ColourPatterns = 4; // 15 x 4 = 60: no two levels share both
        const string LevelKey = "tapzy_bubble_level";

        const int Cols = 10;               // even rows; odd (shifted) rows hold Cols - 1
        const int DangerRow = 13;          // a bubble this low crosses the danger line
        const float D = 100f, R = 50f;
        const float RowH = 87f;
        const float CeilY = 700f;
        const float DangerY = -515f;
        const float ShooterY = -690f;
        const float AimMinY = -610f;
        const float TrayY = -865f;
        const float Speed = 2400f;
        const float WallX = 540f - R;
        const int ShotsPerDrop = 6;        // Endless: a new row every 6 shots
        const int AimDots = 34;
        const float PopGap = 0.035f;
        const int ClearBonus = 500, ShotBonus = 100, ReviveShots = 5;
        const float MeterWidth = 560f;
        static readonly Vector2 ShooterPos = new Vector2(0f, ShooterY);
        static readonly Vector2 PreviewPos = new Vector2(170f, ShooterY - 20f);
        static readonly Vector2 PillPos = new Vector2(-200f, ShooterY - 20f);
        static readonly float[] SlotX = { -250f, 0f, 250f };

        const int Bomb = -2, Rainbow = -3, FireBall = -4, Stone = -5; // special "colours"
        static readonly int[] BoosterKinds = { Bomb, Rainbow, FireBall };
        static readonly string[] BoosterNames = { "Bomb", "Rainbow", "FireBall" };
        static readonly Color Sand = Theme.Hex("F3CB8E");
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
        readonly List<int> colours = new List<int>();        // palette indices used this round

        bool levels;
        int level, par, shotLimit;
        int parity;                  // flips every time a row is pushed in at the top, keeps the zig-zag stable
        int shots, shotsSinceDrop, current, next, combo;
        float slide, reload = 1f, dangerFlash, heartLeft;
        bool swapPress;
        int stars;
        Image shooter, preview, dangerLine, targetRing, arrow;
        RectTransform ceiling;
        Text pillCount, pillCaption, levelLabel;

        // boosters
        readonly int[] charges = { 1, 1, 1 };
        readonly int[] freeCharges = new int[3];
        readonly Image[] slotIcons = new Image[3];
        readonly Text[] slotBadges = new Text[3];
        readonly Image[] slotBadgeDiscs = new Image[3];
        readonly Text[] slotFree = new Text[3];
        readonly Image[] slotFrames = new Image[3];
        int loadedBooster = -1, stash, earned;
        bool bombUpgraded;
        float[] slotPunch = new float[3];

        // the star bar (Levels): score marks for 1, 2 and 3 stars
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
        readonly List<Vector2Int> burned = new List<Vector2Int>();

        Vector2 devAim; // screenshot tool only: keep the aim line drawn

        protected override string Hint => "Drag to aim, release. Tap to swap.";
        protected override Color Background => Sand;
        protected override bool AllowContinue => true;

        // ----- grid maths -----

        bool Shifted(int r) => ((r + parity) & 1) == 1;
        int ColsIn(int r) => Shifted(r) ? Cols - 1 : Cols;
        float Top => CeilY;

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

        protected override void OnStart()
        {
            // bubble skins restyle the six colours but keep each hue in its place, so colour matching never changes
            palette = SkinOf("Bubbles") switch
            {
                "fruit_bubbles" => Hexes("E8304F", "3B5BDB", "8BD13A", "FFE03A", "7B3FA0", "FF8C1A"),
                "glass_bubbles" => Hexes("FF8FB5", "8FEAFF", "B5FF9A", "FFE98A", "CFAEFF", "FFC28A"),
                "planet_bubbles" => Hexes("D9467A", "2F80ED", "3FAE5A", "E8B93A", "7A4FD0", "E06A2C"),
                "candy_bubbles" => Hexes("FF6FB5", "6FD8FF", "8CF27A", "FFE66F", "C48CFF", "FFB36F"),
                "rainbow_bubbles" => Hexes("FF1F6B", "1FD1FF", "4DFF1F", "FFE600", "A64DFF", "FF7A00"),
                _ => Glossy
            };
            levels = Variant == 0;
            OwnWin = levels;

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

            BuildShooter();
            BuildTray();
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
            ceiling = Ui.Node(Field, "Ceiling", new Vector2(0f, CeilY + 8f), new Vector2(1080f, 8f));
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
            // shots left (Levels) or shots to the next row (Endless) in a blue pill
            var pill = Box(PillPos, new Vector2(120f, 96f), Pill);
            pillCount = Ui.Label(pill.transform, "", 56, Theme.Text, new Vector2(0f, 8f), new Vector2(120f, 70f), bold: true);
            pillCaption = Ui.Label(pill.transform, levels ? "SHOTS" : "NEW ROW", 20, Theme.Text.Alpha(0.85f), new Vector2(0f, -32f), new Vector2(120f, 26f), bold: true);
            if (levels) levelLabel = Ui.Label(HudRoot, "Level " + level, 40, Theme.Text, new Vector2(-330f, -110f), new Vector2(260f, 60f), TextAnchor.MiddleLeft, Ui.Top, true);
        }

        void BuildTray()
        {
            Box(new Vector2(0f, TrayY), new Vector2(780f, 150f), Theme.Hex("CFE4FF").Alpha(0.85f));
            for (var i = 0; i < 3; i++)
            {
                var index = i;
                var frame = Box(new Vector2(SlotX[i], TrayY), new Vector2(124f, 124f), Theme.Hex("9CC6F7"));
                slotFrames[i] = frame;
                slotIcons[i] = Ui.Disc(frame.transform, Color.white, Vector2.zero, 92f);
                Decorate(slotIcons[i], BoosterKinds[i]);
                slotBadgeDiscs[i] = Ui.Disc(frame.transform, Theme.Hex("E53935"), new Vector2(48f, -48f), 46f);
                slotBadges[i] = Ui.Label(slotBadgeDiscs[i].transform, "1", 30, Theme.Text, Vector2.zero, new Vector2(46f, 46f), bold: true);
                slotFree[i] = Ui.Label(frame.transform, "FREE", 34, Theme.Text, new Vector2(0f, -40f), new Vector2(124f, 44f), bold: true);
                frame.raycastTarget = true;
                Kit.Tap(frame.transform, () => TapBooster(index));
            }
            RefreshTray();
        }

        /// <summary>Levels: a bar under the score that fills with the score, with a star at each mark.</summary>
        void BuildMeter()
        {
            if (!levels) return;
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

        void PickColours(int count, System.Random rng)
        {
            colours.Clear();
            var all = new List<int>();
            for (var i = 0; i < palette.Length; i++) all.Add(i);
            while (colours.Count < count && all.Count > 0)
            {
                var k = rng.Next(all.Count);
                colours.Add(all[k]);
                all.RemoveAt(k);
            }
        }

        /// <summary>
        /// Level layouts come from the level number alone (not the round seed), so level 12 is the same
        /// board every time and for everyone. Each of the 60 has its own mix of a shape (15) and a colour
        /// pattern (4). Harder levels have more rows, more colours, stone edges, tighter pars and colours
        /// that keep to their pattern less.
        /// </summary>
        void BuildLevel(int n)
        {
            var rng = new System.Random(n * 7919 + 13);
            PickColours(Mathf.Min(6, 3 + n / 12), rng);
            var layout = (n - 1) % LayoutCount;
            var pattern = (n - 1) % ColourPatterns;
            var rowCount = Mathf.Max(LayoutRows[layout], Mathf.Min(layout == 4 ? 8 : 10, 4 + n / 6));
            var tidy = 0.94 - n * 0.0065;
            var stoneOdds = n < 3 ? 0.0 : Mathf.Min(0.7f, 0.35f + n * 0.01f);
            for (var r = 0; r < rowCount; r++)
            {
                var row = new Bubble[Cols];
                for (var c = 0; c < ColsIn(r); c++)
                {
                    var u = CellPos(r, c).x / D; // sideways from the middle, in bubbles
                    if (!InLayout(layout, r, c, u, rowCount)) continue;
                    // stones line the side edges below the top row (the top row never holds one, so a level can always be cleared)
                    var edge = c == 0 || c == ColsIn(r) - 1;
                    if (edge && r > 0 && rng.NextDouble() < stoneOdds)
                    {
                        row[c] = MakeBubble(Stone, Vector2.zero);
                        continue;
                    }
                    // bands of colour or short runs, so a level reads as designed rather than noise
                    var colour = pattern > 0 && rng.NextDouble() < tidy ? colours[Band(pattern, r, u) % colours.Count]
                        : c > 0 && row[c - 1] != null && row[c - 1].color >= 0 && rng.NextDouble() < 0.45 ? row[c - 1].color : colours[rng.Next(colours.Count)];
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
            var count = BubbleCount();
            // thin layouts (pillars, chevrons) leave less to match against, so they take more shots per bubble
            var thin = layout == 4 || layout == 12 ? 1.3f : 1f;
            par = Mathf.Max(8, Mathf.RoundToInt(count / (2.6f + n * 0.01f) * thin));
            shotLimit = Mathf.CeilToInt(par * 1.5f) + 6;
            // the star bar's marks: a plain clear, then a clear with shots to spare
            var plain = count * 10 + ClearBonus;
            marks[0] = plain;
            marks[1] = plain + ShotBonus * (shotLimit - Mathf.CeilToInt(par * 1.5f));
            marks[2] = plain + ShotBonus * (shotLimit - par);
            Refresh();
        }

        /// <summary>The fewest rows each layout needs to be recognisable.</summary>
        static readonly int[] LayoutRows = { 4, 4, 5, 4, 4, 6, 5, 5, 6, 4, 5, 7, 6, 5, 8 };

        /// <summary>Whether a layout has a bubble here: row r of rows, column c, u bubbles right of the middle.</summary>
        static bool InLayout(int layout, int r, int c, float u, int rows)
        {
            var a = Mathf.Abs(u);
            var mid = (rows - 1) * 0.5f;
            switch (layout)
            {
                case 1: return a <= (rows < 6 ? rows - r + 0.5f : (rows - r) * 4.8f / rows + 0.4f);  // hanging triangle
                case 2: return r % 3 != 2 || c % 2 == 0;                                             // shelves
                case 3: return a > 1.2f || r < 2;                                                    // split curtains
                case 4: return r == 0 || (int)(u + 5f) % 3 != 2;                                     // pillars
                case 5: return a >= 1.7f || r < 2 || r >= rows - 1;                                  // window
                case 6: return r < rows - Mathf.Abs((u + 4.5f) % 4.5f - 2.25f) * rows * 0.28f;       // two teeth
                case 7: return Mathf.Min(Mathf.Abs(u - 2.5f), Mathf.Abs(u + 2.5f)) <= (rows - r) * 2.2f / rows + 0.3f; // two bunches
                case 8: return a <= 1.2f + Mathf.Abs(r - mid) * 3.4f / mid;                          // hourglass
                case 9: return r == 0 || (r + c) % 4 != 3;                                           // speckled gaps
                case 10: return u + 4.5f <= 9f - r * 7f / rows;                                      // stairs
                case 11: return a / 4.9f + Mathf.Abs(r - mid) / (mid + 1.6f) <= 1.02f;               // diamond
                case 12: return r == 0 || (r + a * 0.9f) % 4f < 2.9f;                                // chevrons
                case 13: return r < rows * (0.62f + 0.38f * Mathf.Cos(u * 2.1f));                    // waves
                case 14:                                                                             // heart
                    if (r == 0) return a >= 1f && a <= 3.2f;
                    var fall = r > 1.2f ? 1f - Mathf.Pow((r - 1.2f) / (rows - 0.6f), 1.25f) : 1f;
                    return a <= 4.7f * Mathf.Sqrt(Mathf.Max(0f, fall));
                default: return true;                                                                // a full wall
            }
        }

        /// <summary>Which band of a colour pattern a bubble is in: 1 arches, 2 slanted stripes, 3 blocks out from the middle (0 has none).</summary>
        static int Band(int pattern, int r, float u)
        {
            var a = Mathf.Abs(u);
            return pattern == 1 ? (r + (int)a) / 2 : pattern == 2 ? (int)(u + 5f + r * 0.5f) / 2 : (int)(a + 0.5f) / 2 + r / 3;
        }

        Bubble[] NewRow(int r)
        {
            var row = new Bubble[Cols];
            for (var c = 0; c < ColsIn(r); c++)
            {
                var edge = c == 0 || c == ColsIn(r) - 1;
                row[c] = MakeBubble(edge && Rng.NextDouble() < 0.2 ? Stone : colours[Rand(0, colours.Count)], Vector2.zero);
            }
            return row;
        }

        Bubble MakeBubble(int colour, Vector2 pos)
        {
            var b = new Bubble { color = colour, img = Disc(pos, D - 4f, Color.white) };
            Decorate(b.img, colour);
            return b;
        }

        /// <summary>Colours a bubble image (a glossy ball), and marks specials so they read at a glance.</summary>
        void Decorate(Image img, int colour)
        {
            for (var i = img.transform.childCount - 1; i >= 0; i--) Destroy(img.transform.GetChild(i).gameObject);
            img.sprite = Tapzy.UI.Shapes.Ball;
            var size = img.rectTransform.sizeDelta.x / (D - 4f); // details scale with the bubble (tray icons, the preview)
            switch (colour)
            {
                case Bomb:
                    img.color = Theme.Hex("3A3A44");
                    if (bombUpgraded)
                    {
                        // the hazard bomb: yellow and black stripes and a gold rim
                        img.color = Theme.Hex("FFC233");
                        for (var s = -2; s <= 2; s++)
                            Ui.Box(img.transform, Theme.Hex("222222"), new Vector2(s * 22f * size, 0f), new Vector2(11f * size, 92f * size), null, false).SetRot(35f);
                        Ui.Disc(img.transform, Theme.Hex("222222"), Vector2.zero, 44f * size);
                        Ui.Disc(img.transform, Color.white, new Vector2(-8f, 4f) * size, 12f * size);
                        Ui.Disc(img.transform, Color.white, new Vector2(8f, 4f) * size, 12f * size);
                    }
                    Ui.Box(img.transform, Theme.Hex("8A6A3A"), new Vector2(20f, 40f) * size, new Vector2(10f, 24f) * size, null, false).SetRot(-30f); // fuse
                    Ui.Disc(img.transform, Theme.Flame, new Vector2(27f, 52f) * size, 18f * size);
                    break;
                case Rainbow:
                    img.color = Color.white;
                    for (var i = 0; i < 6; i++)
                    {
                        var a = i * Mathf.PI / 3f;
                        Ui.Disc(img.transform, palette[i], new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * 24f * size, 28f * size);
                    }
                    break;
                case FireBall:
                    // a glowing lava orb
                    img.color = Theme.Hex("FF6A1A");
                    Ui.Disc(img.transform, Theme.Hex("FFC233"), new Vector2(4f, -4f) * size, 54f * size);
                    Ui.Disc(img.transform, Theme.Hex("C2260F"), new Vector2(-18f, -14f) * size, 18f * size);
                    Ui.Disc(img.transform, Theme.Hex("C2260F"), new Vector2(16f, 18f) * size, 14f * size);
                    break;
                case Stone:
                    img.color = Theme.Hex("8C9099");
                    Ui.Box(img.transform, Theme.Hex("5E626B"), new Vector2(-6f, 4f) * size, new Vector2(30f, 5f) * size, null, false).SetRot(30f);
                    Ui.Box(img.transform, Theme.Hex("5E626B"), new Vector2(10f, -12f) * size, new Vector2(22f, 5f) * size, null, false).SetRot(-40f);
                    break;
                default:
                    img.color = palette[colour];
                    break;
            }
            if (colour >= 0 || colour == Stone)
            {
                // the gloss: untinted white highlights on top (a tint can only darken the ball sprite)
                Kit.Dot(img.transform, Color.white.Alpha(0.4f), new Vector2(-17f, 19f) * size, 36f * size).raycastTarget = false;
                Kit.Dot(img.transform, Color.white.Alpha(0.85f), new Vector2(-21f, 24f) * size, 14f * size).raycastTarget = false;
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
            pillCount.text = levels ? ShotsLeft.ToString() : (ShotsPerDrop - shotsSinceDrop).ToString();
            pillCount.color = levels && ShotsLeft <= 3 ? Theme.Hex("FFD54A") : Theme.Text;
        }

        void RefreshTray()
        {
            for (var i = 0; i < 3; i++)
            {
                var has = charges[i] > 0;
                slotIcons[i].color = slotIcons[i].color.Alpha(has ? 1f : 0.35f);
                slotFree[i].Show(freeCharges[i] > 0);
                slotBadgeDiscs[i].Show(freeCharges[i] == 0);
                slotBadges[i].text = charges[i].ToString();
                slotFrames[i].color = loadedBooster == i ? Theme.Coin : freeCharges[i] > 0 ? Theme.Hex("FFD54A") : Theme.Hex("9CC6F7");
            }
        }

        // ----- tick -----

        protected override void OnTick(float dt)
        {
            TickPops(dt);
            TickFalling(dt);
            TickRockets(dt);
            TickDangerLine(dt);
            TickTray(dt);
            if (slide > 0f)
            {
                slide = Mathf.Max(0f, slide - RowH * 6f * dt);
                Refresh();
            }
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

            // a tap on the shooter or the next bubble swaps them (not while a booster is loaded)
            if (PointerDown && loadedBooster < 0 && (Vector2.Distance(PointerDownPos, PreviewPos) < 90f || Vector2.Distance(PointerDownPos, ShooterPos) < 90f))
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
                if (!swapPress && PointerPos.y > AimMinY) Fire(AimDir(PointerPos));
                swapPress = false;
            }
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
            var tint = current >= 0 ? palette[current] : current == FireBall ? Orange : Color.white;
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
                    if (p.y >= Top - R || (current != FireBall && Touches(p))) stopped = true;
                    if (!stopped) end = p;
                }
                dots[i].Show(!stopped && i > 0);
                dots[i].SetPos(p);
                dots[i].color = Color.Lerp(tint, Color.white, 0.15f).Alpha(0.95f - 0.45f * i / AimDots);
            }

            var cell = bounces <= 1 && current != FireBall ? FreeCellNear(p) : new Vector2Int(-1, -1);
            targetRing.Show(cell.x >= 0);
            if (cell.x >= 0) targetRing.SetPos(CellPos(cell.x, cell.y) + new Vector2(0f, slide));

            arrow.Show(true);
            arrow.SetRot(Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg - 90f);
        }

        void HideAim()
        {
            foreach (var d in dots) d.Show(false);
            targetRing.Show(false);
            arrow.Show(false);
        }

        // ----- boosters -----

        void TapBooster(int i)
        {
            if (!Playing || ending != Ending.None || flying) return;
            if (loadedBooster == i)
            {
                // tapped again: put it back
                current = stash;
                loadedBooster = -1;
                Sfx.Play(Cue.Swish, 0.4f, 0.9f);
            }
            else
            {
                if (charges[i] <= 0)
                {
                    Sfx.Play(Cue.Error, 0.4f);
                    return;
                }
                if (loadedBooster < 0) stash = current;
                loadedBooster = i;
                current = BoosterKinds[i];
                shooter.SetScale(0.5f);
                Sfx.Play(Cue.PowerUp, 0.55f, 1.3f);
                Haptics.Tick();
            }
            slotPunch[i] = 1f;
            ShowShooter();
            RefreshTray();
        }

        /// <summary>Every third combo step earns a booster: Bomb, then the hazard Bomb, then FireBall, then Rainbow, round again.</summary>
        void EarnBooster()
        {
            var order = new[] { 0, 0, 2, 1 };
            var i = order[earned % order.Length];
            var upgrade = i == 0 && earned % order.Length == 1 && !bombUpgraded;
            earned++;
            charges[i]++;
            freeCharges[i]++;
            if (upgrade)
            {
                bombUpgraded = true;
                Decorate(slotIcons[0], Bomb);
                if (current == Bomb) Decorate(shooter, Bomb);
            }
            slotPunch[i] = 1.4f;
            var label = upgrade ? "Mega Bomb: FREE!" : BoosterNames[i] + ": FREE!";
            Pop(label, new Vector2(SlotX[i] * 0.4f, TrayY + 230f), Theme.Hex("FFD54A"), 64, 1.2f);
            Burst(new Vector2(SlotX[i], TrayY), Theme.Coin, 14, 520f, 20f, 0.6f);
            Praise(Mathf.Min(1 + earned / 2, 4), new Vector2(0f, 160f));
            Sfx.Play(Cue.PowerUp, 0.8f);
            Haptics.Double();
            RefreshTray();
        }

        void TickTray(float dt)
        {
            for (var i = 0; i < 3; i++)
            {
                slotPunch[i] = Mathf.Max(0f, slotPunch[i] - dt * 3f);
                var glow = freeCharges[i] > 0 ? 0.04f * Mathf.Sin(Elapsed * 6f + i) : 0f;
                slotFrames[i].SetScale(1f + 0.18f * slotPunch[i] + glow);
            }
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
            burned.Clear();
            Sfx.Play(Cue.Whoosh, 0.5f, flightColor == FireBall ? 0.8f : 1.5f);
            Haptics.Light();
            devAim = Vector2.zero;

            if (loadedBooster >= 0)
            {
                // a booster shot: its charge is spent, and the bubble that was loaded comes back
                charges[loadedBooster]--;
                if (freeCharges[loadedBooster] > 0) freeCharges[loadedBooster]--;
                loadedBooster = -1;
                current = stash;
                RefreshTray();
            }
            else
            {
                current = next;
                next = PickColour();
            }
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
                if (flightColor == FireBall)
                {
                    Burn();
                    if (flightPos.y >= Top - R) FireBallDone();
                }
                else if (flightPos.y >= Top - R || Touches(flightPos)) Land();
            }
            if (flying) flightImg.SetPos(flightPos);
        }

        /// <summary>The FireBall burns every bubble it passes, leaving a trail of sparks.</summary>
        void Burn()
        {
            var limit = D * 0.85f * D * 0.85f;
            for (var r = 0; r < rows.Count; r++)
            for (var c = 0; c < ColsIn(r); c++)
            {
                var b = rows[r][c];
                if (b == null || (b.img.GetPos() - flightPos).sqrMagnitude > limit) continue;
                var cell = new Vector2Int(r, c);
                if (burned.Contains(cell)) continue;
                burned.Add(cell);
                b.img.color = Color.Lerp(b.img.color, Orange, 0.6f);
                Burst(b.img.GetPos(), Orange, 6, 360f, 18f, 0.4f);
                Sfx.Play(Cue.Hiss, 0.3f, 1.4f);
            }
        }

        void FireBallDone()
        {
            flying = false;
            Burst(flightPos, Orange, 16, 700f, 24f, 0.6f);
            Destroy(flightImg.gameObject);
            Shake(10f, 0.25f);
            Haptics.Medium();
            var any = burned.Count > 0;
            if (any) PopCells(new List<Vector2Int>(burned), flightPos);
            AfterShot(any);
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
            var landed = at - new Vector2(0f, slide);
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
                var radius = D * (bombUpgraded ? 2.6f : 1.75f);
                for (var rr = 0; rr < rows.Count; rr++)
                for (var cc = 0; cc < ColsIn(rr); cc++)
                    if (rows[rr][cc] != null && (CellPos(rr, cc) - at).sqrMagnitude <= radius * radius)
                        popped.Add(new Vector2Int(rr, cc));
                Pop("BOOM!", at + new Vector2(0f, 60f), Theme.Flame, bombUpgraded ? 110 : 84);
                Sfx.Play(Cue.Boom, 0.8f);
                Flash(Theme.Flame, 0.3f);
                Shake(bombUpgraded ? 26f : 18f, 0.3f);
                Haptics.Strong();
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
            if (any) PopCells(popped, at);
            AfterShot(any);
        }

        /// <summary>Pops these cells in sequence outwards from <paramref name="at"/>, then drops everything left hanging.</summary>
        void PopCells(List<Vector2Int> popped, Vector2 at)
        {
            popped.Sort((a, b) => (CellPos(a.x, a.y) - at).sqrMagnitude.CompareTo((CellPos(b.x, b.y) - at).sqrMagnitude));
            var unique = new HashSet<Vector2Int>();
            var step = 0;
            foreach (var g in popped)
            {
                if (!unique.Add(g) || Get(g.x, g.y) == null) continue;
                var b = rows[g.x][g.y];
                rows[g.x][g.y] = null;
                popQueue.Add(new PendingPop { img = b.img, delay = step * PopGap, step = step, color = b.color >= 0 ? palette[b.color] : b.color == Stone ? Theme.Hex("8C9099") : Color.white });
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
                Pop("Avalanche!", new Vector2(0f, 260f), Theme.Flame, 110, 1f);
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
            shotsSinceDrop++;

            if (popped)
            {
                combo++;
                if (combo >= 2)
                {
                    ShowCombo(combo, "COMBO ");
                    Haptics.Ramp(combo);
                }
                if (combo % 3 == 0) EarnBooster();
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
                Banner("CLEARED!", BannerKind.Gold, "+200", 200f);
                parity = 0;
                SpawnRows(5);
            }

            if (!levels && shotsSinceDrop >= ShotsPerDrop) PushRow();
            ShowInfo();
            if (CheckDanger()) return;
            if (levels && ShotsLeft <= 0)
            {
                Pop("Out of shots!", new Vector2(0f, 100f), Theme.Bad, 96, 1.1f);
                EndRound();
                return;
            }
            if (levels && ShotsLeft == 3) Toast("3 shots left!", -470f, 1.4f);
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

        /// <summary>Endless, every 6 shots: a new row is pushed in at the top.</summary>
        void PushRow()
        {
            shotsSinceDrop = 0;
            parity ^= 1; // old rows move down one row and must keep their horizontal shift
            rows.Insert(0, NewRow(0));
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

        /// <summary>The revive: the lowest three rows fall away if they are near the line, and Levels get five more shots.</summary>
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
            if (levels)
            {
                shotLimit += ReviveShots;
                Pop("+" + ReviveShots + " shots", PillPos + new Vector2(0f, 120f), Theme.Good, 64, 1.2f);
            }
            ShowInfo();
            if (!InGrid(current)) current = PickColour();
            if (!InGrid(next)) next = PickColour();
            ShowShooter();
            if (rows.Count == 0 && levels) LevelCleared();
        }

        // ----- the star bar -----

        void UpdateMeter()
        {
            if (meterFill == null) return;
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
            PlayerPrefs.SetInt(LevelKey, Mathf.Min(LevelCount, level + 1));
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
                    if (endTimer <= 0f || (PointerDown && endTimer < 1.6f)) EndRound(true);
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

        /// <summary>The level card: level number, the stars earned, the score.</summary>
        void ShowCard()
        {
            ending = Ending.Card;
            endTimer = 3.2f;
            stars = meterLit;
            for (var i = 0; i < 3; i++) if (Score >= marks[i]) stars = Mathf.Max(stars, i + 1);
            stars = Mathf.Clamp(stars, 1, 3);
            Tier = stars >= 3 ? 2 : stars == 2 ? 1 : 0;

            // on its own layer over the Field: the Field is 1920 high and would leave bright bands on taller phones
            var layer = Ui.Fill(Field.parent, "LevelCard");
            layer.SetSiblingIndex(Field.GetSiblingIndex() + 1);
            var dim = layer.gameObject.AddComponent<Image>();
            dim.color = Color.black.Alpha(0.45f);
            dim.raycastTarget = false;
            var card = Ui.Box(Ui.Node(layer, "Card", Vector2.zero, new Vector2(Ui.W, Ui.H)), Theme.Hex("FFF4DE"), new Vector2(0f, 160f), new Vector2(820f, 640f));
            Ui.Box(card.transform, Theme.Hex("2F5FD0"), new Vector2(0f, 250f), new Vector2(820f, 140f));
            Ui.Label(card.transform, "Level " + level, 84, Theme.Text, new Vector2(0f, 250f), new Vector2(800f, 120f), bold: true);
            for (var i = 0; i < 3; i++)
            {
                var star = Ui.Box(card.transform, i < stars ? Theme.Coin : Theme.Hex("D8CDB8"), new Vector2(-220f + i * 220f, i == 1 ? 70f : 40f), new Vector2(180f, 180f), null, false);
                star.sprite = Tapzy.UI.Shapes.Star;
                star.SetScale(0f);
                StartCoroutine(StarIn(star, 0.25f + i * 0.3f, i < stars ? i : -1));
            }
            Ui.Label(card.transform, "Score: " + Score.ToString("N0"), 64, Theme.Hex("3A2A1A"), new Vector2(0f, -110f), new Vector2(800f, 90f), bold: true);
            var nextText = level >= LevelCount ? "All levels cleared!" : "Next: Level " + (level + 1);
            Ui.Label(card.transform, nextText, 44, Theme.Hex("7A6A55"), new Vector2(0f, -210f), new Vector2(800f, 70f));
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
            if (!levels) return;
            foreach (var row in rows)
                foreach (var b in row)
                    if (b != null) Destroy(b.img.gameObject);
            rows.Clear();
            devAim = Vector2.zero;
            Score += BubbleCount() + marks[0] - ClearBonus;
            LevelCleared();
        }

        /// <summary>Screenshot tool only (DevCapture): an aim line drawn and a FREE booster in the tray.</summary>
        void DevShowcase()
        {
            devAim = new Vector2(0.45f, 0.89f).normalized;
            charges[0]++;
            freeCharges[0]++;
            RefreshTray();
        }
    }
}
