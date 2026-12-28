using System.Collections.Generic;
using Tapzy.Contract;
using Tapzy.GameKit;
using Tapzy.GameKit.Match;
using Tapzy.UI;
using UnityEngine;
using UnityEngine.UI;

namespace Tapzy.Games.Ludo
{
    /// <summary>
    /// Ludo for 2 to 4 players: vs 1 to 3 bots, or pass-and-play on one phone. Everyone has four tokens.
    /// Quick mode (default) starts one of them on the track, so nobody waits for a six to get going;
    /// it is won by the first token home, or the first two with 2 players, which makes a match about four
    /// minutes. Classic starts all four in the base and is won by bringing every token home.
    ///
    /// Rules: a six brings a token out of the base. A six, a capture or a token reaching home
    /// gives another roll; a third six in a row passes the turn ("Too lucky!"). Coloured start
    /// squares and marked squares are safe. Home needs an exact roll.
    ///
    /// Look (Dec 2026, after the approved picture): every player has a card beside the board with their face, the turn clock round
    /// it, their tokens home and their own dice, which hops from card to card. A captured token runs all the way back.
    /// Six emotes along the bottom; bots answer them.
    ///
    /// Turns run on the shared match framework: each decision (roll, then pick a token) is one
    /// turn of the <see cref="TurnManager{TMove}"/>, taken by a local player, a bot or (later) a remote one.
    ///
    /// Score (the phone's first player): 1 per square moved, 50 per capture, 100 per token home, 300 for winning.
    /// </summary>
    [MiniGame("ludo", "Tapzy Ludo", Kind = "Board", Colour = "F2505C", Order = 7, DiamondLimit = 4, WinMedium = 2, WinHard = 2, WinOnline = 2,
        MaxBots = 3, PassAndPlay = true, Online = true, Variants = "Quick,Classic",
        VariantNotes = "A short match: one or two tokens home wins.|The full game: bring all four tokens home.",
        MaxScorePerSecond = 20f, ScoreBase = 600f, MinDuration = 20f, MissionScore = 200)]
    public class LudoGame : MiniGameBase
    {
        /// <summary>One decision: roll the dice, or move token number <see cref="token"/>.</summary>
        [System.Serializable]
        struct Move
        {
            public bool roll;
            public int token;
            public static Move Roll => new Move { roll = true, token = -1 };
            public static Move Token(int index) => new Move { token = index };
        }

        const int TrackLength = 52;
        const int LastTrackStep = 50; // progress 0..50 is on the shared track
        const int Home = 56;          // 51..55 is the home column, 56 is home
        const int InBase = -1;

        const float Cell = 68f;
        const float TokenSize = 56f;                    // without the pawn art: a plain disc
        const float PawnSize = 100f, PawnLift = 17f;    // the pawn stands on its square and reaches over the one above
        const float StepTime = 0.11f;
        const float TurnSeconds = 10f;
        const int IdleLimit = 3; // vs bots: turns in a row the player may sleep through before the match is forfeited
        static readonly Vector2 BoardCentre = TableCentre;
        Color cellColour, frameColour;
        static readonly Vector2Int[] Track = BuildTrack();
        static readonly Color[] CornerColours = Looks.LudoCorners;

        enum Phase { Roll, Rolling, Pick, Moving, Wait, Over }

        class Token
        {
            public int seat, index, progress;
            public Image image, shine;
            public Vector2 pos;
            public float spin; // > 0 while doing its capture spin
            // captured: runs back along the track to its first square, then jumps into its base
            public bool running;
            public float back, backSpeed, leap;
        }

        int players, tokensEach;
        int[] corner;   // seat -> board corner (2 players sit opposite each other)
        string[] names;
        Color[] colours;
        readonly Image[] yardLight = new Image[4];
        Image[] feet, aims; // under tokens that may move, and on the squares they would land on
        RectTransform tokenLayer;
        readonly List<Token> depth = new List<Token>(); // drawn from the back of the board to the front
        // a bot picking a token looks from one to another before it moves (cosmetic)
        Token considering;
        float considerLeft;
        readonly List<Token> tokens = new List<Token>();
        readonly List<Token> movable = new List<Token>();

        TurnManager<Move> match;
        OnlineLink<Move> online;
        Phase phase = Phase.Wait;
        int turn, dice = 6, sixes;
        bool rolled;
        float timer;
        System.Action afterWait;
        Token moving;
        int stepsLeft;
        float stepT;
        bool won;
        int champion = -1;

        string again = ""; // why the same player rolls once more

        /// <summary>
        /// Tokens to bring home to win. Quick asks for fewer the more players there are, so a match stays
        /// around four minutes (simulated medians: 2 players 4.5, 3 players 3.5, 4 players 4.6).
        /// </summary>
        int Goal => Mode.variant == 1 ? 4 : Mode.Seats(2, 4) == 2 ? 2 : 1;
        string GoalText => Goal == 4 ? "First to bring all four tokens home wins" : Goal == 1 ? "First token home wins" : "First to bring two tokens home wins";

