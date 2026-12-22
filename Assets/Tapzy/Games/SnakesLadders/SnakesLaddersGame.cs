using System.Collections.Generic;
using Tapzy.Contract;
using Tapzy.GameKit;
using Tapzy.GameKit.Match;
using Tapzy.UI;
using UnityEngine;
using UnityEngine.UI;

namespace Tapzy.Games.SnakesLadders
{
    /// <summary>
    /// Classic Snakes &amp; Ladders: a 100-square board, 2 to 4 players (bots or pass-and-play), one die,
    /// and an exact roll to land on 100. Ladders carry you up, snakes swallow you and slide you down.
    /// There are no decisions, so a bot only adds personality: a short think and the odd emote.
    ///
    /// Feel (GDD): the snake swallow gets the most animation time; the camera follows the active
    /// token and zooms out between turns; "Phew!" one square before a snake head, "So close!" one
    /// square before a ladder. The free board themes rotate weekly, and each has its own backdrop
    /// (ArtPrompts/draw_snakes.py). The winner is crowned on square 100 and dances there.
    ///
    /// Score (the phone's first player): 5 per square gained (ladders included), 300 for winning plus 5 per square of lead.
    /// </summary>
    [MiniGame("snakes_ladders", "Snakes & Ladders", Kind = "Board", Colour = "3DDC84", Order = 8, DiamondLimit = 3, WinMedium = 1, WinHard = 1, WinOnline = 2,
        BotLevels = false, MaxBots = 3, PassAndPlay = true, Online = true,
        MaxScorePerSecond = 20f, ScoreBase = 600f, MinDuration = 30f, MissionScore = 200)]
    public class SnakesLaddersGame : MiniGameBase
    {
        const int Side = 10, Last = Side * Side;
        const int MaxTurns = 400;
        const float Cell = 100f;
        const float Half = Side * Cell * 0.5f + 12f;
        const float TurnSeconds = 8f;
        const int IdleLimit = 3;
        const float Zoom = 1.45f;
        const float RingSize = 320f, DieSize = 170f;
        const float HopSeconds = 0.13f, RungSeconds = 0.09f, SwallowSeconds = 1.9f;

        static readonly Vector2 BoardCentre = new Vector2(0f, 205f);
        static readonly Vector2 DiePos = new Vector2(0f, -640f);
        static readonly string[] Emotes = { "Nice!", "Haha!", "Wow!", "Grr!", "GG", "Hurry!" };

        // pips: top-left, top-right, mid-left, mid-right, bottom-left, bottom-right, centre
        static readonly bool[][] Faces =
        {
            new[] { false, false, false, false, false, false, true },
            new[] { true, false, false, false, false, true, false },
            new[] { true, false, false, false, false, true, true },
            new[] { true, true, false, false, true, true, false },
            new[] { true, true, false, false, true, true, true },
            new[] { true, true, true, true, true, true, false }
        };

        /// <summary>A weekly board look. Cosmetic only (ground rule 7).</summary>
        struct BoardTheme
        {
            public string name;
            public Color cellA, cellB, frame, number, ladder;
            public Color[] snakes;
        }

        static readonly BoardTheme[] Themes =
        {
            new BoardTheme
            {
                name = "Jungle", cellA = Theme.Hex("2E7D4F"), cellB = Theme.Hex("3FA266"), frame = Theme.Hex("1E4D33"),
                number = Theme.Hex("CFF5DC"), ladder = Theme.Hex("E8B04A"),
                snakes = new[] { Theme.Hex("FF5A5A"), Theme.Hex("FFB347"), Theme.Hex("B56BFF"), Theme.Hex("4FC3F7") }
            },
            new BoardTheme
            {
                name = "Candy", cellA = Theme.Hex("F48FB1"), cellB = Theme.Hex("F8BBD0"), frame = Theme.Hex("AD1457"),
                number = Theme.Hex("6A1B4D"), ladder = Theme.Hex("8D6E63"),
                snakes = new[] { Theme.Hex("7E57C2"), Theme.Hex("26A69A"), Theme.Hex("FF7043"), Theme.Hex("42A5F5") }
            },
            new BoardTheme
            {
                name = "Space", cellA = Theme.Hex("283593"), cellB = Theme.Hex("3949AB"), frame = Theme.Hex("12123A"),
                number = Theme.Hex("B9B0E8"), ladder = Theme.Hex("B0BEC5"),
                snakes = new[] { Theme.Hex("FF4D6D"), Theme.Hex("3DDC84"), Theme.Hex("FFC233"), Theme.Hex("3FE0F5") }
            },
            new BoardTheme
            {
                name = "Desert", cellA = Theme.Hex("D9A35B"), cellB = Theme.Hex("E8BE7D"), frame = Theme.Hex("8A5A2B"),
                number = Theme.Hex("5A3A1A"), ladder = Theme.Hex("6D4C41"),
                snakes = new[] { Theme.Hex("2E7D32"), Theme.Hex("C62828"), Theme.Hex("6A1B9A"), Theme.Hex("1565C0") }
            }
        };

