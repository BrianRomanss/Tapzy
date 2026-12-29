using System.Collections.Generic;
using Tapzy.GameKit;
using Tapzy.UI;
using UnityEngine;
using UnityEngine.UI;

namespace Tapzy.Games.BlockFit
{
    /// <summary>
    /// Block Burst: drag the three offered pieces onto an 8x8 grid; a full row or column clears.
    /// The round ends when none of the offered pieces fits. A deal can always be placed in full, in some
    /// order, so a lost round is never the dealer's fault.
    ///
    /// Score: 1 per block placed; a clear pays 10 x lines² times the combo (clears on consecutive
    /// placements); a Perfect Clear (empty board) adds 300. Diamonds at 1,500 and 4,000 points.
    ///
    /// Feel (GDD): the piece lifts above the thumb with a ghost preview; lines that would clear light
    /// up before the drop; cleared blocks pop one by one with a rising note; the combo and what the next
    /// clear pays always show on the meter under the board (<see cref="ComboMeter"/>); "Double!",
    /// "Triple!", "Mega!"; confetti on a Perfect Clear; the background pulses red when the grid is over 75% full.
    ///
    /// Look pass (Dec 2026, after the reference videos): blue backdrop, dark navy board, glossy
    /// bevelled blocks, crown + best score, a rainbow glow round lines about to clear, cleared blocks
    /// taking the placed piece's colour, stars on multi-line clears, praise words, a diamond glow
    /// behind the score that brightens with the combo, "Legendary Comeback" when a crowded board is
    /// rescued, and a revive (rewarded ad) that clears the three fullest rows.
    /// </summary>
    [MiniGame("block_fit", "Block Burst", Kind = "Arcade", Colour = "8C5CFF", Order = 1, DiamondLimit = 5, Target1 = 1500, Target2 = 4000,
        MaxScorePerSecond = 60f, ScoreBase = 600f, MinDuration = 5f, MissionScore = 250)]
    public class BlockFitGame : MiniGameBase
    {
        /// <summary>Block colours: the Blocks skin's palette (colour only; blocks have no colour rules).</summary>
        Color[] palette;

        static readonly Color Backdrop = Theme.Hex("3A5DB8");
        static readonly Color BoardColour = Theme.Hex("1B244F");
        static readonly Color EmptyCell = Theme.Hex("222D5E");

        const int N = 8;
        const float Pitch = 120f;
        const float CellSize = 114f;
        const float MeterY = -455f;
        const float TrayY = -733f;
        const float SlotW = 332f, SlotH = 410f; // the three framed places of the tray; anywhere in one picks up its piece
        const float LargestInTray = 0.78f;      // small pieces stay a little smaller than they are on the board
        const float DragLift = 220f;
        const int PerfectBonus = 300;
        const float DangerFill = 0.75f;
        const float PopGap = 0.028f;
        static readonly Vector2 GridCentre = new Vector2(0f, 120f);
        const int ComebackFill = 40; // blocks on the board (of 64) that make a multi-line clear a comeback
        const float ComebackGap = 15f;
        static readonly float[] SlotX = { -344f, 0f, 344f };
        static readonly Color SlotColour = Theme.Hex("2C478F"), SlotEmpty = Theme.Hex("31509F"), SlotHeld = Theme.Hex("4A72D6");

        // Rows top to bottom, 'X' = filled. Every orientation is listed explicitly.
        static readonly string[] Library =
        {
            "X", "XX", "X|X", "XXX", "X|X|X", "XXXX", "X|X|X|X", "XXXXX", "X|X|X|X|X",
            "XX|XX", "XXX|XXX|XXX",
            "X.|XX", "XX|X.", "XX|.X", ".X|XX",
            "X..|X..|XXX", "XXX|X..|X..", "XXX|..X|..X", "..X|..X|XXX",
            "XXX|.X.", ".X.|XXX", "X.|XX|X.", ".X|XX|.X",
            ".XX|XX.", "X.|XX|.X", "XX.|.XX", ".X|XX|X."
        };

        static readonly Vector2Int[][] Shapes = BuildShapes();
        /// <summary>Every place each shape can go on an empty board, as a bitboard (bit y * 8 + x).</summary>
        static readonly ulong[][] Spots = BuildSpots();

        class Piece
        {
            public Vector2Int[] cells;
            public int shape, w, h;
            /// <summary>Its size in the tray: as large as its slot allows.</summary>
            public float rest;
            public Color color;
            public RectTransform node;
            public readonly List<Image> images = new List<Image>();
        }