        protected override string Hint => GoalText + ".";

        bool LocalTurn => match != null && match.CurrentPlayer is LocalPlayer<Move> lp && lp.MyTurn;
        LocalPlayer<Move> Local => match.CurrentPlayer as LocalPlayer<Move>;

        // ---------- board geometry ----------

        static Vector2Int[] BuildTrack()
        {
            // clockwise loop of 52 squares, starting on the bottom player's start square
            var t = new List<Vector2Int>();
            for (var y = 1; y <= 5; y++) t.Add(new Vector2Int(6, y));
            for (var x = 5; x >= 0; x--) t.Add(new Vector2Int(x, 6));
            t.Add(new Vector2Int(0, 7));
            for (var x = 0; x <= 5; x++) t.Add(new Vector2Int(x, 8));
            for (var y = 9; y <= 14; y++) t.Add(new Vector2Int(6, y));
            t.Add(new Vector2Int(7, 14));
            for (var y = 14; y >= 9; y--) t.Add(new Vector2Int(8, y));
            for (var x = 9; x <= 14; x++) t.Add(new Vector2Int(x, 8));
            t.Add(new Vector2Int(14, 7));
            for (var x = 14; x >= 9; x--) t.Add(new Vector2Int(x, 6));
            for (var y = 5; y >= 0; y--) t.Add(new Vector2Int(8, y));
            t.Add(new Vector2Int(7, 0));
            t.Add(new Vector2Int(6, 0));
            return t.ToArray();
        }

        /// <summary>Grid position (column, row; row 0 at the bottom) to Field position.</summary>
        static Vector2 CellPos(Vector2 grid) => BoardCentre + (grid - new Vector2(7f, 7f)) * Cell;

        /// <summary>Turns a grid position from the bottom corner's point of view into corner k's.</summary>
        static Vector2 Rot(Vector2 grid, int k)
        {
            for (var i = 0; i < k; i++) grid = new Vector2(grid.y, 14f - grid.x);
            return grid;
        }

        /// <summary>Index on the shared track for a corner's progress (0..50).</summary>
        static int TrackIndex(int cornerIndex, int progress) => (cornerIndex * 13 + progress) % TrackLength;

        static bool Safe(int trackIndex) => trackIndex % 13 == 0 || trackIndex % 13 == 8;

        int TrackOf(Token t, int progress) => TrackIndex(corner[t.seat], progress);

        Vector2 SlotPos(int seat, int index, int progress)
        {
            var c = corner[seat];
            if (progress == InBase)
            {
                // two tokens side by side, four in a square
                var offset = tokensEach == 2
                    ? new Vector2((index * 2 - 1) * 72f, 0f)
                    : new Vector2((index % 2 * 2 - 1) * 72f, (index / 2 * 2 - 1) * 72f);
                return CellPos(Rot(new Vector2(2.5f, 2.5f), c)) + offset;
            }
            if (progress <= LastTrackStep) return CellPos(Track[TrackIndex(c, progress)]);
            return CellPos(Rot(new Vector2(7f, progress - 50), c));
        }

        // ---------- setup ----------

        protected override void OnStart()
        {
            players = Mode.Seats(2, 4);
            tokensEach = 4;
            corner = TableCorners(players); // the board looks the same from every side, so it can turn with the table
            colours = new Color[players];
            for (var p = 0; p < players; p++) colours[p] = CornerColours[corner[p]];

            var seats = Seats.For<Move>(Mode, players, Rng, BotDecide, 0f, 1f);
            names = new string[players];
            for (var p = 0; p < players; p++)
                names[p] = p == MySeat && Mode.play != GameMode.PassAndPlay ? "YOU" : seats[p].Name;

            SetSeats(names, colours);
            match = new TurnManager<Move>(seats, OnMove, TurnSeconds);
            match.TurnStarted += OnTurnStarted;
            match.TimedOut += OnTimedOut;
            match.Timer.WarningTick += s =>
            {
                if (!LocalTurn) return;
                Sfx.Play(Cue.Tick, 0.6f, 1.2f, false);
                seatCards[turn].badge.Beat();
            };
            // online: moves go through the match log; rolls are the server's; an absent player gets a stand-in bot
            if (OnlinePlay)
                online = new OnlineLink<Move>(match, m => m.roll,
                    seat => new BotPlayer<Move>(new Bot(names[seat] + "'s stand-in", BotPreset.Medium), BotDecide));

            BuildBoard();
            BuildTable(corner, Goal == 4 ? "All four tokens home wins" : Goal == 1 ? "First token home wins" : "First two tokens home wins", "ludo_token");

            for (var p = 0; p < players; p++)
            for (var i = 0; i < tokensEach; i++)
            {
                // Quick: one token starts on the track so nobody waits for a six to get going
                var t = new Token { seat = p, index = i, progress = Mode.variant != 1 && i == 0 ? 0 : InBase };
                t.pos = SlotPos(p, i, t.progress);
                // the rendered pawn is white and takes the seat's colour; without it, a disc with a white dot
                var pawn = Art.Get("ludo_token");
                t.image = Ui.Disc(tokenLayer, colours[p], t.pos, pawn != null ? PawnSize : TokenSize);
                if (pawn != null)
                {
                    t.image.sprite = pawn;
                    t.image.preserveAspect = true;
                    t.shine = Ui.Box(t.image.transform, Color.white, Vector2.zero, Vector2.one * PawnSize, null, false);
                    t.shine.sprite = Art.Get("ludo_token_shine");
                }
                else Ui.Disc(t.image.transform, Color.white, Vector2.zero, TokenSize * 0.4f);
                tokens.Add(t);
                depth.Add(t);
            }
            RefreshHomes();

            StartTurn(0, true);
        }