        /// <summary>The free looks rotate weekly; Space and Desert are board skins from the shop.</summary>
        const int FreeThemes = 2;
        const int SpaceTheme = 2, DesertTheme = 3;

        /// <summary>Snake skins replace every theme's snake colours.</summary>
        static readonly Color[] CoralSnakes = { Theme.Hex("FF7F6E"), Theme.Hex("FF9E80"), Theme.Hex("F06292"), Theme.Hex("FFAB91") };
        static readonly Color[] NeonSnakes = { Theme.Hex("3FE0F5"), Theme.Hex("FF4DB8"), Theme.Hex("A6F04A"), Theme.Hex("FFE14D") };

        enum Phase { Roll, Rolling, Hopping, Climb, Swallow, Pause, Over }

        class Snake
        {
            public int head, tail;
            public Vector2[] path;      // board positions from the head (0) to the tail end
            public Image[] segments;    // one per path point
            public Image headImage, mouth;
        }

        class Ladder
        {
            public int foot, top;
            public int rungs;
        }

        int players;
        string[] names;
        Color[] colours;
        int[] square;
        Vector2[] shown;
        Image[] tokens;
        Text[] tallies;
        readonly int[] jump = new int[Last + 1];   // where a square's snake or ladder leads, 0 for none
        readonly List<Snake> snakes = new List<Snake>();
        readonly List<Ladder> ladders = new List<Ladder>();
        readonly Image[] pips = new Image[7];
        BoardTheme look;
        Color[] snakeColours;
        Color dieTint = Color.white;

        TurnManager<int> match;
        OnlineLink<int> online;
        Phase phase = Phase.Pause;
        int turn, turnsTaken, roll = 1, stepsLeft;
        float timer, flicker, squash, phaseT;
        int tumble;
        Snake swallowing;
        Ladder climbing;
        int climbRung;
        bool won;
        int champion = -1;       // the seat that won, once somebody has
        float fireworkLeft;
        System.Action afterPause;

        RectTransform board;
        float zoom = 1f;
        Vector2 focus;
        Image dieBack, dieBox, ring, ringBack, bulge;
        Text status, rollHint, emote;
        float emoteLeft;

        protected override string Hint => "Roll. Exact roll to land on 100.";

        bool LocalTurn => match != null && match.CurrentPlayer is LocalPlayer<int> lp && lp.MyTurn;

        // ---------- setup ----------

        protected override void OnStart()
        {
            players = Mode.Seats(2, 4);
            var seats = Seats.For<int>(Mode, players, Rng, _ => 0); // a bot's only move is to roll
            names = new string[players];
            colours = new Color[players];
            square = new int[players];
            shown = new Vector2[players];
            tokens = new Image[players];
            tallies = new Text[players];
            var palette = new[] { Theme.Palette[1], Theme.Palette[0], Theme.Palette[3], Theme.Palette[4] };
            for (var p = 0; p < players; p++)
            {
                names[p] = p == MySeat && Mode.play != GameMode.PassAndPlay ? "YOU" : seats[p].Name;
                colours[p] = palette[p];
            }

            match = new TurnManager<int>(seats, (seat, _) => StartRoll(), TurnSeconds);
            match.TurnStarted += OnTurnStarted;
            match.TimedOut += OnTimedOut;
            match.Timer.WarningTick += s => { if (LocalTurn) Sfx.Play(Cue.Tick, 0.6f, 1.2f, false); };
            // online: every move is a roll, and the server rolls it; an absent player gets a stand-in
            if (OnlinePlay)
                online = new OnlineLink<int>(match, _ => true,
                    seat => new BotPlayer<int>(new Bot(names[seat] + "'s stand-in", BotPreset.Medium), _ => 0));

            // the free theme changes every Monday, the same for everyone; a board skin overrides it
            var week = (int)((System.DateTime.Now.Date - new System.DateTime(2026, 1, 5)).TotalDays / 7.0);
            var boardSkin = SkinOf("Board");
            look = boardSkin == "space_board" ? Themes[SpaceTheme]
                : boardSkin == "desert_board" ? Themes[DesertTheme]
                : Themes[((week % FreeThemes) + FreeThemes) % FreeThemes];
            snakeColours = SkinOf("Snake") == "coral_snakes" ? CoralSnakes : SkinOf("Snake") == "neon_snakes" ? NeonSnakes : look.snakes;
            dieTint = SkinColour("Dice") ?? Color.white;
            SetBackdrop("snakes_bg_" + look.name.ToLowerInvariant());

            PlaceSnakesAndLadders();
            BuildBoard();
            BuildDie();

            for (var p = players - 1; p >= 0; p--)
            {
                square[p] = 1;
                // the rendered pawn is white and takes the player's colour; without it, a ringed disc
                var pawn = Art.Get("snake_token");
                if (pawn != null)
                {
                    tokens[p] = Ui.Disc(board, colours[p], Vector2.zero, 80f);
                    tokens[p].sprite = pawn;
                    tokens[p].preserveAspect = true;
                }
                else
                {
                    tokens[p] = Ui.Disc(board, Theme.Dark, Vector2.zero, 62f);
                    Ui.Disc(tokens[p].transform, colours[p], Vector2.zero, 50f);
                }
                if (p == MySeat && Mode.play != GameMode.PassAndPlay)
                    Ui.Label(tokens[p].transform, "YOU", 18, pawn != null ? Theme.Text : Theme.Dark,
                        pawn != null ? new Vector2(0f, -42f) : Vector2.zero, new Vector2(70f, 26f));
                shown[p] = TokenSpot(p, 1);
            }
            bulge = Ui.Disc(board, Color.white, Vector2.zero, 44f);
            bulge.Show(false);

            var w = 1040f / players;
            for (var p = 0; p < players; p++)
                tallies[p] = Ui.Label(Field, "", players > 3 ? 28 : 32, colours[p], new Vector2(-520f + w * (p + 0.5f), -335f), new Vector2(w, 46f));
            emote = Ui.Label(Field, "", 44, Theme.Text, Vector2.zero, new Vector2(300f, 70f), bold: true);
            emote.Show(false);

            ShowTallies();
            StartTurn(0);
            Draw(0f);
        }