        /// <summary>A cleared block waiting for its turn to pop.</summary>
        class PendingPop { public int x, y, step; public float delay; public Color color; public Image star; }

        readonly Image[,] cellImages = new Image[N, N];
        readonly Color[,] cellColours = new Color[N, N];
        readonly bool[,] filled = new bool[N, N];
        readonly bool[,] lit = new bool[N, N];
        readonly Piece[] tray = new Piece[3];
        readonly List<Image> ghost = new List<Image>();
        readonly List<PendingPop> popQueue = new List<PendingPop>();
        int dragging = -1;
        int combo;
        bool gameOver;
        float endTimer;
        // feedback: the ghost's last cell (a tick when it moves), a refused piece's wobble, the heartbeat, the greying board
        Vector2Int lastGhost = new Vector2Int(-99, -99);
        int wobbleIndex = -1, greyRows;
        float wobbleLeft, heartLeft;
        const float GreyTime = 1.4f;
        Image danger;
        float dangerLevel;
        // look pass: line glows (rows 0..7, then columns), the combo diamond behind the score
        readonly Image[] lineGlow = new Image[2 * N];
        readonly float[] glowFlash = new float[2 * N];
        readonly bool[] glowLit = new bool[2 * N];
        Image comboGlow, comboCore;
        float comboPunchLocal, lastComeback = -99f;
        ComboMeter meter;
        readonly Image[] slots = new Image[3];
        int drop = -1; // what the piece over the board would pay for lines if let go now (see ComboMeter.Tick)

        protected override string Hint => "Drag shapes. Fill lines.";
        protected override Color Background => Backdrop;
        protected override bool CrownBest => true;
        protected override bool AllowContinue => true;

        static Vector2Int[][] BuildShapes()
        {
            var result = new Vector2Int[Library.Length][];
            for (var i = 0; i < Library.Length; i++)
            {
                var rows = Library[i].Split('|');
                var list = new List<Vector2Int>();
                for (var r = 0; r < rows.Length; r++)
                for (var c = 0; c < rows[r].Length; c++)
                    if (rows[r][c] == 'X') list.Add(new Vector2Int(c, rows.Length - 1 - r));
                result[i] = list.ToArray();
            }
            return result;
        }

        // Centre of a cell. Row 0 is the bottom row.
        static Vector2 CellPos(int x, int y) => GridCentre + new Vector2((x - (N - 1) * 0.5f) * Pitch, (y - (N - 1) * 0.5f) * Pitch);

        static Vector2Int CellAt(Vector2 pos)
        {
            var o = (pos - GridCentre) / Pitch + new Vector2((N - 1) * 0.5f, (N - 1) * 0.5f);
            return new Vector2Int(Mathf.RoundToInt(o.x), Mathf.RoundToInt(o.y));
        }

        protected override void OnStart()
        {
            palette = Looks.Blocks(SkinOf("Blocks"), SkinColour("Blocks") ?? Theme.Diamond);
            danger = Wash();
            // the board: a soft light rim, the navy tray, then a glow strip for every row and column
            Box(GridCentre, new Vector2(N * Pitch + 46f, N * Pitch + 46f), Color.white.Alpha(0.12f));
            Box(GridCentre, new Vector2(N * Pitch + 28f, N * Pitch + 28f), BoardColour);
            for (var i = 0; i < N; i++)
            {
                lineGlow[i] = Box(new Vector2(GridCentre.x, CellPos(0, i).y), new Vector2(N * Pitch + 22f, Pitch + 14f), Color.clear);
                lineGlow[N + i] = Box(new Vector2(CellPos(i, 0).x, GridCentre.y), new Vector2(Pitch + 14f, N * Pitch + 22f), Color.clear);
            }
            for (var x = 0; x < N; x++)
            for (var y = 0; y < N; y++)
            {
                cellImages[x, y] = Box(CellPos(x, y), new Vector2(CellSize, CellSize), EmptyCell, false);
                Paint(x, y, EmptyCell);
            }
            for (var i = 0; i < 9; i++)
            {
                var g = Box(Vector2.zero, new Vector2(CellSize, CellSize), Color.white, false);
                Bevel(g);
                g.Show(false);
                ghost.Add(g);
            }
            meter = new ComboMeter(Field, new Vector2(0f, MeterY), SlotX[2] - SlotX[0] + SlotW, BoardColour);
            for (var i = 0; i < slots.Length; i++)
            {
                slots[i] = Kit.Plate(Field, SlotColour, new Vector2(SlotX[i], TrayY), new Vector2(SlotW, SlotH), 44f, null, 0f, false);
                slots[i].name = "Slot " + i;
            }
            // a diamond behind the score that glows brighter, and shifts from blue to cyan, as a combo builds
            comboGlow = Ui.Box(HudRoot, Theme.Diamond.Alpha(0f), ScorePos, new Vector2(170f, 170f), Ui.Top, false);
            comboGlow.SetRot(45f);
            comboCore = Ui.Box(comboGlow.transform, Color.white.Alpha(0f), Vector2.zero, new Vector2(110f, 110f), null, false);
            comboGlow.transform.SetAsFirstSibling();
            Deal();
            RefreshTray();
        }