        /// <summary>A corner's colour; a corner nobody plays in is part of the night.</summary>
        Color CornerColour(int c) => System.Array.IndexOf(corner, c) >= 0 ? CornerColours[c] : Theme.Hex("5A4796");

        void BuildBoard()
        {
            // a board skin recolours the plain squares and the frame
            Looks.LudoBoard(SkinOf("Board"), SkinColour("Board") ?? Theme.Diamond, out cellColour, out frameColour);
            const float side = 15f * Cell;
            Kit.Plate(Field, frameColour, BoardCentre + new Vector2(0f, -5f), new Vector2(side + 44f, side + 54f), 40f, null, 14f);
            Kit.Shape(Field, Theme.Outline, BoardCentre, new Vector2(side + 8f, side + 8f), 26f); // shows between the squares as black lines
            var cellSize = new Vector2(Cell - 4f, Cell - 4f);

            for (var i = 0; i < TrackLength; i++)
            {
                var pos = CellPos(Track[i]);
                var start = i % 13 == 0;
                var colour = start ? CornerColour(i / 13) : cellColour;
                Box(pos, cellSize, colour, false);
                if (Safe(i)) Mark("ludo_star", pos, 54f, start ? Color.Lerp(colour, Color.white, 0.72f) : Theme.Hex("A48CFF"), 0f);
            }

            for (var c = 0; c < 4; c++)
            {
                var played = System.Array.IndexOf(corner, c) >= 0;
                var colour = CornerColour(c);
                for (var s = 1; s <= 5; s++) Box(CellPos(Rot(new Vector2(7f, s), c)), cellSize, colour, false);
                Mark("ludo_arrow", CellPos(Rot(new Vector2(7f, 0f), c)), 46f, colour, -90f * c); // where this colour turns off for home

                var centre = CellPos(Rot(new Vector2(2.5f, 2.5f), c));
                var size = new Vector2(6f * Cell - 4f, 6f * Cell - 4f);
                Kit.Shape(Field, colour, centre, size, 22f);
                yardLight[c] = Kit.Shape(Field, Color.clear, centre, size, 22f);
                var plate = Color.Lerp(colour, cellColour, 0.74f);
                Kit.Shape(Field, Theme.Outline, centre, new Vector2(318f, 318f), 44f);
                Kit.Shape(Field, played ? plate : colour.Shade(0.8f), centre, new Vector2(308f, 308f), 40f);
                if (!played) continue;
                var seat = System.Array.IndexOf(corner, c);
                for (var i = 0; i < tokensEach; i++)
                {
                    var at = SlotPos(seat, i, InBase);
                    Kit.Dot(Field, Theme.Outline, at, 108f);
                    Kit.Dot(Field, colour, at, 98f);
                    Kit.Dot(Field, colour.Shade(0.78f), at, 76f);
                }

                // this colour's quarter of the home square
                var wedge = Mark("ludo_wedge", CellPos(new Vector2(7f, 7f)) + (Vector2)(Quaternion.Euler(0f, 0f, -90f * c) * new Vector3(0f, -0.75f * Cell)), 0f, colour, -90f * c);
                wedge.SetSize(3f * Cell, 1.5f * Cell);
            }
            for (var c = 0; c < 4; c++)
                if (System.Array.IndexOf(corner, c) < 0)
                    Mark("ludo_wedge", CellPos(new Vector2(7f, 7f)) + (Vector2)(Quaternion.Euler(0f, 0f, -90f * c) * new Vector3(0f, -0.75f * Cell)), 0f, CornerColour(c), -90f * c)
                        .SetSize(3f * Cell, 1.5f * Cell);
            Kit.Draw(Field, Icon.Crown, CellPos(new Vector2(7f, 7f)), 74f);

            feet = new Image[4];
            aims = new Image[4];
            for (var i = 0; i < feet.Length; i++)
            {
                aims[i] = Kit.Ring(Field, Color.clear, Vector2.zero, Cell * 1.1f);
                feet[i] = Kit.Ring(Field, Color.clear, Vector2.zero, Cell * 1.3f);
            }
            tokenLayer = Ui.Node(Field, "Tokens", Vector2.zero, Field.sizeDelta);
        }