        int RowOf(int n) => (n - 1) / Side;

        /// <summary>Board position of square n, origin at the board centre. The path snakes back and forth up the board.</summary>
        Vector2 SquarePos(int n)
        {
            var row = RowOf(n);
            var i = (n - 1) % Side;
            var col = row % 2 == 0 ? i : Side - 1 - i;
            return new Vector2((col - 4.5f) * Cell, (row - 4.5f) * Cell);
        }

        Vector2 TokenSpot(int seat, int n)
        {
            // fan out when tokens share a square
            int sharing = 0, order = 0;
            for (var p = 0; p < players; p++)
            {
                if (square[p] != n) continue;
                if (p == seat) order = sharing;
                sharing++;
            }
            if (sharing <= 1) return SquarePos(n);
            var angle = 2f * Mathf.PI * order / sharing + 0.8f;
            return SquarePos(n) + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * 20f;
        }

        /// <summary>Board position to Field position, through the camera zoom.</summary>
        Vector2 ToField(Vector2 boardPos) => BoardCentre + board.anchoredPosition + boardPos * zoom;

        /// <summary>Six ladders and six snakes, none sharing a square, each spanning at least one row.</summary>
        void PlaceSnakesAndLadders()
        {
            var taken = new HashSet<int> { 1, Last };
            int l = 0, s = 0;
            for (var tries = 0; tries < 5000 && (l < 6 || s < 6); tries++)
            {
                var up = l < 6 && (s >= 6 || tries % 2 == 0);
                var low = Rand(2, Last - 8);
                var high = low + Rand(8, 40);
                if (high >= Last || RowOf(high) == RowOf(low) || taken.Contains(low) || taken.Contains(high)) continue;
                if (!up && high > Last - 6 && snakes.Exists(x => x.head > Last - 6)) continue; // at most one snake waiting near the finish
                taken.Add(low);
                taken.Add(high);
                if (up)
                {
                    jump[low] = high;
                    ladders.Add(new Ladder { foot = low, top = high });
                    l++;
                }
                else
                {
                    jump[high] = low;
                    snakes.Add(new Snake { head = high, tail = low });
                    s++;
                }
            }
        }

        void BuildBoard()
        {
            var view = Ui.Node(Field, "BoardView", BoardCentre, new Vector2(Half * 2f, Half * 2f));
            view.gameObject.AddComponent<RectMask2D>();
            Ui.Box(view, look.frame, Vector2.zero, new Vector2(Half * 2f, Half * 2f));
            board = Ui.Node(view, "Board", Vector2.zero, new Vector2(Half * 2f, Half * 2f));

            for (var n = 1; n <= Last; n++)
            {
                var pos = SquarePos(n);
                var colour = n == Last ? Theme.Coin : (RowOf(n) + (n - 1) % Side) % 2 == 0 ? look.cellA : look.cellB;
                Ui.Box(board, colour, pos, new Vector2(Cell - 4f, Cell - 4f), null, false);
                Ui.Label(board, n == Last ? "100" : n.ToString(), n == Last ? 36 : 22, n == Last ? Theme.Dark : look.number,
                    pos + (n == Last ? Vector2.zero : new Vector2(-26f, 32f)), new Vector2(80f, 34f), bold: n == Last);
            }

            foreach (var ladder in ladders) DrawLadder(ladder);
            for (var i = 0; i < snakes.Count; i++) DrawSnake(snakes[i], snakeColours[i % snakeColours.Length]);

            Ui.Label(Field, look.name + " board", 26, Theme.Text.Alpha(0.8f), BoardCentre + new Vector2(380f, Half + 22f), new Vector2(300f, 36f));
        }