        static void Bevel(Image img)
        {
            img.sprite = Tapzy.UI.Shapes.Bevel;
            img.type = Image.Type.Sliced;
        }

        protected override void OnTick(float dt)
        {
            TickPops(dt);
            TickDanger(dt);
            TickGlow(dt);
            meter.Tick(dt, combo, gameOver ? -1 : drop);
            drop = -1;
            if (gameOver)
            {
                endTimer -= dt;
                // the board greys out from the top, row by row, each a note lower
                var rows = Mathf.Min(N, Mathf.FloorToInt((1f - endTimer / GreyTime) * (N + 1)));
                while (greyRows < rows)
                {
                    var y = N - 1 - greyRows;
                    for (var x = 0; x < N; x++)
                        if (filled[x, y]) cellImages[x, y].color = Color.Lerp(cellColours[x, y], Theme.Hex("6B7394"), 0.8f);
                    Sfx.Rise(N - greyRows, 260f, 0.05f, 0.14f);
                    greyRows++;
                }
                if (endTimer <= 0f) EndRound();
                return;
            }

            if (PointerDown) PickUp();
            var target = Vector2.zero;
            if (dragging >= 0)
            {
                var p = tray[dragging];
                target = new Vector2(PointerPos.x, Mathf.Min(PointerPos.y + DragLift, 700f));
                var origin = CellAt(OriginPos(p, target));
                var fits = Fits(p.cells, origin.x, origin.y);
                if (fits && origin != lastGhost) Sfx.Play(Cue.Tick, 0.22f, 1.25f, false); // the ghost snaps to a new spot
                lastGhost = fits ? origin : new Vector2Int(-99, -99);
                ShowGhost(p, origin, fits);
                LightLines(fits ? p : null, origin);
                if (fits) drop = LinePay(LinesFrom(p.cells, origin.x, origin.y), combo + 1);
                if (wobbleLeft > 0f) wobbleLeft = 0f;
                if (PointerUp)
                {
                    var index = dragging;
                    dragging = -1;
                    ShowGhost(p, origin, false);
                    LightLines(null, origin);
                    if (fits)
                    {
                        Learned();
                        Place(index, origin);
                    }
                    else
                    {
                        // refused: a bonk, and the piece shakes its head on the way back to the tray
                        Sfx.Play(Cue.Error, 0.55f);
                        Haptics.Light();
                        wobbleIndex = index;
                        wobbleLeft = 0.4f;
                    }
                }
                else if (!PointerHeld)
                {
                    dragging = -1;
                    ShowGhost(p, origin, false);
                    LightLines(null, origin);
                }
            }

            // everything in the tray glides to where it belongs (the dragged piece follows the finger)
            var k = 1f - Mathf.Exp(-22f * dt);
            wobbleLeft = Mathf.Max(0f, wobbleLeft - dt);
            for (var i = 0; i < tray.Length; i++)
            {
                var p = tray[i];
                if (p == null) continue;
                var drag = i == dragging;
                var goal = drag ? target : new Vector2(SlotX[i], TrayY);
                var scale = drag ? 1f : p.rest;
                p.node.SetPos(Vector2.Lerp(p.node.GetPos(), goal, k));
                p.node.SetScale(Mathf.Lerp(p.node.localScale.x, scale, k));
                p.node.SetRot(i == wobbleIndex && wobbleLeft > 0f ? Mathf.Sin(wobbleLeft * 50f) * 14f * wobbleLeft / 0.4f : 0f);
            }
            for (var i = 0; i < slots.Length; i++) slots[i].color = i == dragging ? SlotHeld : tray[i] == null ? SlotEmpty : SlotColour;
        }

        Lesson shape;
        bool hasShape;
        float shapeUntil;