        Image Mark(string art, Vector2 pos, float size, Color colour, float turn)
        {
            var img = Ui.Box(Field, colour, pos, Vector2.one * size, null, false);
            img.sprite = Art.Get(art);
            img.raycastTarget = false;
            img.SetRot(turn);
            return img;
        }

        void RefreshHomes()
        {
            for (var p = 0; p < players; p++) seatCards[p].info.text = HomeCount(p) + "/" + Goal + " home";
        }

        protected override int Lessons => 2;

        /// <summary>First the dice, then which token to move.</summary>
        protected override bool Teach(out Lesson lesson)
        {
            lesson = default;
            if (!LocalTurn) return false;
            if (phase == Phase.Roll) lesson = new Lesson { move = HandMove.Tap, from = seatCards[turn].die + new Vector2(20f, -20f), line = "Tap the dice to roll", at = StatusPos };
            else if (phase == Phase.Pick && movable.Count > 0) lesson = new Lesson { move = HandMove.Tap, from = movable[0].pos, line = "Tap a token to move it", at = StatusPos, step = 1 };
            else return false;
            return true;
        }

        // ---------- turn flow ----------

        /// <summary>A player's turn begins with a roll. <paramref name="fresh"/> is false for a bonus roll.</summary>
        void StartTurn(int seat, bool fresh)
        {
            if (fresh)
            {
                sixes = 0;
                again = "";
            }
            rolled = false;
            phase = Phase.Roll;
            movable.Clear();
            match.Begin(seat, !fresh);
        }

        void OnTurnStarted(Turn<Move> t)
        {
            SendDie(t.Seat);
            turn = t.Seat;
            var local = match.CurrentPlayer.Kind == SeatKind.Local;
            if (!rolled)
            {
                Status(!local ? ShortName(turn) + " is rolling" : Mode.play == GameMode.PassAndPlay ? again + names[turn] + ": tap the dice"
                    : again.Length > 0 ? again + "Roll again" : "Your turn! Tap the dice", local);
                if (match.NeedsHandOff) PassTo(names[turn], BoardCentre.y);
            }
            else if (local) Status("Pick a token to move", true);
            else Status(ShortName(turn) + " is thinking");
            if (match.CurrentPlayer is BotPlayer<Move> bp)
            {
                // rolling is nothing to decide; a pick takes longer the more real choices there are
                var choices = 0;
                if (rolled)
                    for (var i = 0; i < movable.Count; i++)
                    {
                        var distinct = true;
                        for (var j = 0; j < i; j++) distinct &= movable[j].progress != movable[i].progress;
                        if (distinct) choices++;
                    }
                var weight = !rolled ? 0f : choices <= 2 ? 0.5f : 0.85f;
                bp.ThinkTime = b => b.ThinkTime(weight);
                considering = null;
                considerLeft = 0f;
            }
        }

        void OnTimedOut(int seat)
        {
            // vs bots, a player who keeps sleeping through turns forfeits; on one phone the game just moves for them
            if (seat == 0 && Mode.play == GameMode.Bot && match.MissedTurns(0) >= IdleLimit)
            {
                GameOver(false, "Timed out");
                return;
            }
            match.CurrentTurn.Submit(rolled ? Move.Token(tokens.IndexOf(BestMove(match.CurrentTurn.Seat))) : Move.Roll);
        }

        /// <summary>A bot's decision: roll, or pick a token. Easy picks at random among legal moves (GDD).</summary>
        Move BotDecide(Bot bot)
        {
            if (!rolled) return Move.Roll;
            var pick = bot.PicksRandom(Rng) ? movable[Rand(0, movable.Count)] : BestMove(turn);
            return Move.Token(tokens.IndexOf(pick));
        }

        void OnMove(int seat, Move move)
        {
            if (move.roll) StartRoll();
            else StartMove(tokens[move.token]);
        }

        protected override void OnTick(float dt)
        {
            TickVisuals(dt);
            timer -= dt;
            online?.Tick();
            match.Tick(dt);

            switch (phase)
            {
                case Phase.Roll:
                    if (LocalTurn && RollTouch)
                    {
                        Learned();
                        Local.Submit(Move.Roll);
                    }
                    break;

                case Phase.Rolling:
                    TumbleDie(dt);
                    if (timer <= 0f) AfterRoll();
                    break;

                case Phase.Pick:
                    if (LocalTurn && PointerDown)
                    {
                        var picked = TokenAt(PointerDownPos);
                        if (picked != null)
                        {
                            Learned(1);
                            Local.Submit(Move.Token(tokens.IndexOf(picked)));
                        }
                    }
                    break;

                case Phase.Moving:
                    TickMove(dt);
                    break;

                case Phase.Wait:
                    if (timer <= 0f)
                    {
                        var next = afterWait;
                        afterWait = null;
                        next?.Invoke();
                    }
                    break;

                case Phase.Over:
                    if (timer <= 0f) EndRound(won);
                    break;
            }
        }