        void DrawLadder(Ladder ladder)
        {
            var a = SquarePos(ladder.foot);
            var b = SquarePos(ladder.top);
            var along = b - a;
            var length = along.magnitude;
            var dir = along / length;
            var side = new Vector2(-dir.y, dir.x);
            var angle = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg;
            for (var d = 22f; d < length - 14f; d += 30f)
            {
                Ui.Box(board, look.ladder.Shade(0.8f), a + dir * d, new Vector2(8f, 40f), null, false).SetRot(angle);
                ladder.rungs++;
            }
            foreach (var offset in new[] { -18f, 18f })
                Ui.Box(board, look.ladder, a + along * 0.5f + side * offset, new Vector2(length, 9f), null, false).SetRot(angle);
        }

        void DrawSnake(Snake s, Color colour)
        {
            var head = SquarePos(s.head);
            var along = SquarePos(s.tail) - head;
            var length = along.magnitude;
            var dir = along / length;
            var side = new Vector2(-dir.y, dir.x);
            var count = Mathf.CeilToInt(length / 11f);
            s.path = new Vector2[count + 1];
            s.segments = new Image[count + 1];
            for (var i = 0; i <= count; i++)
            {
                var t = i / (float)count;
                var sway = Mathf.Sin(t * Mathf.PI * 3f) * 22f * Mathf.Sin(t * Mathf.PI);
                s.path[i] = head + along * t + side * sway;
            }
            for (var i = count; i >= 1; i--) // tail first, so the head sits on top
            {
                var t = i / (float)count;
                s.segments[i] = Ui.Disc(board, i % 4 < 2 ? colour : colour.Shade(0.8f), s.path[i], Mathf.Lerp(36f, 14f, t));
            }
            s.headImage = Ui.Disc(board, colour, head, 50f);
            s.segments[0] = s.headImage;
            s.mouth = Ui.Disc(s.headImage.transform, Theme.Hex("5A0F1E"), -dir * 14f, 30f);
            s.mouth.SetScale(0f);
            foreach (var offset in new[] { -12f, 12f })
            {
                Ui.Disc(s.headImage.transform, Color.white, -dir * 6f + side * offset, 15f);
                Ui.Disc(s.headImage.transform, Theme.Dark, -dir * 4f + side * offset, 7f);
            }
        }

        void BuildDie()
        {
            // a dark panel under the names, the status and the die: seat colours stay readable on every backdrop
            Box(new Vector2(0f, -385f), new Vector2(1048f, 150f), Theme.Dark.Alpha(0.6f));
            status = Label("", new Vector2(0f, -410f), 48, Theme.Text, 1040f);
            ringBack = Disc(DiePos, RingSize, Theme.PanelLight);
            ring = Disc(DiePos, RingSize, Theme.Coin);
            ring.type = Image.Type.Filled;
            ring.fillMethod = Image.FillMethod.Radial360;
            ring.fillOrigin = (int)Image.Origin360.Top;
            ring.fillClockwise = false;
            Disc(DiePos, RingSize - 76f, look.frame.Shade(0.6f));

            dieBack = Box(DiePos, new Vector2(DieSize + 22f, DieSize + 22f), colours[0]);
            dieBox = Box(DiePos, new Vector2(DieSize, DieSize), dieTint);
            const float o = 44f;
            var spots = new[]
            {
                new Vector2(-o, o), new Vector2(o, o), new Vector2(-o, 0f), new Vector2(o, 0f),
                new Vector2(-o, -o), new Vector2(o, -o), Vector2.zero
            };
            for (var i = 0; i < pips.Length; i++) pips[i] = Ui.Disc(dieBox.transform, Theme.Dark, spots[i], 30f);
            if (DiceArt.Ready) dieBox.rectTransform.sizeDelta = new Vector2(DieSize + 50f, DieSize + 50f); // the render has a margin round the die
            ShowFace(1);

            rollHint = Label("TAP OR SWIPE TO ROLL", new Vector2(0f, -850f), 44, Theme.Coin);
            Ui.Label(Field, "Land exactly on 100 to win", 28, Theme.Text.Alpha(0.8f), new Vector2(0f, -910f), new Vector2(1000f, 40f));
        }