        /// <summary>Shows a piece from the tray going to the spot where it clears most, or else sits lowest.</summary>
        protected override bool Teach(out Lesson lesson)
        {
            if (Time.unscaledTime > shapeUntil)
            {
                // trying every shape everywhere is too much work for every frame
                shapeUntil = Time.unscaledTime + 0.5f;
                hasShape = FindShape();
            }
            lesson = shape;
            return hasShape && !gameOver && dragging < 0;
        }

        bool FindShape()
        {
            var best = -1f;
            for (var i = 0; i < tray.Length; i++)
            {
                var p = tray[i];
                if (p == null) continue;
                for (var x = 0; x < N; x++)
                for (var y = 0; y < N; y++)
                {
                    if (!Fits(p.cells, x, y)) continue;
                    var value = LinesFrom(p.cells, x, y) * 100f + 50f + p.cells.Length - y * 0.5f - i * 0.1f;
                    if (value <= best) continue;
                    best = value;
                    var centre = CellPos(x, y) + new Vector2((p.w - 1) * 0.5f, (p.h - 1) * 0.5f) * Pitch;
                    shape = new Lesson
                    {
                        move = HandMove.Drag, from = new Vector2(SlotX[i], TrayY), to = centre - new Vector2(0f, DragLift), // the piece floats above the finger
                        line = "Drag a shape. Fill a line!", at = CellPos(0, 6) * Vector2.up
                    };
                }
            }
            return best >= 0f;
        }

        /// <summary>What lines cleared together pay at this step of the combo.</summary>
        static int LinePay(int lines, int combo) => 10 * lines * lines * Mathf.Max(1, combo);

        /// <summary>How many rows and columns would fill up with these cells placed here.</summary>
        int LinesFrom(Vector2Int[] cells, int ox, int oy)
        {
            var lines = 0;
            for (var i = 0; i < N; i++)
            {
                int row = 0, col = 0;
                for (var j = 0; j < N; j++)
                {
                    if (filled[j, i]) row++;
                    if (filled[i, j]) col++;
                }
                foreach (var c in cells)
                {
                    if (oy + c.y == i) row++;
                    if (ox + c.x == i) col++;
                }
                if (row == N) lines++;
                if (col == N) lines++;
            }
            return lines;
        }

        void PickUp()
        {
            wobbleLeft = 0f;
            var best = System.Array.FindIndex(SlotX, x => Mathf.Abs(PointerDownPos.x - x) <= (SlotX[1] - SlotX[0]) * 0.5f);
            if (best < 0 || tray[best] == null || PointerDownPos.y > TrayY + SlotH * 0.5f + 10f) return;
            dragging = best;
            tray[best].node.SetAsLastSibling();
            Sfx.Play(Cue.Select, 0.55f, 1.1f);
            Haptics.Light();
        }

        // Where the shape's (0,0) cell sits when its bounding box is centred on 'centre'.
        static Vector2 OriginPos(Piece p, Vector2 centre) =>
            centre - new Vector2((p.w - 1) * 0.5f * Pitch, (p.h - 1) * 0.5f * Pitch);

        bool Fits(Vector2Int[] cells, int ox, int oy)
        {
            foreach (var c in cells)
            {
                int x = ox + c.x, y = oy + c.y;
                if (x < 0 || y < 0 || x >= N || y >= N || filled[x, y]) return false;
            }
            return true;
        }

        bool FitsAnywhere(Vector2Int[] cells)
        {
            for (var x = 0; x < N; x++)
            for (var y = 0; y < N; y++)
                if (Fits(cells, x, y)) return true;
            return false;
        }

        void ShowGhost(Piece p, Vector2Int origin, bool on)
        {
            for (var i = 0; i < ghost.Count; i++)
            {
                var visible = on && i < p.cells.Length;
                ghost[i].Show(visible);
                if (!visible) continue;
                var c = p.cells[i];
                ghost[i].SetPos(CellPos(origin.x + c.x, origin.y + c.y));
                ghost[i].color = p.color.Alpha(0.55f);
            }
        }