        void StartRoll()
        {
            phase = Phase.Rolling;
            timer = 0.5f;
            ShakeDie(match.CurrentPlayer.Kind == SeatKind.Local);
        }

        void AfterRoll()
        {
            dice = online != null ? Mathf.Clamp(online.LastDice, 1, 6) : Rand(1, 7); // online, the server rolled it
            rolled = true;
            LandDie(dice, match.CurrentPlayer.Kind == SeatKind.Local);

            if (dice == 6) sixes++;
            else sixes = 0;
            if (sixes >= 3)
            {
                Say("Too lucky!", BoardCentre, Theme.Bad, 96);
                Status("Three sixes: turn over");
                WobbleDie(1f);
                Sfx.Play(Cue.Error, 0.7f);
                Wait(1f, () => StartTurn(NextSeat(), true));
                return;
            }

            if (dice == 6 && match.CurrentPlayer.Kind == SeatKind.Bot) BotFeels(turn, 0.3f, Feeling.Cool, Feeling.Love);

            movable.Clear();
            foreach (var t in tokens)
                if (t.seat == turn && CanMove(t))
                    movable.Add(t);

            if (movable.Count == 0)
            {
                Status(match.CurrentPlayer.Kind == SeatKind.Local && Mode.play != GameMode.PassAndPlay ? "No move this time" : ShortName(turn) + " cannot move");
                WobbleDie(0.45f);
                again = "Six! ";
                Wait(0.9f, () => PassOrRepeat(dice == 6));
                return;
            }

            var sameMove = true;
            foreach (var t in movable) sameMove &= t.progress == movable[0].progress;
            if (sameMove)
            {
                // only one real choice: move it automatically after half a second (GDD)
                var only = movable[0];
                Wait(0.5f, () => StartMove(only));
                return;
            }

            phase = Phase.Pick;
            match.Begin(turn); // the pick is the second decision of this turn
        }

        bool CanMove(Token t)
        {
            if (t.progress == InBase) return dice == 6;
            return t.progress + dice <= Home;
        }

        void StartMove(Token t)
        {
            Status(turn == MySeat && Mode.play != GameMode.PassAndPlay ? "You move " + dice : ShortName(turn) + " moves " + dice);
            phase = Phase.Moving;
            moving = t;
            stepsLeft = t.progress == InBase ? 1 : dice;
            stepT = 0f;
            movable.Clear();
        }

        void TickMove(float dt)
        {
            var t = moving;
            stepT += dt / StepTime;
            var from = SlotPos(t.seat, t.index, t.progress);
            var to = SlotPos(t.seat, t.index, t.progress + 1);
            var k = Mathf.Clamp01(stepT);
            t.pos = Vector2.Lerp(from, to, k) + new Vector2(0f, 26f * Mathf.Sin(Mathf.PI * k)); // a little hop per square
            t.image.SetPos(t.pos + new Vector2(0f, PawnLift));
            t.image.SetScale(1f + 0.3f * Mathf.Sin(Mathf.PI * k));
            if (stepT < 1f) return;

            stepT -= 1f;
            t.progress++;
            stepsLeft--;
            if (turn == MySeat) Score += 1;
            var hop = (t.progress == InBase + 1 ? 1 : dice) - stepsLeft;
            Sfx.Play(Cue.Hop, 0.55f, 0.9f + 0.06f * hop, false); // a tap per square, rising with every hop
            if (match.CurrentPlayer.Kind == SeatKind.Local) Haptics.Light();
            if (stepsLeft == 0) Land();
        }