        void ShowFace(int value)
        {
            var face = Faces[Mathf.Clamp(value, 1, 6) - 1];
            var rendered = DiceArt.ShowFace(dieBox, value, dieTint);
            for (var i = 0; i < pips.Length; i++) pips[i].Show(!rendered && face[i]);
        }

        void ShowTallies()
        {
            for (var p = 0; p < players; p++) tallies[p].text = names[p] + "  " + square[p];
        }

        // ---------- turn flow ----------

        void StartTurn(int seat)
        {
            phase = Phase.Roll;
            match.Begin(seat);
        }

        void OnTurnStarted(Turn<int> t)
        {
            turn = t.Seat;
            dieBack.color = colours[turn];
            var local = match.CurrentPlayer.Kind == SeatKind.Local;
            status.text = local
                ? (Mode.play == GameMode.PassAndPlay ? names[turn] + ": roll!" : "Your turn!")
                : names[turn] + " is thinking";
            status.color = colours[turn];
            if (match.NeedsHandOff) Pop("Pass to " + names[turn], new Vector2(0f, 200f), colours[turn], 84);
            if (!local && Random.value < 0.15f) Emote(turn, Emotes[Random.Range(0, Emotes.Length)]);
        }

        void OnTimedOut(int seat)
        {
            if (seat == 0 && Mode.play == GameMode.Bot && match.MissedTurns(0) >= IdleLimit)
            {
                GameOver(-1, "Timed out");
                return;
            }
            match.CurrentTurn.Submit(0); // roll for them
        }

        protected override void OnTick(float dt)
        {
            timer -= dt;
            phaseT += dt;
            online?.Tick();
            match.Tick(dt);

            switch (phase)
            {
                case Phase.Roll:
                    if (LocalTurn && ((PointerDown && PointerDownPos.y < BoardCentre.y - Half) || Swipe != Vector2Int.zero))
                        ((LocalPlayer<int>)match.CurrentPlayer).Submit(0);
                    break;

                case Phase.Rolling:
                    flicker -= dt;
                    if (flicker <= 0f)
                    {
                        flicker = 0.06f;
                        // cosmetic tumble; the real roll comes from the seeded generator
                        if (DiceArt.ShowTumble(dieBox, tumble++, dieTint)) foreach (var pip in pips) pip.Show(false);
                        else
                        {
                            ShowFace(Random.Range(1, 7));
                            dieBox.SetRot(Random.Range(-18f, 18f));
                        }
                    }
                    if (timer <= 0f) AfterRoll();
                    break;

                case Phase.Hopping:
                    TickHop();
                    break;

                case Phase.Climb:
                    TickClimb();
                    break;

                case Phase.Swallow:
                    TickSwallow();
                    break;

                case Phase.Pause:
                    if (timer <= 0f)
                    {
                        var next = afterPause;
                        afterPause = null;
                        next?.Invoke();
                    }
                    break;

                case Phase.Over:
                    if (timer <= 0f) EndRound(won);
                    break;
            }
            Draw(dt);
        }

        void StartRoll()
        {
            phase = Phase.Rolling;
            timer = 0.5f;
            flicker = 0f;
            Sfx.Play(Cue.DiceShake, 0.8f);
            if (match.CurrentPlayer.Kind == SeatKind.Local) Haptics.Light();
        }

        void AfterRoll()
        {
            roll = online != null ? Mathf.Clamp(online.LastDice, 1, 6) : Rand(1, 7); // online, the server rolled it
            ShowFace(roll);
            dieBox.SetRot(0f);
            squash = 1f;
            Sfx.Play(Cue.DiceThrow, 0.9f);
            if (roll == 6) Sfx.Play(Cue.Glass, 0.6f, 1.2f);
            if (match.CurrentPlayer.Kind == SeatKind.Local) Haptics.Medium();

            if (square[turn] + roll > Last)
            {
                // exact roll needed: no move, and say what would have done it
                var need = Last - square[turn];
                Pop("Need " + need + "!", DiePos + new Vector2(0f, 210f), Theme.TextDim, 60);
                turnsTaken++; // counts toward the turn cap too, or players stuck short of 100 could go on for ever
                Pause(0.9f, NextTurn);
                return;
            }
            stepsLeft = roll;
            status.text = names[turn] + (Mode.play != GameMode.PassAndPlay && turn == MySeat ? " move " : " moves ") + roll;
            phase = Phase.Hopping;
            phaseT = 0f;
        }