        /// <summary>Lights up the rows and columns that dropping <paramref name="p"/> here would clear. Null clears the highlight.</summary>
        void LightLines(Piece p, Vector2Int origin)
        {
            var would = new bool[N, N];
            if (p != null)
            {
                var occupied = (bool[,])filled.Clone();
                foreach (var c in p.cells) occupied[origin.x + c.x, origin.y + c.y] = true;
                for (var i = 0; i < N; i++)
                {
                    bool row = true, col = true;
                    for (var j = 0; j < N; j++)
                    {
                        row &= occupied[j, i];
                        col &= occupied[i, j];
                    }
                    for (var j = 0; j < N; j++)
                    {
                        if (row) would[j, i] = true;
                        if (col) would[i, j] = true;
                    }
                    glowLit[i] = row;
                    glowLit[N + i] = col;
                }
            }
            else
                for (var i = 0; i < glowLit.Length; i++) glowLit[i] = false;
            var glow = 0.65f + 0.35f * Mathf.Abs(Mathf.Sin(Elapsed * 10f));
            for (var x = 0; x < N; x++)
            for (var y = 0; y < N; y++)
            {
                if (would[x, y])
                {
                    lit[x, y] = true;
                    cellImages[x, y].color = Color.Lerp(Color.Lerp(cellColours[x, y], p.color, 0.6f), Color.white, 0.35f * (1f - glow)).Alpha(1f);
                }
                else if (lit[x, y])
                {
                    lit[x, y] = false;
                    cellImages[x, y].color = cellColours[x, y];
                }
            }
        }

        /// <summary>Colours a cell: a glossy block, or a flat empty square when given <see cref="EmptyCell"/>.</summary>
        void Paint(int x, int y, Color c)
        {
            cellColours[x, y] = c;
            var img = cellImages[x, y];
            img.color = c;
            if (c == EmptyCell)
            {
                img.sprite = null;
                img.type = Image.Type.Simple;
            }
            else Bevel(img);
        }

        void Place(int index, Vector2Int origin)
        {
            var p = tray[index];
            var mid = Vector2.zero;
            foreach (var c in p.cells)
            {
                int x = origin.x + c.x, y = origin.y + c.y;
                filled[x, y] = true;
                Paint(x, y, p.color);
                cellImages[x, y].SetScale(1.15f);
                mid += CellPos(x, y) / p.cells.Length;
            }
            Score += p.cells.Length;
            Sfx.Play(Cue.Place, 0.85f, 1.2f - 0.05f * p.cells.Length); // bigger pieces land heavier
            Haptics.Light();

            Destroy(p.node.gameObject);
            tray[index] = null;

            if (!ClearLines(mid, p.color))
            {
                Pop("+" + p.cells.Length, mid, p.color, 48);
                combo = 0; // the meter says so, quietly
            }
            if (tray[0] == null && tray[1] == null && tray[2] == null)
            {
                Deal();
                Sfx.Play(Cue.Whoosh, 0.4f, 1.2f);
                Sfx.Play(Cue.Pop, 0.4f, 1.1f);
                foreach (var t in tray) if (t != null) t.node.SetScale(0.05f); // they pop up to size as they settle
            }
            RefreshTray();

            foreach (var t in tray)
                if (t != null && FitsAnywhere(t.cells)) return;
            gameOver = true;
            endTimer = GreyTime;
            Say("No room!", GridCentre, Theme.Bad, 110, must: true);
            Sfx.Play(Cue.Error, 0.8f, 0.8f);
            Haptics.Medium();
        }