        void Land()
        {
            var t = moving;
            moving = null;
            t.image.SetScale(1f);
            var bonusRoll = dice == 6;
            again = "Six! ";
            var pause = 0.35f;

            if (t.progress == Home)
            {
                bonusRoll = true;
                again = "Home! ";
                RefreshHomes();
                seatCards[turn].cheer = 1f;
                if (match.CurrentPlayer.Kind == SeatKind.Bot) BotFeels(turn, 0.6f, Feeling.Cool, Feeling.Love, Feeling.Laugh);
                var at = t.pos + new Vector2(0f, 40f);
                // a firework in the token's colour
                Burst(at, colours[turn], 18, 760f, 26f, 0.8f);
                Burst(at, Color.white, 8, 420f, 16f, 0.5f);
                Say(turn == MySeat ? "HOME!" : "Home!", at + new Vector2(0f, 40f), colours[turn], 72);
                if (turn == MySeat)
                {
                    Score += 100;
                    Sfx.Play(Cue.Jingle, 0.85f);
                    Haptics.Medium();
                }
                else Sfx.Play(Cue.Glass, 0.6f);
            }
            else if (t.progress <= LastTrackStep)
            {
                var at = TrackOf(t, t.progress);
                if (!Safe(at))
                {
                    foreach (var o in tokens)
                    {
                        if (o.seat == t.seat || o.progress < 0 || o.progress > LastTrackStep) continue;
                        if (TrackOf(o, o.progress) != at) continue;
                        // knocked off: it runs back the way it came, at most a second however far that is
                        o.running = true;
                        o.back = o.progress;
                        o.backSpeed = Mathf.Max(24f, o.progress);
                        o.leap = 0f;
                        pause = Mathf.Max(pause, o.back / o.backSpeed + 0.5f);
                        o.progress = InBase;
                        bonusRoll = true;
                        again = "Captured! ";
                        t.spin = 1f;
                        Burst(o.pos, Theme.Hex("D9D2C3"), 14, 380f, 30f, 0.55f); // puff of dust
                        HitStop(0.06f);
                        if (match.CurrentPlayer.Kind == SeatKind.Bot) BotFeels(turn, 0.7f, Feeling.Laugh, Feeling.Cool);
                        else if (match[o.seat].Kind == SeatKind.Bot) BotFeels(o.seat, 0.75f, Feeling.Cry, Feeling.Angry, Feeling.Wow);
                        if (turn == MySeat)
                        {
                            Score += 50;
                            Say("CAPTURED!", t.pos + new Vector2(0f, 60f), Theme.Good, 72);
                            // a bonk as it knocks the other token off, then a cheer
                            Sfx.Play(Cue.Thunk, 0.9f, 1.3f);
                            Sfx.Play(Cue.Jingle, 0.7f);
                            Shake(10f, 0.2f);
                            Haptics.Medium();
                        }
                        else
                        {
                            Say("Captured!", t.pos + new Vector2(0f, 60f), colours[turn], 64);
                            if (o.seat == MySeat && Mode.play != GameMode.PassAndPlay)
                            {
                                Shake(14f, 0.25f);
                                Sfx.Play(Cue.Thunk, 0.9f, 1.1f);
                                Sfx.Play(Cue.Fall, 0.7f);
                                Haptics.Strong();
                            }
                            else Sfx.Play(Cue.Thunk, 0.8f, 1.3f);
                        }
                    }
                }
            }

            if (HomeCount(turn) >= Goal)
            {
                var message = turn == MySeat && Mode.play != GameMode.PassAndPlay ? "YOU WIN!" : names[turn] + " wins";
                GameOver(turn == MySeat, message);
                return;
            }

            Wait(pause, () => PassOrRepeat(bonusRoll));
        }

        int HomeCount(int seat)
        {
            var n = 0;
            foreach (var t in tokens) if (t.seat == seat && t.progress == Home) n++;
            return n;
        }

        void PassOrRepeat(bool again)
        {
            if (again) StartTurn(turn, false);
            else StartTurn(NextSeat(), true);
        }

        int NextSeat() => (turn + 1) % players;

        void Wait(float seconds, System.Action then)
        {
            phase = Phase.Wait;
            timer = seconds;
            afterWait = then;
        }

        void GameOver(bool firstSeatWon, string message)
        {
            match.Stop();
            phase = Phase.Over;
            timer = 2.8f;
            won = firstSeatWon;
            movable.Clear();
            Status("");
            var cheer = firstSeatWon || Mode.play == GameMode.PassAndPlay;
            // the banner carries the sound, the vibration and the confetti
            Banner(message, cheer ? BannerKind.Win : BannerKind.Lose, null, BoardCentre.y, 2.3f);
            if (firstSeatWon)
            {
                Score += 300;
                Flash(Theme.Good, 0.3f);
            }
            if (HomeCount(turn) < Goal) return; // nobody won: the player slept through too many turns
            champion = turn;
            CrownSeat(turn);
            if (match[turn].Kind == SeatKind.Bot) BotFeels(turn, 1f, Feeling.Cool, Feeling.Laugh, Feeling.Love);
        }

        // ---------- choosing a move ----------

        /// <summary>The movable token under the finger: a tap on it, or on the square it would land on.</summary>
        Token TokenAt(Vector2 pos)
        {
            Token best = null;
            var bestDist = 95f;
            foreach (var t in movable)
            {
                var d = Mathf.Min(Vector2.Distance(pos, t.pos), Vector2.Distance(pos, t.pos + new Vector2(0f, PawnLift * 2f)), Vector2.Distance(pos, LandsOn(t)) + 20f);
                if (d >= bestDist) continue;
                best = t;
                bestDist = d;
            }
            return best;
        }

        /// <summary>The square a movable token would end on.</summary>
        Vector2 LandsOn(Token t) => SlotPos(t.seat, t.index, t.progress == InBase ? 0 : t.progress + dice);

