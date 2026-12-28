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
    /// In Classic there are no decisions. In Power (bots and one phone) everybody has one shield, which stops one snake, and one
    /// re-roll, on a board with more snakes; bots use theirs by the same rules.
    ///
    /// Look (Dec 2026): the shared table of the dice games (MiniGameTable), and boards on which no snake or ladder crosses another.
    ///
    /// Feel (GDD): the snake swallow gets the most animation time; the camera follows the active
    /// token and zooms out between turns; "Phew!" one square before a snake head, "So close!" one
    /// square before a ladder. The free board themes rotate weekly, and each has its own backdrop
    /// (ArtPrompts/draw_snakes.py). The winner is crowned on square 100 and dances there.
    ///
    /// Score (the phone's first player): 5 per square gained (ladders included), 300 for winning plus 5 per square of lead.
    /// </summary>
    [MiniGame("snakes_ladders", "Snakes & Ladders", Kind = "Board", Colour = "FFD02B", Order = 8, DiamondLimit = 3, WinMedium = 1, WinHard = 1, WinOnline = 2,
        BotLevels = false, MaxBots = 3, PassAndPlay = true, Online = true, Variants = "Classic,Power",
        VariantNotes = "Roll and hope: the first on exactly 100 wins.|More snakes, but everyone has one shield and one re-roll.",
        MaxScorePerSecond = 20f, ScoreBase = 600f, MinDuration = 30f, MissionScore = 200)]
    public class SnakesLaddersGame : MiniGameBase
    {
        const int Side = 10, Last = Side * Side;
        const int MaxTurns = 400;
        const float Cell = 100f;
        const float Half = Side * Cell * 0.5f + 4f;
        const float TurnSeconds = 8f;
        const int IdleLimit = 3;
        const float Zoom = 1.45f;
        const float HopSeconds = 0.13f, RungSeconds = 0.09f, SwallowSeconds = 1.9f;

        const float PawnSize = 98f;

        static readonly Vector2 BoardCentre = TableCentre;

        enum Phase { Roll, Rolling, Choose, Hopping, Climb, Swallow, Pause, Over }

        /// <summary>What a Power player is asked: throw again, or stop this snake with the shield.</summary>
        enum Choice { Reroll, Shield }

        class Snake
        {
            public int head, tail;
            public SnakeArt art;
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
        int[] shields, rerolls;                    // Power: what each player has left
        Image[] shieldIcons, rerollIcons;
        readonly int[] jump = new int[Last + 1];   // where a square's snake or ladder leads, 0 for none
        readonly List<Snake> snakes = new List<Snake>();
        readonly List<Ladder> ladders = new List<Ladder>();
        Looks.SnakesBoard look;
        Color[] snakeColours;

        TurnManager<int> match;
        OnlineLink<int> online;
        Phase phase = Phase.Pause;
        int turn, turnsTaken, roll = 1, stepsLeft;
        float timer, phaseT;
        Choice choice;
        float window;            // how long the choice is open
        RectTransform buttons;
        Image aim, foot, stopped; // where this roll lands; under the player to move; the shield that stopped a snake
        float stoppedAge = -1f;
        bool gulped;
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

        /// <summary>Everybody has a shield and a re-roll. Never online: there every roll is the server's.</summary>
        bool Power => Mode.variant == 1 && Mode.play != GameMode.Online;

        protected override string Hint => Power ? "Power: one shield and one re-roll each." : "Land exactly on 100 to win.";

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
            shields = new int[players];
            rerolls = new int[players];
            var corner = TableCorners(players);
            for (var p = 0; p < players; p++)
            {
                names[p] = p == MySeat && Mode.play != GameMode.PassAndPlay ? "YOU" : seats[p].Name;
                colours[p] = Looks.LudoCorners[corner[p]];
                shields[p] = rerolls[p] = Power ? 1 : 0;
            }

            SetSeats(names, colours);
            match = new TurnManager<int>(seats, (seat, _) => StartRoll(), TurnSeconds);
            match.TurnStarted += OnTurnStarted;
            match.TimedOut += OnTimedOut;
            match.Timer.WarningTick += s =>
            {
                if (!LocalTurn) return;
                Sfx.Play(Cue.Tick, 0.6f, 1.2f, false);
                seatCards[turn].badge.Beat();
            };
            // online: every move is a roll, and the server rolls it; an absent player gets a stand-in
            if (OnlinePlay)
                online = new OnlineLink<int>(match, _ => true,
                    seat => new BotPlayer<int>(new Bot(names[seat] + "'s stand-in", BotPreset.Medium), _ => 0));

            // the free theme changes every Monday, the same for everyone; a board skin overrides it
            var week = (int)((System.DateTime.Now.Date - new System.DateTime(2026, 1, 5)).TotalDays / 7.0);
            look = Looks.SnakesLook(SkinOf("Board"), SkinColour("Board") ?? Theme.Diamond, week);
            snakeColours = Looks.Snakes(SkinOf("Snake"), SkinColour("Snake") ?? Theme.Diamond, look);
            SetBackdrop("snakes_bg_" + look.backdrop);

            PlaceSnakesAndLadders();
            BuildBoard();
            BuildTable(corner, "Land exactly on 100", "snake_token");
            if (Power) BuildPowers();

            for (var p = players - 1; p >= 0; p--)
            {
                square[p] = 1;
                // the rendered pawn is white and takes the player's colour; without it, a ringed disc
                var pawn = Art.Get("snake_token");
                if (pawn != null)
                {
                    tokens[p] = Ui.Disc(board, colours[p], Vector2.zero, PawnSize);
                    tokens[p].sprite = pawn;
                    tokens[p].preserveAspect = true;
                    Ui.Box(tokens[p].transform, Color.white, Vector2.zero, Vector2.one * PawnSize, null, false).sprite = Art.Get("snake_token_shine");
                }
                else
                {
                    tokens[p] = Ui.Disc(board, Theme.Dark, Vector2.zero, 62f);
                    Ui.Disc(tokens[p].transform, colours[p], Vector2.zero, 50f);
                }
                shown[p] = TokenSpot(p, 1);
            }
            stopped = Ui.Box(board, Color.clear, Vector2.zero, Vector2.one * 112f, null, false);
            stopped.sprite = Art.Get("power_shield");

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

        /// <summary>How far a pawn's middle stands above its square's: it reaches over the square behind it, but not out of the board.</summary>
        static float Lift(float y) => y > 4f * Cell ? Mathf.Lerp(20f, 6f, (y - 4f * Cell) / (Cell * 0.5f)) : 20f;

        /// <summary>Board position to Field position, through the camera zoom.</summary>
        Vector2 ToField(Vector2 boardPos) => BoardCentre + board.anchoredPosition + boardPos * zoom;

        void PlaceSnakesAndLadders()
        {
            // Power has more snakes, or the shields would make it a shorter game (5 and 8 keep it about as long, by simulation)
            Layout(Rand, Power ? 5 : 6, Power ? 8 : 6, out var up, out var down);
            foreach (var l in up)
            {
                jump[l.x] = l.y;
                ladders.Add(new Ladder { foot = l.x, top = l.y });
            }
            foreach (var s in down)
            {
                jump[s.x] = s.y;
                snakes.Add(new Snake { head = s.x, tail = s.y });
            }
        }

        // ---------- where snakes and ladders go ----------

        /// <summary>
        /// Draws lots for a board: ladders (foot, top) and snakes (head, tail), none sharing a square, crossing or touching
        /// another, or lying so flat that it hides a row of numbers. Whole numbers only, so every phone finds the same board.
        /// </summary>
        static void Layout(System.Func<int, int, int> rand, int ladderCount, int snakeCount, out List<Vector2Int> up, out List<Vector2Int> down)
        {
            up = new List<Vector2Int>();
            down = new List<Vector2Int>();
            var taken = new HashSet<int>();
            var lines = new List<(Vector2Int a, Vector2Int b)>();
            for (var attempt = 0; attempt < 40; attempt++) // a board that fills up badly is started again
            {
                up.Clear();
                down.Clear();
                lines.Clear();
                taken.Clear();
                taken.Add(1);
                taken.Add(Last);
                for (var tries = 0; tries < 700; tries++)
                {
                    if (up.Count >= ladderCount && down.Count >= snakeCount) return;
                    var ladder = up.Count < ladderCount && (down.Count >= snakeCount || tries % 2 == 0);
                    var low = rand(2, Last - 8);
                    var high = low + rand(8, 40);
                    if (high >= Last || taken.Contains(low) || taken.Contains(high)) continue;
                    if (!ladder && high > Last - 6 && down.Exists(x => x.x > Last - 6)) continue; // at most one snake waiting near the finish
                    Vector2Int a = GridOf(low), b = GridOf(high);
                    if (b.y == a.y || Mathf.Abs(b.x - a.x) * 2 > (b.y - a.y) * 3 + 2) continue;
                    if (Near(GridOf(1), a, b) || Near(GridOf(Last), a, b)) continue;
                    if (lines.Exists(l => Clash(a, b, l.a, l.b))) continue;
                    lines.Add((a, b));
                    taken.Add(low);
                    taken.Add(high);
                    if (ladder) up.Add(new Vector2Int(low, high));
                    else down.Add(new Vector2Int(high, low));
                }
            }
        }

        static Vector2Int GridOf(int n)
        {
            int row = (n - 1) / Side, i = (n - 1) % Side;
            return new Vector2Int(row % 2 == 0 ? i : Side - 1 - i, row);
        }

        static int Cross(Vector2Int o, Vector2Int a, Vector2Int b) => (a.x - o.x) * (b.y - o.y) - (a.y - o.y) * (b.x - o.x);

        /// <summary>Is this square's middle closer than nine tenths of a square to the line between two others?</summary>
        static bool Near(Vector2Int p, Vector2Int a, Vector2Int b)
        {
            Vector2Int d = b - a, q = p - a;
            int length = d.sqrMagnitude, along = q.x * d.x + q.y * d.y;
            if (along <= 0) return q.sqrMagnitude * 100 < 81;
            if (along >= length) return (p - b).sqrMagnitude * 100 < 81;
            var cross = Cross(a, b, p);
            return cross * cross * 100 < 81 * length;
        }

        static bool Clash(Vector2Int a, Vector2Int b, Vector2Int c, Vector2Int d) =>
            System.Math.Sign(Cross(a, b, c)) * System.Math.Sign(Cross(a, b, d)) < 0 && System.Math.Sign(Cross(c, d, a)) * System.Math.Sign(Cross(c, d, b)) < 0 ||
            Near(a, c, d) || Near(b, c, d) || Near(c, a, b) || Near(d, a, b);

        // ---------- drawing the board ----------

        void BuildBoard()
        {
            const float side = Half * 2f;
            Kit.Plate(Field, look.frame, BoardCentre + new Vector2(0f, -5f), new Vector2(side + 48f, side + 58f), 40f, null, 14f);
            Kit.Shape(Field, Theme.Outline, BoardCentre, new Vector2(side + 10f, side + 10f), 12f);
            var view = Ui.Node(Field, "BoardView", BoardCentre, new Vector2(side, side));
            view.gameObject.AddComponent<RectMask2D>();
            Ui.Box(view, look.frame.Shade(0.55f), Vector2.zero, new Vector2(side, side)); // shows between the squares
            board = Ui.Node(view, "Board", Vector2.zero, new Vector2(side, side));

            for (var n = 1; n <= Last; n++)
            {
                var pos = SquarePos(n);
                var colour = (RowOf(n) + (n - 1) % Side) % 2 == 0 ? look.cellA : look.cellB;
                // the squares that matter say so: green lifts you up, red takes you down
                if (n == Last) colour = Theme.Coin;
                else if (jump[n] > n) colour = Color.Lerp(colour, Theme.Good, 0.6f);
                else if (jump[n] != 0) colour = Color.Lerp(colour, Theme.Bad, 0.6f);
                Ui.Box(board, colour, pos, new Vector2(Cell - 4f, Cell - 4f), null, false);
                if (n == Last)
                {
                    Kit.Draw(board, Icon.Crown, pos + new Vector2(0f, 15f), 62f);
                    Kit.Strong(board, "100", 30, Theme.Dark, pos + new Vector2(0f, -32f), new Vector2(90f, 36f), TextAnchor.MiddleCenter);
                    continue;
                }
                Kit.Strong(board, n.ToString(), 26, look.number, pos + new Vector2(0f, 32f), new Vector2(Cell - 18f, 32f));
                if (n == 1) Kit.Strong(board, "START", 24, look.number, pos + new Vector2(0f, -35f), new Vector2(96f, 30f), TextAnchor.MiddleCenter);
                if (n % Side != 0) continue;
                // the row ends here and the way goes on above
                var up = Ui.Box(board, look.number.Alpha(0.75f), pos + new Vector2(30f, 32f), Vector2.one * 32f, null, false);
                up.sprite = Art.Get("ludo_arrow");
            }

            foreach (var l in ladders) SnakeArt.Ladder(board, SquarePos(l.foot), SquarePos(l.top), look.ladder, out l.rungs);
            for (var i = 0; i < snakes.Count; i++) snakes[i].art = SnakeArt.Draw(board, SquarePos(snakes[i].head), SquarePos(snakes[i].tail), snakeColours[i % snakeColours.Length]);
            aim = Kit.Ring(board, Color.clear, Vector2.zero, Cell * 1.12f);
            foot = Kit.Ring(board, Color.clear, Vector2.zero, Cell * 0.98f);
        }

        /// <summary>Every card shows the two powers, and which are spent.</summary>
        void BuildPowers()
        {
            shieldIcons = new Image[players];
            rerollIcons = new Image[players];
            for (var p = 0; p < players; p++)
            {
                var card = seatCards[p];
                for (var i = 0; i < 2; i++)
                {
                    var icon = Ui.Box(card.node, Color.white, new Vector2(card.left + 114f + i * 44f, -33f), Vector2.one * 42f, null, false);
                    icon.sprite = Art.Get(i == 0 ? "power_shield" : "power_reroll");
                    (i == 0 ? shieldIcons : rerollIcons)[p] = icon;
                }
            }
        }

        void ShowPowers()
        {
            for (var p = 0; Power && p < players; p++)
            {
                shieldIcons[p].color = Color.white.Alpha(shields[p] > 0 ? 1f : 0.2f);
                rerollIcons[p].color = Color.white.Alpha(rerolls[p] > 0 ? 1f : 0.2f);
            }
        }

        // ---------- teaching ----------

        protected override int Lessons => 3;

        /// <summary>The dice first; in Power also what the two buttons are for.</summary>
        protected override bool Teach(out Lesson lesson)
        {
            lesson = new Lesson { move = HandMove.Tap, from = seatCards[turn].die + new Vector2(20f, -20f), line = "Tap the dice to roll", at = StatusPos };
            if (phase == Phase.Choose && buttons != null)
            {
                lesson.step = choice == Choice.Reroll ? 1 : 2;
                lesson.from = ThumbRow + new Vector2(300f, -20f);
                lesson.at = new Vector2(0f, -404f);
                lesson.line = choice == Choice.Reroll ? "You can roll again once per match" : "Your shield stops one snake";
                return true;
            }
            return phase == Phase.Roll && LocalTurn;
        }

        void ShowTallies()
        {
            for (var p = 0; p < players; p++) seatCards[p].info.text = square[p].ToString();
            ShowPowers();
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
            SendDie(turn);
            var local = match.CurrentPlayer.Kind == SeatKind.Local;
            Status(!local ? ShortName(turn) + " is rolling" : Mode.play == GameMode.PassAndPlay ? names[turn] + ": tap the dice" : "Your turn! Tap the dice", local);
            if (match.NeedsHandOff) PassTo(names[turn], 200f);
            if (match.CurrentPlayer.Kind == SeatKind.Bot) BotFeels(turn, 0.05f, Feeling.Cool, Feeling.Laugh);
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
                    if (LocalTurn && RollTouch)
                    {
                        Learned();
                        ((LocalPlayer<int>)match.CurrentPlayer).Submit(0);
                    }
                    break;

                case Phase.Rolling:
                    TumbleDie(dt);
                    if (timer <= 0f) AfterRoll();
                    break;

                case Phase.Choose:
                    // time's up, or the bot has made up its mind; a player who lets it pass keeps the re-roll but not the snake
                    if (timer <= 0f) Decide(buttons != null ? choice == Choice.Shield : BotUses());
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
            ShakeDie(Mine);
        }

        /// <summary>The player to move holds this phone.</summary>
        bool Mine => match.CurrentPlayer.Kind == SeatKind.Local;

        /// <summary>"You" or a name, before a verb in the right form.</summary>
        string Who(string you, string they) => turn == MySeat && Mode.play != GameMode.PassAndPlay ? "You " + you : ShortName(turn) + " " + they;

        void AfterRoll()
        {
            roll = online != null ? Mathf.Clamp(online.LastDice, 1, 6) : Rand(1, 7); // online, the server rolled it
            LandDie(roll, Mine);
            if (rerolls[turn] > 0) Ask(Choice.Reroll);
            else Walk();
        }

        /// <summary>Moves the token by the roll.</summary>
        void Walk()
        {
            if (square[turn] + roll > Last)
            {
                // exact roll needed: no move, and say what would have done it
                Status("Too far! " + Who("need", "needs") + " a " + (Last - square[turn]));
                WobbleDie(0.45f);
                turnsTaken++; // counts toward the turn cap too, or players stuck short of 100 could go on for ever
                Pause(1f, NextTurn);
                return;
            }
            stepsLeft = roll;
            Status(Who("move", "moves") + " " + roll);
            phase = Phase.Hopping;
            phaseT = 0f;
        }

        // ---------- Power: the two choices ----------

        void Ask(Choice what)
        {
            choice = what;
            phase = Phase.Choose;
            phaseT = 0f;
            var to = square[turn] + roll;
            var bad = to > Last || jump[to] != 0 && jump[to] < to;
            if (!Mine)
            {
                timer = window = what == Choice.Reroll ? bad ? 0.9f : 0.35f : 1f;
                Status(ShortName(turn) + " is thinking");
                return;
            }
            // a plain roll does not hold the game up; a snake, or a first time, gets time to think
            timer = window = !Knows(what == Choice.Reroll ? 1 : 2) ? 9f : what == Choice.Shield || bad ? 5f : 2.6f;
            ShowEmoteBar(false);
            buttons = Ui.Node(Field, "Choice", ThumbRow, new Vector2(1040f, 140f));
            if (what == Choice.Reroll)
            {
                Status(to > Last ? "Too far! " + Who("need", "needs") + " a " + (Last - square[turn]) : bad ? "A " + roll + " leads to a snake!" : jump[to] != 0 ? "A " + roll + " leads to a ladder!" : Who("rolled", "rolled") + " a " + roll, true);
                Option(to > Last ? "Stay" : "Move " + roll, null, bad ? Theme.PanelLight : Theme.Good, -262f, false);
                Option("Roll again", "power_reroll", bad ? Theme.Good : Theme.Diamond, 262f, true);
            }
            else
            {
                Status("Snake! Use the shield?", true);
                Option("Slide to " + jump[square[turn]], null, Theme.PanelLight, -262f, false);
                Option("Block it", "power_shield", Theme.Good, 262f, true);
            }
        }

        void Option(string label, string art, Color colour, float x, bool use)
        {
            var b = Kit.Btn(buttons, null, colour, new Vector2(x, 0f), new Vector2(500f, 132f), () =>
            {
                Learned(choice == Choice.Reroll ? 1 : 2);
                Decide(use);
            });
            b.name = "Btn " + label;
            var ink = colour.Luminance() > 0.66f ? Theme.Dark : Theme.Text;
            Ui.FitLine(Ui.Label(b.transform, label, 52, ink, new Vector2(art != null ? 48f : 0f, 6f), new Vector2(art != null ? 330f : 440f, 80f), bold: true), 30);
            if (art == null) return;
            var icon = Ui.Box(b.transform, Color.white, new Vector2(-178f, 6f), Vector2.one * 94f, null, false);
            icon.sprite = Art.Get(art);
        }

        /// <summary>A bot throws again when the roll is no good to it, and saves its shield from the smallest snakes early on.</summary>
        bool BotUses()
        {
            var here = square[turn];
            if (choice == Choice.Shield) return here - jump[here] >= 12 || here >= 60 || Rand(0, 2) == 0;
            var to = here + roll;
            return to > Last ? here >= Last - 6 : jump[to] != 0 && jump[to] < to && shields[turn] == 0;
        }

        void Decide(bool use)
        {
            if (phase != Phase.Choose) return;
            if (buttons != null)
            {
                buttons.gameObject.SetActive(false);
                Destroy(buttons.gameObject);
                buttons = null;
                ShowEmoteBar(true);
            }
            if (choice == Choice.Reroll)
            {
                if (!use)
                {
                    Walk();
                    return;
                }
                rerolls[turn]--;
                ShowPowers();
                Sfx.Play(Cue.PowerUp, 0.7f);
                Status(Who("roll", "rolls") + " again!");
                StartRoll();
                return;
            }
            if (!use)
            {
                Swallow();
                return;
            }
            // the snake bites on the shield
            shields[turn]--;
            ShowPowers();
            stoppedAge = 0f;
            swallowing.art.mouth.SetScale(0f);
            Sfx.Play(Cue.Clang, 0.8f);
            Sfx.Play(Cue.PowerUp, 0.5f, 1.2f);
            if (Mine) Haptics.Strong();
            Status(Who("block", "blocks") + " the snake!");
            Shout("Blocked!", Theme.Good, 72);
            Burst(ToField(SquarePos(square[turn])), Theme.Coin, 14, 460f, 18f, 0.5f);
            if (!Mine) BotFeels(turn, 0.7f, Feeling.Cool, Feeling.Laugh);
            Pause(0.75f, EndMove);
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
                Status(Who("climb", "climbs") + " to " + to2);
                Shout("Ladder!", Theme.Good);
                return;
            }
            if (to2 != 0)
            {
                swallowing = snakes.Find(x => x.head == here);
                if (shields[turn] > 0)
                {
                    Sfx.Play(Cue.Hiss, 0.7f, 0.8f);
                    Ask(Choice.Shield);
                }
                else Swallow();
                return;
            }

            // near misses: the square just past this one would have been a snake head, or a ladder foot
            if (here + 1 <= Last && jump[here + 1] != 0)
            {
                var snakeNext = jump[here + 1] < here + 1;
                Shout(snakeNext ? "Phew!" : "So close!", snakeNext ? Theme.Good : Theme.Coin);
            }
            EndMove();
        }

        /// <summary>A word above the token that is on the move, always over the board, not over the cards.</summary>
        void Shout(string text, Color colour, int size = 60)
        {
            var at = ToField(SquarePos(square[turn])) + new Vector2(0f, 100f);
            if (at.y > BoardCentre.y + Half - 110f) at.y -= 230f; // no room above it: below
            Say(text, at, colour, size);
        }

        /// <summary>Down it goes.</summary>
        void Swallow()
        {
            phase = Phase.Swallow;
            phaseT = 0f;
            Status(Who("slide", "slides") + " to " + swallowing.tail);
            Shout("Snake!", Theme.Bad, 64);
            Sfx.Play(Cue.Hiss, 0.7f, 0.8f); // the snake hisses as it opens up
            if (Mine) Haptics.Medium();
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
            seatCards[turn].cheer = 1f;
            if (match.CurrentPlayer.Kind == SeatKind.Bot) BotFeels(turn, 0.6f, Feeling.Cool, Feeling.Love, Feeling.Wow);
            EndMove();
        }

        /// <summary>
        /// The moment players remember: the mouth opens, the token is pulled in and gulped, a bulge in
        /// the token's colour travels down the body with the camera following, and the token pops out at the tail.
        /// </summary>
        void TickSwallow()
        {
            var s = swallowing;
            var a = s.art;
            var t = phaseT;
            var token = tokens[turn];

            if (t < 0.4f)
            {
                var k = t / 0.4f;
                a.mouth.SetScale(k);
                a.head.localScale = Vector3.one * (1f + 0.35f * k);
                shown[turn] = SquarePos(s.head);
                token.SetScale(1f - 0.3f * k);
                focus = a.path[0];
            }
            else if (t < 0.6f)
            {
                var k = (t - 0.4f) / 0.2f;
                token.SetScale(k > 0.95f ? 0f : 0.7f * (1f - k));
                if (!gulped && k > 0.5f)
                {
                    gulped = true;
                    Sfx.Play(Cue.Thunk, 0.8f, 0.5f); // gulp
                    Sfx.Play(Cue.Whoosh, 0.5f, 0.5f); // and the long slide down
                    if (Mine) Haptics.Strong();
                    a.mouth.SetScale(0.3f);
                }
            }
            else if (t < SwallowSeconds - 0.25f)
            {
                var k = Mathf.SmoothStep(0f, 1f, (t - 0.6f) / (SwallowSeconds - 0.85f));
                token.SetScale(0f);
                a.head.localScale = Vector3.one * Mathf.Lerp(1.35f, 1f, k * 4f);
                a.mouth.SetScale(Mathf.Max(0f, 0.3f - k));
                a.Turn(8f * Mathf.Sin(t * 14f)); // it enjoys its meal
                var at = k * (a.path.Length - 1);
                var i = Mathf.Min(a.path.Length - 2, Mathf.FloorToInt(at));
                a.body.Bulge(at, Color.Lerp(colours[turn], Color.white, 0.15f));
                focus = shown[turn] = Vector2.Lerp(a.path[i], a.path[i + 1], at - i);
            }
            else if (t < SwallowSeconds)
            {
                a.body.Bulge(-1f, Color.white);
                a.Turn(0f);
                var k = (t - (SwallowSeconds - 0.25f)) / 0.25f;
                square[turn] = s.tail;
                shown[turn] = SquarePos(s.tail);
                token.SetScale(Mathf.Lerp(0f, 1.2f, k));
                focus = shown[turn];
            }
            else
            {
                a.head.localScale = Vector3.one;
                a.mouth.SetScale(0f);
                square[turn] = s.tail;
                gulped = false;
                token.SetScale(1f);
                Burst(ToField(SquarePos(s.tail)), colours[turn], 10, 360f, 18f, 0.45f);
                if (turn == MySeat && Mode.play != GameMode.PassAndPlay)
                {
                    Shake(16f, 0.3f);
                    Sfx.Play(Cue.Fall, 0.6f);
                    for (var p = 0; p < players; p++)
                        if (p != MySeat && match[p].Kind == SeatKind.Bot)
                        {
                            BotFeels(p, 0.5f, Feeling.Laugh, Feeling.Wow);
                            break;
                        }
                }
                else if (match.CurrentPlayer.Kind == SeatKind.Bot) BotFeels(turn, 0.75f, Feeling.Cry, Feeling.Angry);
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
            Status("");
            focus = winner >= 0 ? SquarePos(Last) : Vector2.zero;
            var cheer = won || (winner >= 0 && Mode.play == GameMode.PassAndPlay);
            // the banner carries the sound, the vibration and the confetti; square 100 stays in view above it
            Banner(message, cheer ? BannerKind.Win : BannerKind.Lose, null, -20f, 2.2f);
            if (winner >= 0)
            {
                Crown(winner);
                CrownSeat(winner);
            }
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
                // whose bubble would not hang over the winner's dance in the top left corner
                if (p != MySeat && match[p].Kind == SeatKind.Bot && (seatCards[p].face.x > 0f || seatCards[p].face.y < 0f))
                {
                    if (p == winner) BotFeels(p, 1f, Feeling.Cool, Feeling.Laugh);
                    else BotFeels(p, 0.7f, Feeling.Love, Feeling.Cry, Feeling.Wow);
                    break;
                }
        }

        /// <summary>Crowns the winner's token and lifts it out of the board's mask, which would cut the crown off at the top edge.</summary>
        void Crown(int seat)
        {
            var crown = Ui.Box(tokens[seat].transform, Theme.Coin, new Vector2(0f, 52f), new Vector2(56f, 45f), null, false);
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

        // ---------- drawing ----------

        void Draw(float dt)
        {
            // the camera zooms in on the moving token and back out for an overview between turns
            var moving = phase == Phase.Hopping || phase == Phase.Climb || phase == Phase.Swallow;
            var crowned = phase == Phase.Over && champion >= 0;
            if (crowned) TickWin(dt);
            var close = moving || crowned || swallowing != null; // stays while a snake waits for the shield
            var targetZoom = close ? Zoom : 1f;
            var ease = 1f - Mathf.Exp(-5f * dt);
            zoom = Mathf.Lerp(zoom, targetZoom, ease);
            var limit = Half * (zoom - 1f);
            var want = -focus * zoom;
            var pan = new Vector2(Mathf.Clamp(want.x, -limit, limit), Mathf.Clamp(want.y, -limit - (close ? 22f : 0f), limit)); // a little air above the top row
            board.localScale = new Vector3(zoom, zoom, 1f);
            board.anchoredPosition = Vector2.Lerp(board.anchoredPosition, pan, moving ? ease * 2f : ease);
            if (!close) focus = Vector2.Lerp(focus, Vector2.zero, ease);

            var glide = 1f - Mathf.Exp(-18f * dt);
            for (var p = 0; p < players; p++)
            {
                var active = p == turn && moving;
                // the pawn stands on its square, a little smaller when it shares it
                var spot = TokenSpot(p, square[p]);
                var shares = spot != SquarePos(square[p]);
                var target = active ? shown[p] : spot;
                target.y += Lift(target.y) * (shares && !active ? 0.7f : 1f);
                var dancing = crowned && p == champion;
                if (dancing) target = ToField(SquarePos(Last) + new Vector2(0f, 20f + 26f * Mathf.Abs(Mathf.Sin(Elapsed * 7f))));
                var current = tokens[p].GetPos();
                tokens[p].SetPos(active ? target : Vector2.Lerp(current, target, dt > 0f ? glide : 1f));
                if (!(p == turn && phase == Phase.Swallow))
                    tokens[p].SetScale(dancing ? 1.35f * zoom : active ? 1.15f : shares ? 0.78f : 1f);
                tokens[p].SetRot(dancing ? 10f * Mathf.Sin(Elapsed * 7f) : 0f);
            }
            if (!crowned) tokens[turn].transform.SetAsLastSibling();

            TickMarks(dt);
            foreach (var s in snakes) Watch(s);

            // the clock runs round the face of the player it waits for: their roll, or their choice
            var asked = phase == Phase.Choose && buttons != null;
            var clock = match.WaitingForMove && Mine ? match.Timer : null;
            TickTable(dt, phase == Phase.Over ? champion : turn, phase == Phase.Rolling ? timer : -1f, phase == Phase.Roll && LocalTurn,
                asked ? Mathf.Clamp01(timer / window) : clock != null ? clock.Fraction : 1f, asked ? timer < 1.2f : clock != null && clock.Warning);
        }

        /// <summary>A ring under the player to move, one where a roll they may still take back would land, and the shield that stopped a snake.</summary>
        void TickMarks(float dt)
        {
            var throb = 0.5f + 0.5f * Mathf.Sin(Elapsed * 6f);
            foot.color = phase == Phase.Roll ? Color.white.Alpha(0.45f + 0.5f * throb) : Color.clear;
            foot.SetPos(TokenSpot(turn, square[turn]));

            var to = square[turn] + roll;
            var show = phase == Phase.Choose && choice == Choice.Reroll && to <= Last;
            aim.color = !show ? Color.clear : (jump[to] == 0 ? Color.white : jump[to] > to ? Theme.Good : Theme.Bad).Alpha(0.6f + 0.4f * throb);
            if (show)
            {
                aim.SetPos(SquarePos(to));
                aim.SetScale(0.95f + 0.15f * throb);
            }

            if (stoppedAge < 0f) return;
            stoppedAge += dt;
            var k = stoppedAge / 0.9f;
            stopped.color = Color.white.Alpha(Mathf.Clamp01((1f - k) / 0.35f));
            var on = SquarePos(square[turn]);
            stopped.SetPos(on + new Vector2(0f, Lift(on.y)));
            stopped.SetScale(k < 0.2f ? Mathf.Lerp(0.3f, 1.25f, k / 0.2f) : Mathf.Lerp(1.25f, 1f, (k - 0.2f) / 0.2f));
            stopped.transform.SetAsLastSibling();
            if (k >= 1f) stoppedAge = -1f;
        }

        /// <summary>A snake sleeps until the player to move comes within one roll of its head: then it sways and flicks its tongue.</summary>
        void Watch(Snake s)
        {
            if (s == swallowing)
            {
                if (phase == Phase.Choose) // it rears up over the token while the player thinks
                {
                    s.art.mouth.SetScale(0.75f + 0.1f * Mathf.Sin(Elapsed * 9f));
                    s.art.head.localScale = Vector3.one * 1.3f;
                }
                else if (stoppedAge >= 0f) // it bit on a shield
                {
                    s.art.Turn(26f * Mathf.Sin(stoppedAge * 38f) * Mathf.Clamp01(1f - stoppedAge / 0.6f));
                    s.art.head.localScale = Vector3.one * Mathf.Lerp(1.3f, 1f, stoppedAge / 0.5f);
                }
                return;
            }
            var near = phase != Phase.Over && s.head > square[turn] && s.head <= square[turn] + 6;
            s.art.Turn(near ? 9f * Mathf.Sin(Elapsed * 5f + s.head) : 0f);
            s.art.tongue.transform.localScale = new Vector3(1f, near ? Mathf.Clamp01(Mathf.Sin(Elapsed * 9f + s.head) * 1.6f) : 0f, 1f);
        }
    }
}