        /// <summary>Clears full lines. Returns false when nothing cleared.</summary>
        bool ClearLines(Vector2 where, Color pieceColour)
        {
            var clear = new bool[N, N];
            var lines = 0;
            var before = 0;
            foreach (var f in filled) if (f) before++;
            var cleared = new bool[2 * N];
            for (var i = 0; i < N; i++)
            {
                bool row = true, col = true;
                for (var j = 0; j < N; j++)
                {
                    row &= filled[j, i];
                    col &= filled[i, j];
                }
                for (var j = 0; j < N; j++)
                {
                    if (row) clear[j, i] = true;
                    if (col) clear[i, j] = true;
                }
                if (row) lines++;
                if (col) lines++;
                cleared[i] = row;
                cleared[N + i] = col;
            }
            if (lines == 0) return false;

            // the cleared lines flash their glow
            for (var i = 0; i < cleared.Length; i++) if (cleared[i]) glowFlash[i] = 0.5f;

            // the cleared blocks take the placed piece's colour for a beat, then pop one by one,
            // left to right, each a note higher; a multi-line clear puts a star on every one
            var step = 0;
            for (var x = 0; x < N; x++)
            for (var y = 0; y < N; y++)
            {
                if (!clear[x, y]) continue;
                filled[x, y] = false;
                Paint(x, y, pieceColour);
                cellImages[x, y].SetScale(1.1f);
                Image star = null;
                if (lines >= 2)
                {
                    star = Box(CellPos(x, y), new Vector2(70f, 70f), Color.white, false);
                    star.sprite = Tapzy.UI.Shapes.Star;
                }
                popQueue.Add(new PendingPop { x = x, y = y, step = step, delay = 0.12f + step * PopGap, color = pieceColour, star = star });
                step++;
            }

            combo++;
            var points = LinePay(lines, combo);
            Score += points;
            Haptics.Medium();
            // a sweep that rises with the lines cleared, and a stinger that climbs with the combo
            Sfx.Play(Cue.Whoosh, 0.6f, 1f + 0.15f * lines);
            Flash(Color.white, 0.12f);
            if (combo >= 2) Sfx.Play(Cue.PowerUp, 0.5f, 0.85f + 0.1f * Mathf.Min(combo, 8), false);
            Pop("+" + points, where + new Vector2(0f, 60f), Theme.Text, 84 + 14 * Mathf.Min(lines, 4), 0.9f);
            meter.Tick(0f, combo, -1);
            Burst(meter.Newest, meter.Colour, 8 + 2 * Mathf.Min(combo, 6), 420f, 20f, 0.5f);
            comboPunchLocal = 1f;

            if (lines >= 2 || combo >= 3)
                Praise(Mathf.Min(lines - 1 + (combo >= 3 ? 1 : 0) + (combo >= 5 ? 1 : 0), 5), GridCentre + new Vector2(0f, 160f));
            if (lines >= 2)
            {
                Flash(Color.white, 0.18f + 0.05f * lines);
                HitStop(0.04f + 0.01f * lines);
                Shake(8f + 4f * lines, 0.25f);
                Sfx.Play(Cue.Jingle, 0.8f);
            }
            else Sfx.Play(Cue.Glass, 0.5f);

            var empty = true;
            foreach (var f in filled) empty &= !f;
            if (empty)
            {
                Score += PerfectBonus;
                Banner("PERFECT CLEAR!", BannerKind.Gold, "+" + PerfectBonus, GridCentre.y + 120f);
                Confetti();
                for (var i = 0; i < palette.Length; i++)
                    Burst(GridCentre + new Vector2(Rand(-380f, 380f), Rand(-200f, 300f)), palette[i], 16, 900f, 26f, 1.1f, 1400f);
                Flash(Theme.Coin, 0.4f);
                HitStop(0.08f);
            }
            else if (before >= ComebackFill && lines >= 2 && Elapsed - lastComeback > ComebackGap)
            {
                // a crowded board rescued by a big clear
                lastComeback = Elapsed;
                Banner("Legendary Comeback", BannerKind.Gold, null, GridCentre.y + 120f);
                Flash(Theme.Coin, 0.3f);
            }
            return true;
        }

        void TickPops(float dt)
        {
            for (var i = popQueue.Count - 1; i >= 0; i--)
            {
                var p = popQueue[i];
                p.delay -= dt;
                if (p.delay > 0f) continue;
                popQueue.RemoveAt(i);
                Burst(CellPos(p.x, p.y), p.color, 6, 380f, 22f, 0.45f, 900f);
                if (p.star != null)
                {
                    Burst(CellPos(p.x, p.y), Color.white, 4, 300f, 14f, 0.4f);
                    Destroy(p.star.gameObject);
                }
                Sfx.Rise(p.step, 520f, 0.04f, 0.16f);
                if (!filled[p.x, p.y]) Paint(p.x, p.y, EmptyCell); // unless a new piece already sits there
            }
            for (var x = 0; x < N; x++)
            for (var y = 0; y < N; y++)
            {
                var img = cellImages[x, y];
                var s = img.transform.localScale.x;
                if (s != 1f) img.SetScale(Mathf.MoveTowards(s, 1f, dt * 1.5f));
            }
        }

        /// <summary>Line glows (rainbow while a line would clear, a bright flash when it does) and the combo diamond.</summary>
        void TickGlow(float dt)
        {
            for (var i = 0; i < lineGlow.Length; i++)
            {
                glowFlash[i] = Mathf.Max(0f, glowFlash[i] - dt);
                var hue = Mathf.Repeat(Elapsed * 0.6f + i * 0.07f, 1f);
                var rainbow = Color.HSVToRGB(hue, 0.55f, 1f);
                var a = glowFlash[i] > 0f ? glowFlash[i] / 0.5f : glowLit[i] && dragging >= 0 ? 0.55f + 0.3f * Mathf.Sin(Elapsed * 12f) : 0f;
                lineGlow[i].color = rainbow.Alpha(a);
            }
            if (comboGlow == null) return;
            comboPunchLocal = Mathf.Max(0f, comboPunchLocal - dt * 3f);
            var level = Mathf.Clamp01(combo / 6f);
            var want = combo >= 1 ? 0.25f + 0.45f * level : 0f;
            var colour = Color.Lerp(Theme.Hex("3E74E8"), Theme.Diamond, level);
            var current = comboGlow.color.a;
            comboGlow.color = colour.Alpha(Mathf.MoveTowards(current, want, dt * 1.5f));
            comboCore.color = Color.white.Alpha(comboGlow.color.a * 0.35f);
            comboGlow.SetScale(1f + 0.25f * comboPunchLocal + 0.04f * Mathf.Sin(Elapsed * 4f) * level);
        }