        /// <summary>True if moving this token now would knock an opponent off.</summary>
        bool Captures(Token t)
        {
            var dest = t.progress == InBase ? 0 : t.progress + dice;
            if (dest > LastTrackStep) return false;
            var at = TrackOf(t, dest);
            if (Safe(at)) return false;
            foreach (var o in tokens)
                if (o.seat != t.seat && o.progress >= 0 && o.progress <= LastTrackStep && TrackOf(o, o.progress) == at) return true;
            return false;
        }

        Token BestMove(int seat)
        {
            Token best = null;
            var bestRating = float.MinValue;
            foreach (var t in movable)
            {
                if (t.seat != seat) continue;
                var r = Rate(t);
                if (r <= bestRating) continue;
                best = t;
                bestRating = r;
            }
            return best;
        }

        /// <summary>
        /// The GDD's bot priority, highest first: capture, reach home, leave the base on a six,
        /// escape danger, then move the furthest token; a move that wins comes before all. Each step outranks everything below it.
        /// </summary>
        float Rate(Token t)
        {
            if (t.progress == InBase) return 3000f;

            var dest = t.progress + dice;
            if (dest == Home && HomeCount(t.seat) + 1 >= Goal) return 9000f; // it wins the match
            if (dest <= LastTrackStep)
            {
                var at = TrackOf(t, dest);
                if (!Safe(at))
                    foreach (var o in tokens)
                        if (o.seat != t.seat && o.progress >= 0 && o.progress <= LastTrackStep && TrackOf(o, o.progress) == at)
                            return 5000f + o.progress; // capture, the further along the victim the better
            }
            if (dest == Home) return 4000f;

            var rating = 0f;
            if (t.progress <= LastTrackStep)
            {
                var here = TrackOf(t, t.progress);
                var destSafe = dest > LastTrackStep || Safe(TrackOf(t, dest)) || !Threatened(TrackOf(t, dest), t.seat);
                if (!Safe(here) && Threatened(here, t.seat) && destSafe) rating = 2000f; // escape danger
            }
            return rating + t.progress; // otherwise the furthest token
        }

        /// <summary>True if an opponent sits one to six squares behind this track square.</summary>
        bool Threatened(int trackIndex, int seat)
        {
            foreach (var o in tokens)
            {
                if (o.seat == seat || o.progress < 0 || o.progress > LastTrackStep) continue;
                var behind = (trackIndex - TrackOf(o, o.progress) + TrackLength) % TrackLength;
                if (behind >= 1 && behind <= 6) return true;
            }
            return false;
        }

        // ---------- visuals ----------

        void TickVisuals(float dt)
        {
            var picking = phase == Phase.Pick && LocalTurn;
            var bounce = Mathf.Abs(Mathf.Sin(Elapsed * 7f));
            var botPicking = phase == Phase.Pick && match != null && match.CurrentPlayer.Kind == SeatKind.Bot && movable.Count > 1;
            if (botPicking)
            {
                considerLeft -= dt;
                if (considering == null || considerLeft <= 0f)
                {
                    var next = movable[Random.Range(0, movable.Count)];
                    if (next == considering) next = movable[(movable.IndexOf(next) + 1) % movable.Count];
                    considering = next;
                    considerLeft = Random.Range(0.3f, 0.6f);
                }
            }

            foreach (var t in tokens)
            {
                if (t == moving) continue;
                if (t.running) RunBack(t, dt);
                else Rest(t, dt, picking, botPicking, bounce);
                if (t.spin > 0f)
                {
                    t.spin = Mathf.Max(0f, t.spin - dt * 2.5f);
                    t.image.SetRot(360f * (1f - t.spin));
                }
            }
            SortTokens();
            TickMarks(picking);

            var clock = match != null && match.WaitingForMove && match.CurrentPlayer.Kind == SeatKind.Local ? match.Timer : null;
            var active = phase == Phase.Over ? champion : turn;
            var beat = TickTable(dt, active, phase == Phase.Rolling ? timer : -1f, phase == Phase.Roll && LocalTurn, clock != null ? clock.Fraction : 1f, clock != null && clock.Warning);
            for (var p = 0; p < players; p++) yardLight[corner[p]].color = Color.white.Alpha(p == active ? 0.05f + 0.15f * beat : 0f); // their yard glows too
        }

