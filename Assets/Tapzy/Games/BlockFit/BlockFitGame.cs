using System.Collections.Generic;
using Tapzy.GameKit;
using Tapzy.UI;
using UnityEngine;
using UnityEngine.UI;

namespace Tapzy.Games.BlockFit
{
    /// <summary>
    /// Block Burst: drag the three offered pieces onto an 8x8 grid; a full row or column clears.
    /// The round ends when none of the offered pieces fits.
    ///
    /// Score: 1 per block placed; a clear pays 10 x lines² times the combo (clears on consecutive
    /// placements); a Perfect Clear (empty board) adds 300. Diamonds at 1,500 and 4,000 points.
    ///
    /// Feel (GDD): the piece lifts above the thumb with a ghost preview; lines that would clear light
    /// up before the drop; cleared blocks pop one by one with a rising note; "Combo x3" grows and
    /// shakes harder each step; "Double!", "Triple!", "Mega!"; confetti on a Perfect Clear; the
    /// background pulses red when the grid is over 75% full.
    /// </summary>
    [MiniGame("block_fit", "Block Burst", Kind = "Arcade", Colour = "4A6CF7", Order = 1, DiamondLimit = 5, Target1 = 1500, Target2 = 4000,
        MaxScorePerSecond = 60f, ScoreBase = 600f, MinDuration = 5f, MissionScore = 250)]
    public class BlockFitGame : MiniGameBase
    {
        /// <summary>Block colours: the Blocks skin's palette (colour only; blocks have no colour rules).</summary>
        Color[] palette = Theme.Palette;

        static Color[] Hexes(params string[] hex) => System.Array.ConvertAll(hex, Theme.Hex);

        const int N = 8;
        const float Pitch = 120f;
        const float CellSize = 112f;
        const float TrayScale = 0.5f;
        const float TrayY = -640f;
        const float PickRadius = 170f;
        const float DragLift = 220f;
        const int PerfectBonus = 300;
        const float DangerFill = 0.75f;
        const float PopGap = 0.028f;
        static readonly Vector2 GridCentre = new Vector2(0f, 180f);
        static readonly float[] SlotX = { -340f, 0f, 340f };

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

        class Piece
        {
            public Vector2Int[] cells;
            public int w, h;
            public Color color;
            public RectTransform node;
            public readonly List<Image> images = new List<Image>();
        }

        /// <summary>A cleared block waiting for its turn to pop.</summary>
        class PendingPop { public int x, y, step; public float delay; public Color color; }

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

        protected override string Hint => "Drag shapes. Fill lines.";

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
            palette = SkinOf("Blocks") switch
            {
                "pastel_blocks" => Hexes("FFB3C7", "B3E5FF", "C8F7C5", "FFF1A8", "D9C2FF", "FFD1A8"),
                "wooden_blocks" => Hexes("C8935A", "A9713D", "E0B27A", "8B5A2B", "D9A066", "B07A47"),
                "jelly_blocks" => Hexes("FF4D8D", "4DD8FF", "7CFF8A", "FFE14D", "C07CFF", "FF9A4D"),
                "neon_blocks" => Hexes("FF2BD6", "00F0FF", "39FF14", "FFF000", "B026FF", "FF6A00"),
                "galaxy_blocks" => Hexes("6E3BD8", "3A2A8C", "9B5CFF", "2F5BD3", "C04AE0", "5B3FD0"),
                _ => Theme.Palette
            };
            danger = Box(Vector2.zero, new Vector2(Ui.W, Ui.H), Theme.Bad.Alpha(0f), false);
            danger.raycastTarget = false;
            Box(GridCentre, new Vector2(N * Pitch + 30f, N * Pitch + 30f), Theme.Dark);
            for (var x = 0; x < N; x++)
            for (var y = 0; y < N; y++)
            {
                cellColours[x, y] = Theme.Panel;
                cellImages[x, y] = Box(CellPos(x, y), new Vector2(CellSize, CellSize), Theme.Panel);
            }
            for (var i = 0; i < 9; i++)
            {
                var g = Box(Vector2.zero, new Vector2(CellSize, CellSize), Color.white);
                g.Show(false);
                ghost.Add(g);
            }
            Deal();
            RefreshTray();
        }