        void TickHop()
        {
            var from = SquarePos(square[turn]);
            var to = SquarePos(square[turn] + 1);
            var k = Mathf.Clamp01(phaseT / HopSeconds);
            shown[turn] = Vector2.Lerp(from, to, k) + new Vector2(0f, 30f * Mathf.Sin(Mathf.PI * k));
            focus = shown[turn];
            if (k < 1f) return;

            phaseT = 0f;
            square[turn]++;
            stepsLeft--;
            if (turn == MySeat) Score += 5;
            Sfx.Play(Cue.Hop, 0.55f, 0.9f + 0.07f * (roll - stepsLeft), false); // a tap per square, rising with every hop
            if (match.CurrentPlayer.Kind == SeatKind.Local) Haptics.Light();
            if (stepsLeft > 0) return;

            var here = square[turn];
            var to2 = jump[here];
            if (to2 > here)
            {
                climbing = ladders.Find(x => x.foot == here);
                climbRung = 0;
                phase = Phase.Climb;
                phaseT = 0f;
                Pop("Ladder!", ToField(SquarePos(here)) + new Vector2(0f, 70f), Theme.Good, 60);
                return;
            }
            if (to2 != 0)
            {
                swallowing = snakes.Find(x => x.head == here);
                phase = Phase.Swallow;
                phaseT = 0f;
                Pop("Snake!", ToField(SquarePos(here)) + new Vector2(0f, 80f), Theme.Bad, 64);
                Sfx.Play(Cue.Hiss, 0.7f, 0.8f); // the snake hisses as it opens up
                if (match.CurrentPlayer.Kind == SeatKind.Local) Haptics.Medium();
                return;
            }

            // near misses: the square just past this one would have been a snake head, or a ladder foot
            if (here + 1 <= Last && jump[here + 1] != 0)
            {
                var snakeNext = jump[here + 1] < here + 1;
                Pop(snakeNext ? "Phew!" : "So close!", ToField(SquarePos(here)) + new Vector2(0f, 80f), snakeNext ? Theme.Good : Theme.Coin, 60);
            }
            EndMove();
        }

        void TickClimb()
        {
            var l = climbing;
            var total = Mathf.Max(1, l.rungs) * RungSeconds;
            var k = Mathf.Clamp01(phaseT / total);
            shown[turn] = Vector2.Lerp(SquarePos(l.foot), SquarePos(l.top), Mathf.SmoothStep(0f, 1f, k));
            focus = shown[turn];
            var rung = Mathf.FloorToInt(k * l.rungs);
            if (rung > climbRung)
            {
                climbRung = rung;
                Sfx.Play(Cue.Step, 0.6f, 1f + rung * 0.04f, false); // a footstep per rung
            }
            if (k < 1f) return;

            if (turn == MySeat) Score += (l.top - l.foot) * 5;
            square[turn] = l.top;
            Sfx.Play(Cue.Whoosh, 0.6f, 1.4f); // up and over the top
            Sfx.Play(Cue.Glass, 0.6f, 1.1f);
            if (match.CurrentPlayer.Kind == SeatKind.Local) Haptics.Medium();
            Burst(ToField(SquarePos(l.top)), Theme.Good, 12, 420f, 18f, 0.5f);
            if (match.CurrentPlayer.Kind == SeatKind.Bot) Emote(turn, Random.value < 0.5f ? "Wow!" : "Nice!");
            EndMove();
        }