        /// <summary>A token standing on its square.</summary>
        void Rest(Token t, float dt, bool picking, bool botPicking, float bounce)
        {
            // tokens sharing a square shrink and fan out so each one stays visible
            var slot = SlotPos(t.seat, t.index, t.progress);
            int sharing = 0, order = 0;
            foreach (var o in tokens)
            {
                if (o == moving || o.running || (SlotPos(o.seat, o.index, o.progress) - slot).sqrMagnitude > 1f) continue;
                if (o == t) order = sharing;
                sharing++;
            }
            var scale = 1f;
            if (sharing > 1)
            {
                var angle = 2f * Mathf.PI * order / sharing;
                slot += new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * 16f;
                scale = 0.76f;
            }

            // movable tokens bounce, the rest of the player's tokens dim, so nobody wonders which piece can move
            var alpha = 1f;
            var lift = 0f;
            if (picking && t.seat == turn)
            {
                if (movable.Contains(t)) lift = 16f * bounce;
                else alpha = 0.45f;
            }
            else if (botPicking && t == considering) lift = 10f + 8f * bounce; // the token it is weighing up
            else if (t.seat == champion && t.progress == Home) lift = 34f * Mathf.Abs(Mathf.Sin(Elapsed * 6f + t.index)); // dances

            t.image.color = colours[t.seat].Alpha(alpha);
            if (t.shine != null) t.shine.color = Color.white.Alpha(alpha);
            t.pos = Vector2.Lerp(t.pos, slot, 1f - Mathf.Exp(-16f * dt));
            t.image.SetPos(t.pos + new Vector2(0f, lift + PawnLift));
            t.image.SetScale(Mathf.Lerp(t.image.transform.localScale.x, scale, 0.5f));
        }

        /// <summary>A captured token running home with its tail between its legs: square by square back to its start, then a jump into the base.</summary>
        void RunBack(Token t, float dt)
        {
            if (t.back > 0f)
            {
                var before = Mathf.CeilToInt(t.back);
                t.back = Mathf.Max(0f, t.back - t.backSpeed * dt);
                var at = Mathf.FloorToInt(t.back);
                var ground = Vector2.Lerp(SlotPos(t.seat, t.index, at), SlotPos(t.seat, t.index, Mathf.Min(at + 1, LastTrackStep)), t.back - at);
                t.pos = ground + new Vector2(0f, 12f * Mathf.Abs(Mathf.Sin(t.back * Mathf.PI)));
                t.image.SetRot(14f * Mathf.Sin(t.back * Mathf.PI));
                if (before / 3 != Mathf.CeilToInt(t.back) / 3) Sfx.Play(Cue.Hop, 0.35f, 0.75f + 0.5f * t.back / LastTrackStep, false);
            }
            else
            {
                t.leap += dt / 0.3f;
                var k = Mathf.Clamp01(t.leap);
                t.pos = Vector2.Lerp(SlotPos(t.seat, t.index, 0), SlotPos(t.seat, t.index, InBase), k) + new Vector2(0f, 110f * Mathf.Sin(k * Mathf.PI));
                t.image.SetRot(0f);
                if (k >= 1f)
                {
                    t.running = false;
                    Burst(t.pos, Theme.Hex("D9D2C3"), 8, 240f, 22f, 0.4f);
                    Sfx.Play(Cue.Place, 0.6f, 0.8f);
                }
            }
            t.image.color = colours[t.seat];
            t.image.SetPos(t.pos + new Vector2(0f, PawnLift));
            t.image.SetScale(1f);
        }

        /// <summary>Tokens nearer the bottom of the board stand in front of those further up; whichever is on the move is in front of all.</summary>
        void SortTokens()
        {
            depth.Sort(FrontLast);
            var place = 0;
            foreach (var t in depth)
                if (t != moving) Stand(t, place++);
            if (moving != null) Stand(moving, place);
        }

        static void Stand(Token t, int place)
        {
            if (t.image.transform.GetSiblingIndex() != place) t.image.transform.SetSiblingIndex(place);
        }

        static readonly System.Comparison<Token> FrontLast = (a, b) =>
        {
            var y = Mathf.RoundToInt(b.pos.y).CompareTo(Mathf.RoundToInt(a.pos.y));
            return y != 0 ? y : a.seat != b.seat ? a.seat.CompareTo(b.seat) : a.index.CompareTo(b.index);
        };

        /// <summary>While the player picks: a white ring under every token that may move, and one where each would land, red if it knocks someone off.</summary>
        void TickMarks(bool picking)
        {
            var throb = 0.5f + 0.5f * Mathf.Sin(Elapsed * 7f);
            for (var i = 0; i < feet.Length; i++)
            {
                var on = picking && i < movable.Count;
                feet[i].color = on ? Color.white.Alpha(0.6f + 0.4f * throb) : Color.clear;
                var hit = on && Captures(movable[i]);
                aims[i].color = on ? (hit ? Theme.Bad : Color.Lerp(colours[turn], Theme.Outline, 0.25f)).Alpha(0.65f + 0.35f * throb) : Color.clear;
                if (!on) continue;
                feet[i].SetPos(movable[i].pos);
                aims[i].SetPos(LandsOn(movable[i]));
                aims[i].SetScale((hit ? 1.4f : 0.85f) + 0.2f * throb); // round the token it would knock off
            }
        }
    }
}