        /// <summary>The revive: the three fullest rows are cleared, the board lights up again, and the tray is dealt afresh if nothing fits.</summary>
        protected override void OnContinue()
        {
            gameOver = false;
            greyRows = 0;
            var rows = new List<int>();
            for (var y = 0; y < N; y++) rows.Add(y);
            rows.Sort((a, b) => Count(b).CompareTo(Count(a)));
            for (var r = 0; r < 3; r++)
            {
                var y = rows[r];
                for (var x = 0; x < N; x++)
                {
                    if (!filled[x, y]) continue;
                    filled[x, y] = false;
                    Burst(CellPos(x, y), cellColours[x, y], 5, 380f, 20f, 0.45f, 900f);
                    Paint(x, y, EmptyCell);
                }
                glowFlash[y] = 0.5f;
            }
            for (var x = 0; x < N; x++)
            for (var y = 0; y < N; y++)
                Paint(x, y, filled[x, y] ? cellColours[x, y] : EmptyCell); // undo the grey-out
            // the pieces left are kept only if they can all still be placed: a revive must be worth its ad
            var held = new List<int>();
            foreach (var t in tray) if (t != null) held.Add(t.shape);
            if (held.Count == 0 || !CanPlaceAll(Board(), held))
            {
                for (var i = 0; i < tray.Length; i++)
                    if (tray[i] != null)
                    {
                        Destroy(tray[i].node.gameObject);
                        tray[i] = null;
                    }
                Deal();
            }
            RefreshTray();
            Shake(10f, 0.2f);

            int Count(int y)
            {
                var n = 0;
                for (var x = 0; x < N; x++) if (filled[x, y]) n++;
                return n;
            }
        }

        /// <summary>Screenshot tool only (DevCapture): a half-full board with a line one block short, and a combo going.</summary>
        void DevShowcase()
        {
            var rnd = new System.Random(7);
            for (var x = 0; x < N; x++)
            for (var y = 0; y < N; y++)
            {
                var on = y == 3 ? x != 5 : y < 3 ? rnd.NextDouble() < 0.7 : y < 6 && rnd.NextDouble() < 0.35;
                if (!on) continue;
                filled[x, y] = true;
                Paint(x, y, palette[(x * 3 + y * 5) % palette.Length]);
            }
            combo = 3;
            glowLit[3] = true;
            dragging = 0;
            RefreshTray();
        }

        /// <summary>Over 75% full, the background slowly pulses red.</summary>
        void TickDanger(float dt)
        {
            var count = 0;
            foreach (var f in filled) if (f) count++;
            var want = count >= N * N * DangerFill ? 1f : 0f;
            dangerLevel = Mathf.MoveTowards(dangerLevel, want, dt * 1.5f);
            danger.color = Theme.Bad.Alpha(dangerLevel * (0.08f + 0.1f * (0.5f + 0.5f * Mathf.Sin(Elapsed * 3f))));
            // a low heartbeat while the board is nearly full
            heartLeft -= dt;
            if (dangerLevel > 0.6f && !gameOver && heartLeft <= 0f)
            {
                Sfx.Play(Cue.Heartbeat, 0.55f * dangerLevel, 1f, false);
                heartLeft = 0.95f;
            }
        }

        void Deal()
        {
            var board = Board();
            var pick = new int[3];
            var ok = false;
            for (var attempt = 0; attempt < 12 && !ok; attempt++)
            {
                for (var i = 0; i < 3; i++) pick[i] = PickShape();
                ok = CanPlaceAll(board, pick);
            }
            if (!ok) BuildDeal(board, pick);
            for (var i = 0; i < 3; i++) tray[i] = MakePiece(pick[i], new Vector2(SlotX[i], TrayY));
        }