        /// <summary>
        /// The moment players remember: the mouth opens, the token is pulled in and gulped, a bulge in
        /// the token's colour travels down the body with the camera following, and the token pops out at the tail.
        /// </summary>
        void TickSwallow()
        {
            var s = swallowing;
            var t = phaseT;
            var token = tokens[turn];

            if (t < 0.4f)
            {
                var k = t / 0.4f;
                s.mouth.SetScale(k);
                s.headImage.SetScale(1f + 0.3f * k);
                shown[turn] = Vector2.Lerp(SquarePos(s.head), s.path[0], k);
                token.SetScale(1f - 0.3f * k);
                focus = s.path[0];
            }
            else if (t < 0.6f)
            {
                var k = (t - 0.4f) / 0.2f;
                token.SetScale(0.7f * (1f - k));
                if (k >= 1f || token.transform.localScale.x <= 0.02f) token.SetScale(0f);
                if (!bulge.gameObject.activeSelf && k > 0.5f)
                {
                    Sfx.Play(Cue.Thunk, 0.8f, 0.5f); // gulp
                    Sfx.Play(Cue.Whoosh, 0.5f, 0.5f); // and the long slide down
                    if (match.CurrentPlayer.Kind == SeatKind.Local) Haptics.Strong();
                    bulge.Show(true);
                    bulge.color = colours[turn];
                    s.mouth.SetScale(0.3f);
                }
            }
            else if (t < SwallowSeconds - 0.25f)
            {
                var k = Mathf.SmoothStep(0f, 1f, (t - 0.6f) / (SwallowSeconds - 0.85f));
                s.headImage.SetScale(Mathf.Lerp(1.3f, 1f, k * 4f));
                s.mouth.SetScale(Mathf.Max(0f, 0.3f - k));
                var at = k * (s.path.Length - 1);
                var i = Mathf.Min(s.path.Length - 2, Mathf.FloorToInt(at));
                var pos = Vector2.Lerp(s.path[i], s.path[i + 1], at - i);
                bulge.SetPos(pos);
                bulge.transform.SetAsLastSibling();
                for (var j = 1; j < s.segments.Length; j++)
                    s.segments[j].SetScale(1f + 0.45f * Mathf.Max(0f, 1f - Mathf.Abs(j - at) / 3f));
                focus = pos;
                shown[turn] = pos;
            }
            else if (t < SwallowSeconds)
            {
                bulge.Show(false);
                foreach (var seg in s.segments) seg.SetScale(1f);
                var k = (t - (SwallowSeconds - 0.25f)) / 0.25f;
                square[turn] = s.tail;
                shown[turn] = SquarePos(s.tail);
                token.SetScale(Mathf.Lerp(0f, 1.2f, k));
                focus = shown[turn];
            }
            else
            {
                token.SetScale(1f);
                Burst(ToField(SquarePos(s.tail)), colours[turn], 10, 360f, 18f, 0.45f);
                if (turn == MySeat && Mode.play != GameMode.PassAndPlay)
                {
                    Shake(16f, 0.3f);
                    Sfx.Play(Cue.Fall, 0.6f);
                    for (var p = 0; p < players; p++) if (p != MySeat && match[p].Kind == SeatKind.Bot && Random.value < 0.5f) { Emote(p, "Haha!"); break; }
                }
                else if (match.CurrentPlayer.Kind == SeatKind.Bot) Emote(turn, "Grr!");
                EndMove();
            }
        }

        void EndMove()
        {
            swallowing = null;
            climbing = null;
            shown[turn] = TokenSpot(turn, square[turn]);
            ShowTallies();
            turnsTaken++;
            Pause(0.45f, NextTurn);
        }

        void Pause(float seconds, System.Action then)
        {
            phase = Phase.Pause;
            timer = seconds;
            afterPause = then;
        }

        void NextTurn()
        {
            if (square[turn] >= Last)
            {
                GameOver(turn, turn == MySeat && Mode.play != GameMode.PassAndPlay ? "YOU WIN!" : names[turn] + " wins");
                return;
            }
            if (turnsTaken >= MaxTurns)
            {
                // should never be needed, but a board game must not run for ever
                var lead = 0;
                for (var p = 1; p < players; p++)
                    if (square[p] > square[lead])
                        lead = p;
                GameOver(lead, lead == MySeat && Mode.play != GameMode.PassAndPlay ? "YOU WIN!" : names[lead] + " wins");
                return;
            }
            StartTurn((turn + 1) % players);
        }

        void GameOver(int winner, string message)
        {
            match.Stop();
            phase = Phase.Over;
            champion = winner;
            timer = winner >= 0 ? 3.2f : 2.4f; // time to watch the winner dance
            won = winner == MySeat;
            status.text = "";
            focus = winner >= 0 ? SquarePos(Last) : Vector2.zero;
            var cheer = won || (winner >= 0 && Mode.play == GameMode.PassAndPlay);
            // the banner carries the sound, the vibration and the confetti; square 100 stays in view above it
            Banner(message, cheer ? BannerKind.Win : BannerKind.Lose, null, -20f, 2.2f);
            if (winner >= 0) Crown(winner);
            if (won)
            {
                // a bigger lead over the nearest opponent is worth more
                // online, this phone's seat isn't always 0
                var nearest = 0;
                for (var p = 0; p < players; p++)
                    if (p != MySeat) nearest = Mathf.Max(nearest, square[p]);
                var bonus = 300 + (Last - nearest) * 5;
                Score += bonus;
                Flash(Theme.Good, 0.3f);
            }
            for (var p = 0; p < players; p++)
                if (p != MySeat && match[p].Kind == SeatKind.Bot) { Emote(p, "GG"); break; }
        }

        /// <summary>Crowns the winner's token and lifts it out of the board's mask, which would cut the crown off at the top edge.</summary>
        void Crown(int seat)
        {
            var crown = Ui.Box(tokens[seat].transform, Theme.Coin, new Vector2(0f, 46f), new Vector2(46f, 37f), null, false);
            crown.name = "Crown";
            crown.sprite = Shapes.Crown;
            var rim = crown.gameObject.AddComponent<Outline>();
            rim.effectColor = Theme.Hex("5A3200");
            rim.effectDistance = new Vector2(2f, -2f);
            tokens[seat].transform.SetParent(Field, true);
            fireworkLeft = 0f;
        }