        protected override void OnTick(float dt)
        {
            TickPops(dt);
            TickDanger(dt);
            if (gameOver)
            {
                endTimer -= dt;
                // the board greys out from the top, row by row, each a note lower
                var rows = Mathf.Min(N, Mathf.FloorToInt((1f - endTimer / GreyTime) * (N + 1)));
                while (greyRows < rows)
                {
                    var y = N - 1 - greyRows;
                    for (var x = 0; x < N; x++)
                        if (filled[x, y]) cellImages[x, y].color = Color.Lerp(cellColours[x, y], Theme.PanelLight, 0.75f);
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
                if (wobbleLeft > 0f) wobbleLeft = 0f;
                if (PointerUp)
                {
                    var index = dragging;
                    dragging = -1;
                    ShowGhost(p, origin, false);
                    LightLines(null, origin);
                    if (fits) Place(index, origin);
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
                var scale = drag ? 1f : TrayScale;
                p.node.SetPos(Vector2.Lerp(p.node.GetPos(), goal, k));
                p.node.SetScale(Mathf.Lerp(p.node.localScale.x, scale, k));
                p.node.SetRot(i == wobbleIndex && wobbleLeft > 0f ? Mathf.Sin(wobbleLeft * 50f) * 14f * wobbleLeft / 0.4f : 0f);
            }
        }

        void PickUp()
        {
            wobbleLeft = 0f;
            var best = -1;
            var bestDist = PickRadius;
            for (var i = 0; i < tray.Length; i++)
            {
                if (tray[i] == null) continue;
                var d = Vector2.Distance(PointerDownPos, new Vector2(SlotX[i], TrayY));
                if (d > bestDist) continue;
                best = i;
                bestDist = d;
            }
            if (best < 0) return;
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
                }
            }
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

        void Paint(int x, int y, Color c)
        {
            cellColours[x, y] = c;
            cellImages[x, y].color = c;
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

            if (!ClearLines(mid))
            {
                Pop("+" + p.cells.Length, mid, p.color, 48);
                if (combo >= 2) BreakCombo(); // a combo break fades quietly
                combo = 0;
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
            Pop("No room!", new Vector2(0f, TrayY + 200f), Theme.Bad, 80);
            Sfx.Play(Cue.Error, 0.8f, 0.8f);
            Haptics.Medium();
        }

        /// <summary>Clears full lines. Returns false when nothing cleared.</summary>
        bool ClearLines(Vector2 where)
        {
            var clear = new bool[N, N];
            var lines = 0;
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
            }
            if (lines == 0) return false;

            // blocks pop one by one, left to right, each a note higher
            var step = 0;
            for (var x = 0; x < N; x++)
            for (var y = 0; y < N; y++)
            {
                if (!clear[x, y]) continue;
                filled[x, y] = false;
                popQueue.Add(new PendingPop { x = x, y = y, step = step, delay = step * PopGap, color = cellColours[x, y] });
                step++;
            }

            combo++;
            var points = 10 * lines * lines * Mathf.Max(1, combo);
            Score += points;
            Haptics.Medium();
            // a sweep that rises with the lines cleared, and a stinger that climbs with the combo
            Sfx.Play(Cue.Whoosh, 0.6f, 1f + 0.15f * lines);
            Flash(Color.white, 0.12f);
            if (combo >= 2) Sfx.Play(Cue.PowerUp, 0.5f, 0.85f + 0.1f * Mathf.Min(combo, 8), false);
            Pop("+" + points, where + new Vector2(0f, 60f), Theme.Text, 84);
            if (combo >= 2) ShowCombo(combo);

            if (lines >= 2)
            {
                var word = lines == 2 ? "Double!" : lines == 3 ? "Triple!" : "Mega!";
                Pop(word, GridCentre + new Vector2(0f, 160f), lines >= 4 ? Theme.Flame : Theme.Coin, 110);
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
                Pop("Perfect Clear! +" + PerfectBonus, GridCentre, Theme.Coin, 96);
                for (var i = 0; i < palette.Length; i++)
                    Burst(GridCentre + new Vector2(Rand(-380f, 380f), Rand(-200f, 300f)), palette[i], 16, 900f, 26f, 1.1f, 1400f);
                Flash(Theme.Coin, 0.4f);
                HitStop(0.08f);
                Haptics.Strong();
                Sfx.Play(Cue.Win, 0.9f);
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
                Sfx.Rise(p.step, 520f, 0.04f, 0.16f);
                if (!filled[p.x, p.y]) Paint(p.x, p.y, Theme.Panel); // unless a new piece already sits there
            }
            for (var x = 0; x < N; x++)
            for (var y = 0; y < N; y++)
            {
                var img = cellImages[x, y];
                var s = img.transform.localScale.x;
                if (s != 1f) img.SetScale(Mathf.MoveTowards(s, 1f, dt * 1.5f));
            }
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
            var pick = new int[3];
            for (var attempt = 0; attempt < 12; attempt++)
            {
                var ok = false;
                for (var i = 0; i < 3; i++)
                {
                    pick[i] = PickShape();
                    ok |= FitsAnywhere(Shapes[pick[i]]);
                }
                if (ok) break;
            }
            for (var i = 0; i < 3; i++) tray[i] = MakePiece(Shapes[pick[i]], new Vector2(SlotX[i], TrayY));
        }

        // Big shapes (5 cells or more) come up half as often, so the board does not jam in the first minute.
        int PickShape()
        {
            var index = Rand(0, Shapes.Length);
            if (Shapes[index].Length >= 5 && Rng.NextDouble() < 0.5) index = Rand(0, Shapes.Length);
            return index;
        }

        Piece MakePiece(Vector2Int[] cells, Vector2 pos)
        {
            var p = new Piece { cells = cells, color = palette[Rand(0, palette.Length)] };
            foreach (var c in cells)
            {
                p.w = Mathf.Max(p.w, c.x + 1);
                p.h = Mathf.Max(p.h, c.y + 1);
            }
            p.node = Ui.Node(Field, "Piece", pos, new Vector2(p.w * Pitch, p.h * Pitch));
            p.node.SetScale(0f); // grows into its slot
            foreach (var c in cells)
            {
                var local = new Vector2((c.x - (p.w - 1) * 0.5f) * Pitch, (c.y - (p.h - 1) * 0.5f) * Pitch);
                p.images.Add(Ui.Box(p.node, p.color, local, new Vector2(CellSize, CellSize)));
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