        /// <summary>
        /// A crowded board where chance found nothing: play three pieces out on it and deal those. There is
        /// always one that fits, since a board with no empty cell would have cleared.
        /// </summary>
        void BuildDeal(ulong board, int[] pick)
        {
            var fits = new List<int>();
            var spots = new List<ulong>();
            for (var i = 0; i < 3; i++)
            {
                fits.Clear();
                for (var s = 0; s < Shapes.Length; s++)
                    if (System.Array.Exists(Spots[s], m => (m & board) == 0)) fits.Add(s);
                pick[i] = fits[Rand(0, fits.Count)];
                spots.Clear();
                foreach (var m in Spots[pick[i]]) if ((m & board) == 0) spots.Add(m);
                board = ClearFull(board | spots[Rand(0, spots.Count)]);
            }
            for (var i = 2; i > 0; i--) // the order they were found in would give the answer away
            {
                var k = Rand(0, i + 1);
                (pick[i], pick[k]) = (pick[k], pick[i]);
            }
        }

        // ----- can a hand be placed? -----

        static ulong[][] BuildSpots()
        {
            var result = new ulong[Shapes.Length][];
            for (var s = 0; s < Shapes.Length; s++)
            {
                var list = new List<ulong>();
                for (var oy = 0; oy < N; oy++)
                for (var ox = 0; ox < N; ox++)
                {
                    var mask = 0ul;
                    var inside = true;
                    foreach (var c in Shapes[s])
                    {
                        int x = ox + c.x, y = oy + c.y;
                        inside &= x < N && y < N;
                        if (inside) mask |= 1ul << (y * N + x);
                    }
                    if (inside) list.Add(mask);
                }
                result[s] = list.ToArray();
            }
            return result;
        }

        ulong Board()
        {
            var b = 0ul;
            for (var x = 0; x < N; x++)
            for (var y = 0; y < N; y++)
                if (filled[x, y]) b |= 1ul << (y * N + x);
            return b;
        }

        /// <summary>Clears the full rows and columns, as a placement does.</summary>
        static ulong ClearFull(ulong board)
        {
            var clear = 0ul;
            for (var i = 0; i < N; i++)
            {
                var row = 0xFFul << (i * N);
                var col = 0x0101010101010101ul << i;
                if ((board & row) == row) clear |= row;
                if ((board & col) == col) clear |= col;
            }
            return board & ~clear;
        }

        /// <summary>True if every one of these shapes can be placed, in some order, with lines clearing along the way.</summary>
        static bool CanPlaceAll(ulong board, IList<int> shapes, int used = 0)
        {
            if (used == (1 << shapes.Count) - 1) return true;
            for (var i = 0; i < shapes.Count; i++)
            {
                if ((used & (1 << i)) != 0) continue;
                foreach (var spot in Spots[shapes[i]])
                    if ((spot & board) == 0 && CanPlaceAll(ClearFull(board | spot), shapes, used | (1 << i))) return true;
            }
            return false;
        }

        // Big shapes (5 cells or more) come up half as often, so the board does not jam in the first minute.
        int PickShape()
        {
            var index = Rand(0, Shapes.Length);
            if (Shapes[index].Length >= 5 && Rng.NextDouble() < 0.5) index = Rand(0, Shapes.Length);
            return index;
        }

        Piece MakePiece(int shape, Vector2 pos)
        {
            var cells = Shapes[shape];
            var p = new Piece { shape = shape, cells = cells, color = palette[Rand(0, palette.Length)] };
            foreach (var c in cells)
            {
                p.w = Mathf.Max(p.w, c.x + 1);
                p.h = Mathf.Max(p.h, c.y + 1);
            }
            p.rest = Mathf.Min(LargestInTray, (SlotW - 26f) / (p.w * Pitch), (SlotH - 30f) / (p.h * Pitch));
            p.node = Ui.Node(Field, "Piece", pos, new Vector2(p.w * Pitch, p.h * Pitch));
            p.node.SetScale(0f); // grows into its slot
            foreach (var c in cells)
            {
                var local = new Vector2((c.x - (p.w - 1) * 0.5f) * Pitch, (c.y - (p.h - 1) * 0.5f) * Pitch);
                var img = Ui.Box(p.node, p.color, local, new Vector2(CellSize, CellSize), null, false);
                Bevel(img);
                p.images.Add(img);
            }
            return p;
        }

        // Shapes that fit nowhere are drawn dimmed.
        void RefreshTray()
        {
            foreach (var p in tray)
            {
                if (p == null) continue;
                var c = FitsAnywhere(p.cells) ? p.color : p.color.Alpha(0.3f);
                foreach (var img in p.images) img.color = c;
            }
        }
    }
}