        /// <summary>Fireworks round square 100 while the winner dances.</summary>
        void TickWin(float dt)
        {
            fireworkLeft -= dt;
            if (fireworkLeft > 0f) return;
            fireworkLeft = 0.38f;
            var at = ToField(SquarePos(Last)) + new Vector2(Random.Range(-60f, 320f), Random.Range(-160f, 90f));
            Burst(at, Random.value < 0.5f ? Theme.Coin : colours[champion], 14, 620f, 20f, 0.7f, 700f);
            Sfx.Play(Cue.Pop, 0.35f, Random.Range(0.8f, 1.3f));
        }

        /// <summary>Screenshot tool only (DevCapture): the first player steps onto 100.</summary>
        void DevFinish()
        {
            square[turn] = Last;
            NextTurn();
        }

        /// <summary>A bot's sticker above its name. Cosmetic: never decides anything, never free text.</summary>
        void Emote(int seat, string text)
        {
            emote.text = text;
            emote.color = colours[seat];
            emote.SetPos(tallies[seat].GetPos() + new Vector2(0f, 60f));
            emote.Show(true);
            emote.SetScale(0.6f);
            emoteLeft = 1.4f;
        }

        // ---------- drawing ----------

        void Draw(float dt)
        {
            // the camera zooms in on the moving token and back out for an overview between turns
            var moving = phase == Phase.Hopping || phase == Phase.Climb || phase == Phase.Swallow;
            var crowned = phase == Phase.Over && champion >= 0;
            if (crowned) TickWin(dt);
            var targetZoom = moving || crowned ? Zoom : 1f;
            var ease = 1f - Mathf.Exp(-5f * dt);
            zoom = Mathf.Lerp(zoom, targetZoom, ease);
            var limit = Half * (zoom - 1f);
            var want = -focus * zoom;
            var pan = new Vector2(Mathf.Clamp(want.x, -limit, limit), Mathf.Clamp(want.y, -limit, limit));
            board.localScale = new Vector3(zoom, zoom, 1f);
            board.anchoredPosition = Vector2.Lerp(board.anchoredPosition, pan, moving ? ease * 2f : ease);
            if (!moving && phase != Phase.Over) focus = Vector2.Lerp(focus, Vector2.zero, ease);

            var glide = 1f - Mathf.Exp(-18f * dt);
            for (var p = 0; p < players; p++)
            {
                var active = p == turn && moving;
                var target = active ? shown[p] : TokenSpot(p, square[p]);
                var dancing = crowned && p == champion;
                if (dancing) target = ToField(SquarePos(Last) + new Vector2(0f, 26f * Mathf.Abs(Mathf.Sin(Elapsed * 7f))));
                var current = tokens[p].GetPos();
                tokens[p].SetPos(active ? target : Vector2.Lerp(current, target, dt > 0f ? glide : 1f));
                if (!(p == turn && phase == Phase.Swallow))
                    tokens[p].SetScale(dancing ? 1.35f * zoom : p == turn && phase != Phase.Over ? 1.15f : 1f);
                tokens[p].SetRot(dancing ? 10f * Mathf.Sin(Elapsed * 7f) : 0f);
            }
            if (!crowned) tokens[turn].transform.SetAsLastSibling();

            if (squash > 0f) squash = Mathf.Max(0f, squash - dt * 5f);
            dieBox.transform.localScale = new Vector3(1f + 0.25f * squash, 1f - 0.2f * squash, 1f);

            var waiting = match.WaitingForMove && match.CurrentPlayer.Kind == SeatKind.Local;
            ring.Show(waiting);
            ringBack.Show(waiting);
            if (waiting)
            {
                ring.fillAmount = match.Timer.Fraction;
                ring.color = match.Timer.Warning ? Theme.Bad : Theme.Coin;
                ring.SetScale(match.Timer.Warning ? 1f + 0.04f * Mathf.Abs(Mathf.Sin(Elapsed * 10f)) : 1f);
            }
            var canRoll = LocalTurn && phase == Phase.Roll;
            rollHint.Show(canRoll);
            if (canRoll) rollHint.SetScale(1f + 0.08f * Mathf.Sin(Elapsed * 6f));
            dieBack.SetScale(canRoll ? 1f + 0.05f * Mathf.Abs(Mathf.Sin(Elapsed * 4f)) : 1f);

            if (emoteLeft > 0f)
            {
                emoteLeft -= dt;
                emote.SetScale(Mathf.Min(1f, emote.transform.localScale.x + dt * 6f));
                if (emoteLeft <= 0f) emote.Show(false);
            }
        }
    }
}
