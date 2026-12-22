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
    /// Turns run on the shared match framework: each decision (roll, then pick a token) is one
    /// turn of the <see cref="TurnManager{TMove}"/>, taken by a local player, a bot or (later) a remote one.
    ///
    /// Score (the phone's first player): 1 per square moved, 50 per capture, 100 per token home, 300 for winning.
    /// </summary>
    [MiniGame("ludo", "Tapzy Ludo", Kind = "Board", Colour = "F2F2F7", Order = 7, DiamondLimit = 4, WinMedium = 2, WinHard = 2, WinOnline = 2,
        MaxBots = 3, PassAndPlay = true, Online = true, Variants = "Quick,Classic",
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
        const float TokenSize = 56f;
        const float StepTime = 0.11f;
        const float TurnSeconds = 10f;
        const int IdleLimit = 3; // vs bots: turns in a row the player may sleep through before the match is forfeited
        const float RingSize = 390f;

        static readonly Vector2 BoardCentre = new Vector2(0f, 190f);
        static readonly Vector2 DicePos = new Vector2(0f, -650f);
        Color cellColour = Theme.Hex("EEF2FF"), frameColour = Theme.Panel, dieTint = Color.white;
        static readonly Vector2Int[] Track = BuildTrack();
        static readonly Color[] CornerColours = { Theme.Palette[1], Theme.Palette[0], Theme.Palette[2], Theme.Palette[3] };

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

        enum Phase { Roll, Rolling, Pick, Moving, Wait, Over }

        class Token
        {
            public int seat, index, progress;
            public Image image;
            public Vector2 pos;
            public float spin; // > 0 while doing its capture spin
        }

        int players, tokensEach;
        int[] corner;   // seat -> board corner (2 players sit opposite each other)
        string[] names;
        Color[] colours;
        readonly Image[] bases = new Image[4];
        // a bot picking a token looks from one to another before it moves (cosmetic)
        Token considering;
        float considerLeft, lastEmote = -10f;
        readonly List<Token> tokens = new List<Token>();
        readonly List<Token> movable = new List<Token>();
        readonly Image[] pips = new Image[7];

        TurnManager<Move> match;
        OnlineLink<Move> online;
        Phase phase = Phase.Wait;
        int turn, dice = 6, sixes;
        bool rolled;
        float timer, flicker, squash, wobble;
        int tumble;
        System.Action afterWait;
        Token moving;
        int stepsLeft;
        float stepT;
        bool won;

        Image diceBack, diceBox, ring, ringBack;
        Text status, rollHint;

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
                    ? new Vector2((index * 2 - 1) * 66f, -24f)
                    : new Vector2((index % 2 * 2 - 1) * 60f, -24f + (index / 2 * 2 - 1) * 50f);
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
            corner = players == 2 ? new[] { 0, 2 } : players == 3 ? new[] { 0, 1, 2 } : new[] { 0, 1, 2, 3 };
            colours = new Color[players];
            for (var p = 0; p < players; p++) colours[p] = CornerColours[corner[p]];

            var seats = Seats.For<Move>(Mode, players, Rng, BotDecide, 0f, 1f);
            names = new string[players];
            for (var p = 0; p < players; p++)
                names[p] = p == MySeat && Mode.play != GameMode.PassAndPlay ? "YOU" : seats[p].Name;

            match = new TurnManager<Move>(seats, OnMove, TurnSeconds);
            match.TurnStarted += OnTurnStarted;
            match.TimedOut += OnTimedOut;
            match.Timer.WarningTick += s => { if (LocalTurn) Sfx.Play(Cue.Tick, 0.6f, 1.2f, false); };
            // online: moves go through the match log; rolls are the server's; an absent player gets a stand-in bot
            if (OnlinePlay)
                online = new OnlineLink<Move>(match, m => m.roll,
                    seat => new BotPlayer<Move>(new Bot(names[seat] + "'s stand-in", BotPreset.Medium), BotDecide));

            BuildBoard();
            BuildDice();

            for (var p = 0; p < players; p++)
            for (var i = 0; i < tokensEach; i++)
            {
                // Quick: one token starts on the track so nobody waits for a six to get going
                var t = new Token { seat = p, index = i, progress = Mode.variant != 1 && i == 0 ? 0 : InBase };
                t.pos = SlotPos(p, i, t.progress);
                // the rendered pawn is white and takes the seat's colour; without it, a disc with a white dot
                var pawn = Art.Get("ludo_token");
                t.image = Disc(t.pos, pawn != null ? TokenSize * 1.4f : TokenSize, colours[p]);
                if (pawn != null)
                {
                    t.image.sprite = pawn;
                    t.image.preserveAspect = true;
                }
                else Ui.Disc(t.image.transform, Color.white, Vector2.zero, TokenSize * 0.4f);
                tokens.Add(t);
            }

            StartTurn(0, true);
        }

        void BuildBoard()
        {
            // board skins: marble and night garden recolour the plain squares and the frame
            switch (SkinOf("Board"))
            {
                case "marble_board":
                    cellColour = Theme.Hex("ECE7DE");
                    frameColour = Theme.Hex("8C8478");
                    break;
                case "night_garden_board":
                    cellColour = Theme.Hex("3E6B52");
                    frameColour = Theme.Hex("1F3B2C");
                    break;
            }
            Box(BoardCentre, new Vector2(15f * Cell + 28f, 15f * Cell + 28f), frameColour);
            var cellSize = new Vector2(Cell - 4f, Cell - 4f);

            for (var i = 0; i < TrackLength; i++)
            {
                var pos = CellPos(Track[i]);
                if (i % 13 == 0) Box(pos, cellSize, CornerColours[i / 13], false);
                else
                {
                    Box(pos, cellSize, cellColour, false);
                    if (Safe(i)) Disc(pos, Cell * 0.6f, Theme.TextDim); // marked safe square
                }
            }

            for (var c = 0; c < 4; c++)
            {
                var seat = System.Array.IndexOf(corner, c);
                var colour = seat >= 0 ? CornerColours[c] : CornerColours[c].Shade(0.4f); // empty corners sit in the dark
                for (var s = 1; s <= 5; s++) Box(CellPos(Rot(new Vector2(7f, s), c)), cellSize, colour, false);

                var centre = CellPos(Rot(new Vector2(2.5f, 2.5f), c));
                bases[c] = Box(centre, new Vector2(6f * Cell - 8f, 6f * Cell - 8f), colour);
                Box(centre + new Vector2(0f, -24f), new Vector2(300f, tokensEach == 2 ? 180f : 240f), seat >= 0 ? cellColour : colour.Shade(0.8f));
                if (seat < 0) continue;
                for (var i = 0; i < tokensEach; i++) Disc(SlotPos(seat, i, InBase), TokenSize + 22f, colour.Shade(0.7f));
                Label(names[seat], centre + new Vector2(0f, 150f), seat == MySeat ? 44 : 34, Theme.Text, 400f);
            }

            Box(CellPos(new Vector2(7f, 7f)), new Vector2(3f * Cell - 4f, 3f * Cell - 4f), Theme.Coin);
            Label("HOME", CellPos(new Vector2(7f, 7f)), 44, Theme.Text, 240f);
        }

        void BuildDice()
        {
            status = Label("", new Vector2(0f, -400f), 52, Theme.Text, 1000f);

            // the turn timer is a ring around the dice: it drains, then ticks and pulses red for the last five seconds
            ringBack = Disc(DicePos, RingSize, Theme.PanelLight);
            ring = Disc(DicePos, RingSize, Theme.Coin);
            ring.type = Image.Type.Filled;
            ring.fillMethod = Image.FillMethod.Radial360;
            ring.fillOrigin = (int)Image.Origin360.Top;
            ring.fillClockwise = false;
            Disc(DicePos, RingSize - 80f, Theme.GameBg);

            diceBack = Box(DicePos, new Vector2(230f, 230f), colours[0]);
            dieTint = SkinColour("Dice") ?? Color.white;
            diceBox = Box(DicePos, new Vector2(186f, 186f), dieTint);
            const float o = 48f;
            var spots = new[]
            {
                new Vector2(-o, o), new Vector2(o, o), new Vector2(-o, 0f), new Vector2(o, 0f),
                new Vector2(-o, -o), new Vector2(o, -o), Vector2.zero
            };
            for (var i = 0; i < pips.Length; i++) pips[i] = Ui.Disc(diceBox.transform, Theme.Dark, spots[i], 34f);
            if (DiceArt.Ready) diceBox.rectTransform.sizeDelta = new Vector2(250f, 250f); // the render has a margin round the die
            ShowFace(dice);

            rollHint = Label("TAP OR SWIPE TO ROLL", new Vector2(0f, -872f), 44, Theme.Coin);
            Ui.Label(Field, GoalText + "  \u00b7  a six or a capture rolls again", 28, Theme.TextDim,
                new Vector2(0f, -925f), new Vector2(1040f, 40f));
        }

        void ShowFace(int value)
        {
            var face = Faces[Mathf.Clamp(value, 1, 6) - 1];
            var rendered = DiceArt.ShowFace(diceBox, value, dieTint);
            for (var i = 0; i < pips.Length; i++) pips[i].Show(!rendered && face[i]);
        }

        // ---------- turn flow ----------

        /// <summary>A player's turn begins with a roll. <paramref name="fresh"/> is false for a bonus roll.</summary>
        void StartTurn(int seat, bool fresh)
        {
            if (fresh) sixes = 0;
            rolled = false;
            phase = Phase.Roll;
            movable.Clear();
            match.Begin(seat, !fresh);
        }

        void OnTurnStarted(Turn<Move> t)
        {
            turn = t.Seat;
            diceBack.color = colours[turn];
            var local = match.CurrentPlayer.Kind == SeatKind.Local;
            if (!rolled)
            {
                status.text = local ? (Mode.play == GameMode.PassAndPlay ? names[turn] + ": roll!" : "Your turn!") : names[turn] + " is rolling";
                if (match.NeedsHandOff) Pop("Pass to " + names[turn], BoardCentre, colours[turn], 84);
            }
            else if (local) status.text = "Pick a token";
            else status.text = names[turn] + " is thinking";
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
            status.color = colours[turn];
            for (var c = 0; c < 4; c++)
            {
                var seat = System.Array.IndexOf(corner, c);
                if (seat >= 0) bases[c].color = seat == turn ? colours[seat] : colours[seat].Shade(0.55f);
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
                    // tap the dice (or anywhere below the board), or swipe to throw
                    if (LocalTurn && ((PointerDown && PointerDownPos.y < BoardCentre.y - 7.5f * Cell) || Swipe != Vector2Int.zero))
                        Local.Submit(Move.Roll);
                    break;

                case Phase.Rolling:
                    flicker -= dt;
                    if (flicker <= 0f)
                    {
                        flicker = 0.06f;
                        // cosmetic tumble; the real roll comes from the seeded generator
                        if (DiceArt.ShowTumble(diceBox, tumble++, dieTint)) foreach (var pip in pips) pip.Show(false);
                        else
                        {
                            ShowFace(Random.Range(1, 7));
                            diceBox.SetRot(Random.Range(-18f, 18f));
                        }
                    }
                    if (timer <= 0f) AfterRoll();
                    break;

                case Phase.Pick:
                    if (LocalTurn && PointerDown)
                    {
                        var picked = TokenAt(PointerDownPos);
                        if (picked != null) Local.Submit(Move.Token(tokens.IndexOf(picked)));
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
            flicker = 0f;
            Sfx.Play(Cue.DiceShake, 0.8f); // the dice rattles in the hand
            if (match.CurrentPlayer.Kind == SeatKind.Local) Haptics.Light();
        }

        /// <summary>A bot reacts out loud now and then, from its corner of the board. Never more than one line every few seconds.</summary>
        void BotSays(int seat, string text, float chance)
        {
            if (Elapsed - lastEmote < 3f || Random.value > chance) return;
            lastEmote = Elapsed;
            Pop(text, bases[corner[seat]].GetPos() + new Vector2(0f, 40f), colours[seat], 60);
        }

        void AfterRoll()
        {
            dice = online != null ? Mathf.Clamp(online.LastDice, 1, 6) : Rand(1, 7); // online, the server rolled it
            rolled = true;
            ShowFace(dice);
            diceBox.SetRot(0f);
            squash = 1f;
            Sfx.Play(Cue.DiceThrow, 0.9f); // and lands
            if (dice == 6) Sfx.Play(Cue.Glass, 0.6f, 1.2f); // a six rings
            if (match.CurrentPlayer.Kind == SeatKind.Local) Haptics.Medium();

            if (dice == 6) sixes++;
            else sixes = 0;
            if (sixes >= 3)
            {
                Pop("Too lucky!", DicePos + new Vector2(0f, 230f), Theme.Bad, 72);
                wobble = 1f;
                Sfx.Play(Cue.Error, 0.7f);
                Wait(1f, () => StartTurn(NextSeat(), true));
                return;
            }

            if (dice == 6 && match.CurrentPlayer.Kind == SeatKind.Bot) BotSays(turn, "Yes!", 0.3f);

            movable.Clear();
            foreach (var t in tokens)
                if (t.seat == turn && CanMove(t))
                    movable.Add(t);

            if (movable.Count == 0)
            {
                Pop("No move", DicePos + new Vector2(0f, 230f), Theme.TextDim, 64);
                Wait(0.8f, () => PassOrRepeat(dice == 6));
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
            phase = Phase.Moving;
            moving = t;
            stepsLeft = t.progress == InBase ? 1 : dice;
            stepT = 0f;
            movable.Clear();
            t.image.transform.SetAsLastSibling();
        }

        void TickMove(float dt)
        {
            var t = moving;
            stepT += dt / StepTime;
            var from = SlotPos(t.seat, t.index, t.progress);
            var to = SlotPos(t.seat, t.index, t.progress + 1);
            var k = Mathf.Clamp01(stepT);
            t.pos = Vector2.Lerp(from, to, k) + new Vector2(0f, 26f * Mathf.Sin(Mathf.PI * k)); // a little hop per square
            t.image.SetPos(t.pos);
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

            if (t.progress == Home)
            {
                bonusRoll = true;
                var at = t.pos + new Vector2(0f, 40f);
                // a firework in the token's colour
                Burst(at, colours[turn], 18, 760f, 26f, 0.8f);
                Burst(at, Color.white, 8, 420f, 16f, 0.5f);
                Pop(turn == MySeat ? "HOME!" : "Home!", at + new Vector2(0f, 40f), colours[turn], 72);
                var left = Goal - HomeCount(turn);
                if (left > 0) Toast(names[turn] + ": " + left + " more to win", -470f, 1.6f);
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
                        o.progress = InBase; // knocked off: it flies back to its base
                        bonusRoll = true;
                        t.spin = 1f;
                        Burst(o.pos, Theme.Hex("D9D2C3"), 14, 380f, 30f, 0.55f); // puff of dust
                        HitStop(0.06f);
                        if (match.CurrentPlayer.Kind == SeatKind.Bot) BotSays(turn, Random.value < 0.5f ? "Gotcha!" : "Sorry!", 0.7f);
                        else if (match[o.seat].Kind == SeatKind.Bot) BotSays(o.seat, Random.value < 0.5f ? "Noo!" : "Hey!", 0.7f);
                        if (turn == MySeat)
                        {
                            Score += 50;
                            Pop("CAPTURED!", t.pos + new Vector2(0f, 60f), Theme.Good, 72);
                            // a bonk as it knocks the other token off, then a cheer
                            Sfx.Play(Cue.Thunk, 0.9f, 1.3f);
                            Sfx.Play(Cue.Jingle, 0.7f);
                            Shake(10f, 0.2f);
                            Haptics.Medium();
                        }
                        else
                        {
                            Pop("Captured!", t.pos + new Vector2(0f, 60f), colours[turn], 64);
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

            Wait(0.35f, () => PassOrRepeat(bonusRoll));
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
            timer = 2.2f;
            won = firstSeatWon;
            movable.Clear();
            status.text = "";
            Box(BoardCentre, new Vector2(940f, 280f), Theme.Dark).transform.SetAsLastSibling();
            var cheer = firstSeatWon || Mode.play == GameMode.PassAndPlay;
            Label(message, BoardCentre, 96, cheer ? Theme.Coin : Theme.Text, 900f);
            if (firstSeatWon)
            {
                Score += 300;
                Flash(Theme.Good, 0.3f);
            }
            if (cheer)
            {
                Burst(BoardCentre + new Vector2(-250f, 100f), Theme.Coin, 20, 800f, 26f, 0.9f);
                Burst(BoardCentre + new Vector2(250f, 100f), colours[turn], 20, 800f, 26f, 0.9f);
                Sfx.Play(Cue.Win, 0.9f);
                Haptics.Strong();
            }
            else
            {
                Sfx.Play(Cue.Fall, 0.8f);
                Haptics.Medium();
            }
        }

        // ---------- choosing a move ----------

        Token TokenAt(Vector2 pos)
        {
            Token best = null;
            var bestDist = 95f;
            foreach (var t in movable)
            {
                var d = Vector2.Distance(pos, t.pos);
                if (d >= bestDist) continue;
                best = t;
                bestDist = d;
            }
            return best;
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
            var glide = 1f - Mathf.Exp(-16f * dt);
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

                // tokens sharing a square shrink and fan out so each one stays visible
                var slot = SlotPos(t.seat, t.index, t.progress);
                int sharing = 0, order = 0;
                foreach (var o in tokens)
                {
                    if (o == moving || (SlotPos(o.seat, o.index, o.progress) - slot).sqrMagnitude > 1f) continue;
                    if (o == t) order = sharing;
                    sharing++;
                }
                var scale = 1f;
                if (sharing > 1)
                {
                    var angle = 2f * Mathf.PI * order / sharing;
                    slot += new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * 15f;
                    scale = 0.78f;
                }

                // movable tokens bounce, the rest of the player's tokens dim, so nobody wonders which piece can move
                var alpha = 1f;
                var lift = 0f;
                if (picking && t.seat == turn)
                {
                    if (movable.Contains(t))
                    {
                        lift = 16f * bounce;
                        t.image.transform.SetAsLastSibling();
                    }
                    else alpha = 0.4f;
                }
                else if (botPicking && t == considering)
                {
                    lift = 10f + 8f * bounce; // the token it is weighing up
                    t.image.transform.SetAsLastSibling();
                }
                t.image.color = colours[t.seat].Alpha(alpha);

                t.pos = Vector2.Lerp(t.pos, slot, glide);
                t.image.SetPos(t.pos + new Vector2(0f, lift));
                t.image.SetScale(Mathf.Lerp(t.image.transform.localScale.x, scale, 0.5f));

                if (t.spin > 0f)
                {
                    t.spin = Mathf.Max(0f, t.spin - dt * 2.5f);
                    t.image.SetRot(360f * (1f - t.spin));
                }
            }

            // the dice squashes as it lands, and wobbles on "Too lucky!"
            if (squash > 0f) squash = Mathf.Max(0f, squash - dt * 5f);
            if (wobble > 0f)
            {
                wobble = Mathf.Max(0f, wobble - dt * 1.4f);
                diceBox.SetRot(Mathf.Sin(wobble * 40f) * 22f * wobble);
            }
            diceBox.transform.localScale = new Vector3(1f + 0.25f * squash, 1f - 0.2f * squash, 1f);

            var waiting = match != null && match.WaitingForMove && match.CurrentPlayer.Kind == SeatKind.Local;
            ring.Show(waiting);
            ringBack.Show(waiting);
            if (waiting)
            {
                var timerClock = match.Timer;
                ring.fillAmount = timerClock.Fraction;
                ring.color = timerClock.Warning ? Theme.Bad : Theme.Coin;
                ring.SetScale(timerClock.Warning ? 1f + 0.04f * Mathf.Abs(Mathf.Sin(Elapsed * 10f)) : 1f);
            }

            var canRoll = LocalTurn && phase == Phase.Roll;
            rollHint.Show(canRoll);
            if (canRoll)
            {
                rollHint.SetScale(1f + 0.08f * Mathf.Sin(Elapsed * 6f));
                diceBack.SetScale(1f + 0.05f * Mathf.Abs(Mathf.Sin(Elapsed * 4f)));
            }
            else diceBack.SetScale(1f);
        }
    }
}
