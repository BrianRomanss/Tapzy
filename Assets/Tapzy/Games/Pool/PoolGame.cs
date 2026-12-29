using System.Collections.Generic;
using Tapzy.Contract;
using Tapzy.GameKit;
using Tapzy.GameKit.Match;
using Tapzy.UI;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;
using Ball = Tapzy.Games.Pool.PoolTable.Ball;

namespace Tapzy.Games.Pool
{
    /// <summary>
    /// Tapzy Pool in 3D (GDD v2): 8-ball, 1v1. The Blender table, balls and cue under a fixed camera
    /// looking straight down, big on the screen, with the table's long side up the screen; the physics stays
    /// flat (<see cref="PoolTable"/>, which also holds the rules).
    ///
    /// Controls: drag on the table to turn the cue round the cue ball (it turns from where it points, so
    /// a new touch never makes it jump); roll the fine-aim wheel on the left for small turns; pull the
    /// power slider on the right down and let go to shoot; set spin on the cue-ball icon. With ball in hand, drag the cue ball.
    /// On the 8, tap a pocket to call it (it is called for you from your aim until you do).
    ///
    /// Modes: vs a bot (aim noise by level), two players on one phone, online 1v1. The guideline
    /// shows the cue ball's path, the first ball hit and where it goes, and gets shorter on Hard and online.
    ///
    /// Score (the phone's first player): 40 per own ball, +50 clean break, +20 per extra ball in a combo,
    /// +30 for a bank, 300 for winning, minus 20 per foul.
    ///
    /// Look pass (Dec 2026, after the reference videos): a dark navy room with a pool of light under the
    /// table, both players at the top on cards (<see cref="VersusCard"/>: the turn clock round the face, seven ball
    /// places for their group, potted ones greyed), a rail under the table where potted balls roll in,
    /// controls that dim on the opponent's turn, and banners: "You are Stripes!", fouls ("Nova potted the
    /// cue ball", ball in hand), COMBO, Clean break, You Win (with an award toast). The default cloth stays
    /// green: blue is the Royal Blue skin sold in the shop.
    /// </summary>
    [MiniGame("pool", "Tapzy Pool", Kind = "Board", Colour = "1E94D6", Order = 6, DiamondLimit = 5, PassAndPlay = true, Online = true,
        MaxScorePerSecond = 3f, ScoreBase = 1000f, MinDuration = 15f, MissionScore = 200)]
    public class PoolGame : MiniGameBase
    {
        const float TurnSeconds = 30f;
        const int IdleLimit = 3;
        const int MaxTurns = 160;            // a backstop: then fewer balls left wins
        const float TableFieldY = -52f;
        const float TableFieldWidth = 900f;  // the table's short side, rails included
        const float TableFieldHeight = 1620f;
        const float CardsY = 859f, CardH = 162f; // the two player cards above the table
        const float StatusY = -836f;         // on the wood at the near end of the table
        const float RailY = -907f;           // the potted-ball rail under the table
        const float RailHalf = 330f, RailBall = 44f;
        const float CameraElevation = 89.5f; // straight down, so the table is as big as its slot
        const float CameraDistance = 34f;
        const float OutW = PoolTable.W + 2f * 1.6f, OutL = PoolTable.L + 2f * 1.6f; // rails included

        static readonly Vector2 SliderTop = new Vector2(495f, 640f), SliderBottom = new Vector2(495f, -600f);
        static readonly Vector2 SpinAt = new Vector2(-495f, -700f);
        // the fine-aim wheel, opposite the power slider: a full-length roll turns the cue a few degrees
        static readonly Vector2 WheelTop = new Vector2(-495f, 640f), WheelBottom = new Vector2(-495f, -540f);
        const float WheelDegreesPerUnit = 8f / 1080f, WheelRidgeGap = 54f;
        // drags this close to the cue ball are ignored: the angle swings wildly there
        const float AimDeadZone = PoolTable.R * 2.5f;
        const float SpinSize = 84f;
        const float SpinReach = 60f; // finger travel for full spin: wider than the small icon, so it stays easy to set

        string tableSkin = "classic_green", cueSkin = "classic";
        bool fireTrail;
        float trailTimer, rollTime;

        enum Phase { Aim, Strike, Moving, Pause, Over }
        enum Drag { None, Aim, Fine, Power, Spin, Place }

        PoolTable table;
        TurnManager<Shot> match;
        OnlineLink<Shot> online;
        Phase phase;
        Drag drag;
        int turn, calledPocket = -1, turnsTaken;
        bool userCalled, won, onEightAtShot;
        float timer, slowLeft, power, shownPower, pressY, strikeLeft, lastY, wheelRoll, lastClick = -1f, lastThud = -1f, glow;
        Vector2 aim = Vector2.right, shownAim = Vector2.right, spin, lastBoard;
        Shot pending;
        Shot? botPlan;
        BotHand botHand;
        float botTime;
        System.Action afterPause;
        readonly string[] names = new string[2];

        // 3D
        Camera cam;
        Transform world, cue;
        readonly Dictionary<Ball, Transform> bodies = new Dictionary<Ball, Transform>();
        readonly Dictionary<Ball, float> sinking = new Dictionary<Ball, float>();

        // screen
        readonly List<Image> lines = new List<Image>(), wheelRidges = new List<Image>();
        Image ghost, pocketGlow, sliderFill, sliderKnob, spinDot, placeHint;
        readonly VersusCard[] cards = new VersusCard[2];
        bool aimed; // the player has turned the cue once, so the teaching hand moves on to the power slider
        readonly Text[] tallyText = new Text[2];
        // the look pass: seven ball slots per player, the potted-ball rail, the controls that dim
        readonly Image[,] slots = new Image[2, 7];
        readonly List<(Image img, float x)> railBalls = new List<(Image, float)>();
        CanvasGroup controls;
        RectTransform bigSpin; // the cue ball large beside the finger while spin is set, as the finger hides the small one
        Image bigSpinDot;

        /// <summary>The ball colours, by number (1-7 solids, 8 black, 9-15 the same colours striped).</summary>
        static readonly Color[] BallColours =
        {
            Color.white, Theme.Hex("F5C518"), Theme.Hex("1E4FD8"), Theme.Hex("D62828"), Theme.Hex("6A2C91"),
            Theme.Hex("F77F00"), Theme.Hex("1B8A3C"), Theme.Hex("7A1F1F"), Theme.Hex("111111")
        };
        static Color BallColour(int number) => BallColours[number > 8 ? number - 8 : number];
        readonly List<(Image image, float age, float life)> fades = new List<(Image, float, float)>();

        protected override string Hint => "Sink your group, then the 8!";
        protected override bool World3D => true;
        protected override Color Background => Theme.Hex("0A1430");

        bool LocalTurn => match != null && match.WaitingForMove && match.CurrentPlayer.Kind == SeatKind.Local;

        /// <summary>How far the guideline reaches: the cue ball's path, then the hit ball's. Shorter on Hard and online (GDD).</summary>
        (float cuePath, float ballPath) Guide =>
            Mode.play == GameMode.Online ? (5f, 1f)
            : Mode.play == GameMode.Bot && Mode.level == BotLevel.Easy ? (40f, 4f)
            : Mode.play == GameMode.Bot && Mode.level == BotLevel.Hard ? (6f, 1.2f)
            : (14f, 2.5f);

        // ---------- setup ----------

        protected override void OnStart()
        {
            table = new PoolTable(Rng);
            table.Click += (speed, at) => Sound(ref lastClick, 1500f, speed, 0.025f);
            table.Thud += (speed, at) => Sound(ref lastThud, 170f, speed, 0.06f);
            table.Dropped += OnDropped;

            BuildWorld();
            BuildScreen();

            var seats = Seats.For<Shot>(Mode, 2, Rng, BotShot, 0f, 1f);
            for (var i = 0; i < 2; i++) names[i] = seats[i].Name;
            match = new TurnManager<Shot>(seats, OnMove, TurnSeconds);
            match.TurnStarted += OnTurnStarted;
            match.TimedOut += OnTimedOut;
            // online: shots go through the match log, with where every ball came to rest on the shooter's phone
            if (OnlinePlay)
                online = new OnlineLink<Shot>(match, null,
                    seat => new BotPlayer<Shot>(new Bot(names[seat] + "'s stand-in", BotPreset.Medium), BotShot), PlayAhead);
            match.Timer.WarningTick += s =>
            {
                if (!LocalTurn) return;
                cards[turn].badge.Beat();
                Sfx.Play(Cue.Tick, 0.6f, 1.2f, false);
            };
            SetSeats(names, SideColours);
            BuildCards();
            ShowTally();
            match.Start(0);
            Draw(0f);
        }

        void BuildWorld()
        {
            cam = Camera.main;
            if (cam == null) cam = new GameObject("Main Camera") { tag = "MainCamera" }.AddComponent<Camera>();
            cam.orthographic = false; // game scenes start with the 2D games' orthographic camera
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Background;
            cam.nearClipPlane = 1f;
            cam.farClipPlane = 120f;

            // equipped skins: table textures share the skin's key; cue keys drop their "_cue"
            tableSkin = SkinOf("Table") ?? "classic_green";
            cueSkin = (SkinOf("Cue") ?? "classic").Replace("_cue", "");
            fireTrail = cueSkin == "fire_trail";
            world = new GameObject("Table3D").transform;
            var sun = new GameObject("Lamp").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.intensity = 1.2f;
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = 0.6f;
            sun.transform.rotation = Quaternion.Euler(68f, 20f, 0f);
            sun.transform.SetParent(world, true);
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.5f, 0.5f, 0.56f);

            var models = ModelSet.Load("Pool");
            if (models == null)
            {
                Debug.LogError("Pool: no model set. Run Tapzy > Setup Project.");
                return;
            }
            models.Spotlight(world, Theme.Hex("1A3270"), Theme.Hex("060C22"), 52f, -1.2f); // a dark navy room, lit over the table
            // the month's felt is pale and takes the month's gem colour, darker so the balls stand out
            var feltTint = tableSkin == Looks.Month ? SkinColour("Table")?.Shade(0.72f) : null;
            var felt = models.Material(models.Texture("pool_felt_" + tableSkin), 0.05f, 0f, feltTint);
            models.Spawn("Table_Bed", felt, world);
            models.Spawn("Table_Cushions", felt, world);
            models.Spawn("Table_Rails", models.Material(models.Texture("pool_rail_" + tableSkin), 0.45f), world);
            models.Spawn("Table_Pockets", models.Material(null, 0.1f, 0f, Theme.Hex("141018")), world);
            // the table's wooden base sits right under the bed and would show through the holes from above
            var dark = models.Material(null, 0f, 0f, Theme.Hex("08060A"));
            for (var i = 0; i < PoolTable.Pockets.Length; i++)
            {
                var floor = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                floor.name = "Pocket_Floor";
                Destroy(floor.GetComponent<Collider>());
                floor.transform.SetParent(world, false);
                floor.transform.localPosition = World(PoolTable.Pockets[i], -0.315f);
                var width = PoolTable.PocketR(i) * 2f + 0.04f;
                floor.transform.localScale = new Vector3(width, 0.005f, width);
                floor.GetComponent<MeshRenderer>().sharedMaterial = dark;
            }

            foreach (var b in table.Balls)
            {
                var go = models.Spawn("Ball", models.Material(models.Texture("pool_ball_" + b.number), 0.85f), world, "Ball_" + b.number);
                go.transform.localRotation = Quaternion.Euler(Rand(0f, 360f), Rand(0f, 360f), Rand(0f, 360f));
                bodies[b] = go.transform;
            }
            cue = models.Spawn("Cue", models.Material(models.Texture("pool_cue_" + cueSkin), 0.75f), world).transform;
        }

        void BuildScreen()
        {
            // the aim lines, solid white with a dark edge: cue ball path, hit ball, cue ball after (edges first, so cores sit on top)
            for (var i = 0; i < 6; i++)
            {
                var line = Box(Vector2.zero, Vector2.one * 8f, Color.white, false);
                line.Show(false);
                lines.Add(line);
            }
            ghost = Ring(Vector2.zero, 30f, Color.white.Alpha(0.75f));
            ghost.Show(false);
            pocketGlow = Ring(Vector2.zero, 130f, Theme.Coin);
            pocketGlow.Show(false);
            placeHint = Ring(Vector2.zero, 76f, Theme.Good);
            placeHint.Show(false);

            // the controls down both sides, which dim together on the opponent's turn
            var side = Ui.Node(Field, "Controls", Vector2.zero, new Vector2(Ui.W, Ui.H));
            controls = side.gameObject.AddComponent<CanvasGroup>();

            // the power slider: pull the knob down, let go to shoot
            var mid = (SliderTop + SliderBottom) * 0.5f;
            var length = SliderTop.y - SliderBottom.y;
            Kit.Plate(side, Theme.Inset, mid, new Vector2(78f, length + 76f), 39f, null, 0f, false);
            for (var i = 1; i < 10; i++) // a mark at every tenth, hotter further down
                Kit.Shape(side, PowerColour(i / 10f).Alpha(0.55f), SliderTop + Vector2.down * (length * i / 10f), new Vector2(i == 5 ? 50f : 34f, 7f), 4f);
            sliderFill = Kit.Shape(side, Theme.Good, SliderTop, new Vector2(46f, 46f), 23f);
            sliderFill.rectTransform.pivot = new Vector2(0.5f, 1f);
            sliderKnob = Kit.Plate(side, Theme.Coin, SliderTop, new Vector2(88f, 66f), 24f);
            for (var i = -1; i <= 1; i++) Kit.Shape(sliderKnob.transform, Theme.Hex("9A6A00"), new Vector2(0f, 5f + i * 12f), new Vector2(40f, 5f), 3f);
            SideLabel(side, "POWER", SliderBottom + new Vector2(0f, -62f));

            // the fine-aim wheel: ridges roll with the finger
            var wheelMid = (WheelTop + WheelBottom) * 0.5f;
            Kit.Plate(side, Theme.Inset, wheelMid, new Vector2(78f, WheelTop.y - WheelBottom.y + 76f), 39f, null, 0f, false);
            for (var y = 0f; y < WheelTop.y - WheelBottom.y; y += WheelRidgeGap)
                wheelRidges.Add(Kit.Shape(side, Theme.TextDim, WheelTop, new Vector2(46f, 9f), 5f));
            SideLabel(side, "FINE", WheelBottom + new Vector2(0f, -62f));

            // the spin icon: a cue ball with a red dot where the cue will strike
            Kit.Dot(side, Theme.Outline, SpinAt, SpinSize + 8f);
            Kit.Dot(side, Theme.Hex("F7F3EA"), SpinAt, SpinSize);
            spinDot = Kit.Dot(side, Theme.Hex("D7261E"), SpinAt, 24f);
            SideLabel(side, "SPIN", SpinAt + new Vector2(0f, -66f));
            bigSpin = Ui.Node(Field, "Big spin", SpinAt + new Vector2(250f, 170f), Vector2.one * 260f);
            Kit.Dot(bigSpin, Theme.Outline, Vector2.zero, 260f);
            Kit.Dot(bigSpin, Theme.Hex("F7F3EA"), Vector2.zero, 244f);
            Kit.Shape(bigSpin, Theme.Outline.Alpha(0.12f), Vector2.zero, new Vector2(200f, 4f), 2f);
            Kit.Shape(bigSpin, Theme.Outline.Alpha(0.12f), Vector2.zero, new Vector2(4f, 200f), 2f);
            bigSpinDot = Kit.Dot(bigSpin, Theme.Hex("D7261E"), Vector2.zero, 58f);
            bigSpin.Show(false);

            BuildStatus(new Vector2(0f, StatusY), 56f, 37, 0.8f);

            // the rail under the table: potted balls roll in from the right and line up
            Box(new Vector2(0f, RailY), new Vector2(RailHalf * 2f + 40f, RailBall + 20f), Theme.Hex("3A1E14"));
            Box(new Vector2(0f, RailY), new Vector2(RailHalf * 2f + 16f, RailBall + 4f), Theme.Hex("140A06"));
        }

        /// <summary>Green, then yellow, then red as the shot gets harder.</summary>
        static Color PowerColour(float power) =>
            power < 0.5f ? Color.Lerp(Theme.Good, Theme.Coin, power * 2f) : Color.Lerp(Theme.Coin, Theme.Bad, power * 2f - 1f);

        static void SideLabel(Transform parent, string text, Vector2 at) =>
            Ui.FitLine(Kit.Strong(parent, text, 25, Theme.Text, at, new Vector2(80f, 34f), TextAnchor.MiddleCenter), 16);

        /// <summary>
        /// The players at the top. On short screens the pause button shares their row, so both cards are narrower and stand
        /// left of it; on tall ones they have the whole width, and what wins stands in the row above.
        /// </summary>
        void BuildCards()
        {
            var scale = Mathf.Min(Screen.width / Ui.W, Screen.height / Ui.H);
            var pauseBottom = Screen.height / scale * 0.5f + HudRoot.offsetMax.y - 170f;
            var clear = pauseBottom > CardsY + CardH * 0.5f + 12f;
            if (clear) GoalSign("Sink your group, then the 8", -220f, 600f);
            var width = clear ? 510f : 437f;
            for (var seat = 0; seat < 2; seat++)
            {
                var at = clear ? (seat == 0 ? -263f : 263f) : seat == 0 ? -307f : 146f;
                var card = cards[seat] = new VersusCard(Field, new Vector2(at, CardsY), new Vector2(width, CardH), seat == 1,
                    ShortName(seat), SideColours[seat], 94f);
                SeatFace(card.badge.Face, seat, Vector2.zero, 94f);
                CpuTag(card.badge.Face, seat, 94f);
                for (var k = 0; k < 7; k++) slots[seat, k] = Kit.Dot(card.node, Color.clear, card.Spot(k, 7), card.Gap(7) - 3f);
                // before the groups are dealt, and on the 8, words take the balls' place
                var from = card.Spot(0, 7);
                var to = card.Spot(6, 7);
                tallyText[seat] = Kit.Strong(card.node, "", 30, Theme.Coin, (from + to) * 0.5f, new Vector2(Mathf.Abs(from.x - to.x) + 40f, 44f),
                    seat == 0 ? TextAnchor.MiddleLeft : TextAnchor.MiddleRight);
            }
        }

        /// <summary>First aim, then the power slider.</summary>
        protected override bool Teach(out Lesson lesson)
        {
            lesson = default;
            if (phase != Phase.Aim || !LocalTurn) return false;
            var line = new Vector2(0f, TableFieldY + 40f);
            lesson = !aimed
                ? new Lesson { move = HandMove.Drag, from = new Vector2(230f, TableFieldY + 200f), to = new Vector2(-150f, TableFieldY + 260f), line = "Drag to aim", at = line }
                : new Lesson { move = HandMove.Drag, from = SliderTop, to = SliderTop + new Vector2(0f, -480f), line = "Pull down, then let go", at = line };
            return true;
        }

        /// <summary>Screenshot tool only (DevCapture): groups dealt, a few balls potted onto the rail, the group banner.</summary>
        void DevShowcase()
        {
            match.TurnSeconds = TurnSeconds;
            match.Timer.Start(TurnSeconds);
            table.GroupOf[0] = PoolTable.Stripes;
            table.GroupOf[1] = PoolTable.Solids;
            foreach (var n in new[] { 9, 3, 12, 6 })
            {
                var b = table.Balls.Find(x => x.number == n);
                if (b == null || !b.active) continue;
                b.active = false;
                AddToRail(b);
            }
            ShowTally();
            Banner("You are Stripes!", BannerKind.Info, null, TableFieldY + 320f, 2f, false);
        }

        /// <summary>A potted ball rolls into the rail under the table.</summary>
        void AddToRail(Ball b)
        {
            if (b.number == 0) return; // the cue ball comes back to the table
            var x = -RailHalf + RailBall * 0.5f + railBalls.Count * (RailBall + 2f);
            var img = Disc(new Vector2(RailHalf + 40f, RailY), RailBall, BallColour(b.number));
            DressBall(img, b.number);
            railBalls.Add((img, Mathf.Min(x, RailHalf - RailBall * 0.5f)));
        }

        /// <summary>Each player's seven places: their group's balls, potted ones greyed; the 8 when on it; empty while the table is open.</summary>
        void ShowTally()
        {
            for (var seat = 0; seat < 2; seat++)
            {
                var g = table.GroupOf[seat];
                var eight = table.OnEight(seat);
                tallyText[seat].text = g < 0 ? "Open table" : eight ? "On the 8!" : "";
                // the words "On the 8!" stand beside the black ball
                var at = (cards[seat].Spot(0, 7) + cards[seat].Spot(6, 7)) * 0.5f;
                tallyText[seat].SetPos(at + new Vector2(eight ? (seat == 0 ? 1f : -1f) * (cards[seat].Gap(7) + 8f) : 0f, 0f));
                for (var k = 0; k < 7; k++)
                {
                    var slot = slots[seat, k];
                    Ui.Clear(slot.transform);
                    slot.Show(g >= 0 && (!eight || k == 0));
                    if (g < 0) continue;
                    var number = eight ? 8 : g == PoolTable.Solids ? k + 1 : k + 9;
                    var ball = table.Balls.Find(b => b.number == number);
                    var down = !eight && (ball == null || !ball.active);
                    if (!down) DressBall(slot, number);
                    else
                    {
                        slot.sprite = Kit.Circle;
                        slot.color = Theme.Inset;
                    }
                }
            }
        }

        /// <summary>Solids in their colour, stripes white with a band of it, and the white spot.</summary>
        static void DressBall(Image ball, int number)
        {
            var size = ball.GetSize().x;
            ball.sprite = Tapzy.UI.Shapes.Ball;
            ball.color = number > 8 ? Color.white : BallColour(number);
            if (number > 8) Kit.Shape(ball.transform, BallColour(number), Vector2.zero, new Vector2(size * 0.95f, size * 0.56f), size * 0.12f);
            Kit.Dot(ball.transform, Color.white, Vector2.zero, size * 0.36f);
        }

        Image Ring(Vector2 pos, float size, Color colour)
        {
            var img = Disc(pos, size, colour);
            img.sprite = Kit.RingSprite;
            return img;
        }

        // ---------- turns ----------

        void OnTurnStarted(Turn<Shot> t)
        {
            turn = t.Seat;
            phase = Phase.Aim;
            drag = Drag.None;
            power = 0f;
            spin = Vector2.zero;
            botPlan = null;
            botHand = null;
            userCalled = false;
            calledPocket = -1;
            aim = DefaultAim();
            turnsTaken++;

            var player = match.CurrentPlayer;
            string text;
            if (player.Kind == SeatKind.Local)
            {
                text = Mode.play == GameMode.PassAndPlay ? names[turn] + " to shoot" : t.Again ? "Shoot again!" : "Your shot";
                if (match.NeedsHandOff) PassTo(names[turn], TableFieldY);
                else if (!t.Again && turnsTaken > 1)
                {
                    Toast(Mode.play == GameMode.PassAndPlay ? names[turn] + "'s turn" : "It's your turn", -590f, 1.4f);
                    Haptics.Light();
                }
            }
            else
            {
                text = ShortName(turn) + " is aiming";
                if (player is BotPlayer<Shot> bp)
                {
                    botPlan = Plan(turn, bp.Bot);
                    if (table.BallInHand) table.CueBall.pos = botPlan.Value.cue;
                    calledPocket = botPlan.Value.pocket;
                    // its hand plays the shot out like a person: looks, glances at another ball, swings past
                    // the line and back, draws the cue (sometimes twice), then a breath before the strike
                    var v = botPlan.Value.vel;
                    botHand = new BotHand(bp.Bot.Level, Mathf.Atan2(aim.y, aim.x) * Mathf.Rad2Deg, Mathf.Atan2(v.y, v.x) * Mathf.Rad2Deg,
                        Mathf.InverseLerp(PoolTable.MinShot, PoolTable.MaxShot, v.magnitude), glanceLimit: 40f);
                    botTime = 0f;
                    var hand = botHand;
                    bp.ThinkTime = _ => hand.Duration;
                }
            }
            if (table.Breaking) text = player.Kind == SeatKind.Local ? "Break! Place the cue ball, then shoot" : text;
            else if (table.BallInHand && player.Kind == SeatKind.Local) text = "Ball in hand: drag the cue ball";
            else if (table.OnEight(turn) && player.Kind == SeatKind.Local) text = "On the 8: tap a pocket to call it";
            Status(text);
            ShowTally();
        }

        Vector2 DefaultAim()
        {
            if (table.Breaking) return Vector2.right;
            Ball nearest = null;
            foreach (var b in table.Balls)
                if (table.Legal(turn, b) && (nearest == null || (b.pos - table.CueBall.pos).sqrMagnitude < (nearest.pos - table.CueBall.pos).sqrMagnitude))
                    nearest = b;
            return nearest != null ? (nearest.pos - table.CueBall.pos).normalized : Vector2.right;
        }

        Shot BotShot(Bot bot)
        {
            var plan = botPlan ?? Plan(turn, bot);
            botPlan = null;
            return plan;
        }

        // pool is less forgiving than carrom, so the preset's aim spread is scaled down
        Shot Plan(int seat, Bot bot) =>
            table.PlanShot(seat, bot.Preset.AimNoiseDegrees * 0.58f * (bot.Blunders(Rng) ? 2.5f : 1f), Rng);

        void OnTimedOut(int seat)
        {
            if (Mode.play == GameMode.Bot && seat == 0 && match.MissedTurns(0) >= IdleLimit)
            {
                GameOver(1, "Timed out");
                return;
            }
            if (match.CurrentPlayer.Kind != SeatKind.Local) return;
            match.CurrentTurn.Submit(table.PlanShot(seat, 2f, Rng));
        }

        /// <summary>Online: plays the shot out on a copy of the table and attaches where every ball stopped (GDD).</summary>
        Shot PlayAhead(int seat, Shot shot)
        {
            var ahead = table.Clone();
            ahead.Shoot(shot);
            ahead.Settle();
            shot.final = ahead.Snapshot();
            return shot;
        }

        void OnMove(int seat, Shot shot)
        {
            if (phase == Phase.Over) return;
            pending = shot;
            if (shot.pocket >= 0) calledPocket = shot.pocket;
            if (table.BallInHand && table.CanPlace(shot.cue)) table.CueBall.pos = shot.cue;
            aim = shot.vel.normalized;
            shownPower = Mathf.Max(shownPower, Mathf.InverseLerp(PoolTable.MinShot, PoolTable.MaxShot, shot.vel.magnitude));
            phase = Phase.Strike;
            strikeLeft = 0.09f;
            HideGuide();
            Status("");
        }

        void Strike()
        {
            onEightAtShot = table.OnEight(turn);
            table.Shoot(pending);
            phase = Phase.Moving;
            Sfx.Play(Cue.Clack, Mathf.Lerp(0.4f, 1f, shownPower), 1.15f + 0.15f * shownPower); // cue tip on the ball
            if (match.CurrentPlayer.Kind == SeatKind.Local)
            {
                if (shownPower > 0.75f) Haptics.Strong(); // a big break is felt
                else Haptics.Medium();
            }
            shownPower = 0f;
        }

        // ---------- per frame ----------

        protected override void OnTick(float dt)
        {
            timer -= dt;
            online?.Tick();
            match.Tick(dt);
            switch (phase)
            {
                case Phase.Aim:
                    if (LocalTurn) TickInput();
                    else if (botPlan.HasValue && match.WaitingForMove)
                    {
                        // the bot lines up: its hand turns the cue, settles, and draws back
                        if (botHand != null)
                        {
                            botTime += dt;
                            var (angle, pull, _) = botHand.Sample(botTime);
                            aim = new Vector2(Mathf.Cos(angle * Mathf.Deg2Rad), Mathf.Sin(angle * Mathf.Deg2Rad));
                            power = pull;
                        }
                        else
                        {
                            aim = Vector3.Slerp(aim, botPlan.Value.vel.normalized, 1f - Mathf.Exp(-6f * dt));
                            power = Mathf.MoveTowards(power, Mathf.InverseLerp(PoolTable.MinShot, PoolTable.MaxShot, botPlan.Value.vel.magnitude), dt);
                        }
                        ShowGuide(false);
                    }
                    break;

                case Phase.Strike:
                    strikeLeft -= dt;
                    if (strikeLeft <= 0f) Strike();
                    break;

                case Phase.Moving:
                    var e = table.Eight;
                    var tense = onEightAtShot && calledPocket >= 0 && e.active && e.vel.magnitude > 0.5f &&
                                (e.pos - PoolTable.Pockets[calledPocket]).magnitude < 2.5f;
                    if (tense && slowLeft <= 0f) slowLeft = 0.6f; // the 8 rolls up to the called pocket in slow motion
                    var scale = slowLeft > 0f ? 0.3f : 1f;
                    slowLeft -= dt;
                    table.Advance(dt * scale);
                    rollTime = dt * scale;
                    FireTrail(dt);
                    if (!table.Moving) EndShot();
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

        void TickInput()
        {
            var board = BoardPoint(PointerScreen);
            var cueBall = table.CueBall;
            if (PointerDown)
            {
                if (Mathf.Abs(PointerPos.x - SliderTop.x) < 70f && PointerPos.y < SliderTop.y + 50f && PointerPos.y > SliderBottom.y - 50f)
                {
                    drag = Drag.Power;
                    pressY = PointerPos.y;
                }
                else if (Mathf.Abs(PointerPos.x - WheelTop.x) < 70f && PointerPos.y < WheelTop.y + 50f && PointerPos.y > WheelBottom.y - 30f)
                {
                    drag = Drag.Fine;
                    lastY = PointerPos.y;
                }
                else if ((PointerPos - SpinAt).magnitude < SpinSize * 0.9f) drag = Drag.Spin;
                else if (table.BallInHand && (board - cueBall.pos).magnitude < PoolTable.R * 3.5f) drag = Drag.Place;
                else if (table.OnEight(turn) && NearPocket(board, out var k))
                {
                    calledPocket = k;
                    userCalled = true;
                    Sfx.Click();
                    Haptics.Light();
                    drag = Drag.None;
                }
                else
                {
                    drag = Drag.Aim;
                    aimed = true;
                    lastBoard = board;
                }
            }

            if (PointerHeld)
            {
                switch (drag)
                {
                    case Drag.Aim:
                        // turn the cue by however far the finger went round the cue ball since last frame
                        var from = lastBoard - cueBall.pos;
                        var to = board - cueBall.pos;
                        if (from.magnitude > AimDeadZone && to.magnitude > AimDeadZone)
                            TurnAim(Vector2.SignedAngle(from, to));
                        lastBoard = board;
                        break;
                    case Drag.Fine:
                        var roll = PointerPos.y - lastY;
                        TurnAim(roll * WheelDegreesPerUnit, true);
                        wheelRoll += roll;
                        lastY = PointerPos.y;
                        break;
                    case Drag.Place:
                        var p = new Vector2(Mathf.Clamp(board.x, -PoolTable.HalfL + PoolTable.R, table.Breaking ? PoolTable.HeadX : PoolTable.HalfL - PoolTable.R),
                            Mathf.Clamp(board.y, -PoolTable.HalfW + PoolTable.R, PoolTable.HalfW - PoolTable.R));
                        if (table.CanPlace(p)) cueBall.pos = p;
                        break;
                    case Drag.Power:
                        var before = power;
                        power = Mathf.Clamp01((pressY - PointerPos.y) / 700f);
                        if (Mathf.FloorToInt(power * 10f) > Mathf.FloorToInt(before * 10f)) Sfx.Rise(Mathf.FloorToInt(power * 10f), 300f, 0.035f, 0.12f);
                        break;
                    case Drag.Spin:
                        spin = Vector2.ClampMagnitude((PointerPos - SpinAt) / SpinReach, 1f);
                        break;
                }
            }

            if (PointerUp && drag == Drag.Power)
            {
                if (power > 0.03f)
                {
                    if (table.BallInHand && !table.CanPlace(cueBall.pos))
                    {
                        Pop("Move the cue ball", WorldToField(cam, World(cueBall.pos)) + new Vector2(0f, 80f), Theme.Bad, 50);
                        Sfx.Play(Cue.Error, 0.6f);
                    }
                    else
                    {
                        var speed = Mathf.Lerp(PoolTable.MinShot, PoolTable.MaxShot, Mathf.Pow(power, 1.4f));
                        Learned();
                        ((LocalPlayer<Shot>)match.CurrentPlayer).Submit(new Shot
                        {
                            cue = cueBall.pos, vel = aim * speed, spin = new Vector2(spin.x, spin.y), pocket = calledPocket
                        });
                    }
                }
                power = 0f;
            }
            if (PointerUp) drag = Drag.None;
            if (phase == Phase.Aim) ShowGuide(Mode.play != GameMode.Online);
        }

        void TurnAim(float degrees, bool ratchet = false)
        {
            if (Mathf.Abs(degrees) < 1e-4f) return;
            var before = Mathf.Atan2(aim.y, aim.x) * Mathf.Rad2Deg;
            aim = ((Vector2)(Quaternion.Euler(0f, 0f, degrees) * aim)).normalized;
            // on the fine wheel, a soft tick every half degree, like a ratchet, so small turns can be felt
            if (ratchet && Mathf.FloorToInt(before * 2f) != Mathf.FloorToInt((before + degrees) * 2f))
            {
                Haptics.Light();
                Sfx.Click();
            }
        }

        bool NearPocket(Vector2 board, out int pocket)
        {
            pocket = PoolTable.NearestPocket(board);
            return (PoolTable.Pockets[pocket] - board).magnitude < 1.4f;
        }

        // ---------- shot events ----------

        void OnDropped(Ball b, int pocket)
        {
            sinking[b] = 0f;
            var at = World(PoolTable.Pockets[pocket]);
            // a deep rattle in the pocket, and the rim flashes
            Sfx.Play(Cue.Clack, 0.6f, 0.7f); // it knocks the jaw...
            Sfx.Play(Cue.Thunk, 0.8f, 0.8f); // ...and drops
            Haptics.Medium();
            AddToRail(b);
            var rim = Ring(WorldToField(cam, at), 130f, b == table.CueBall ? Theme.Bad : Theme.Coin);
            fades.Add((rim, 0f, 0.4f));
            if (b == table.CueBall) Flash(Theme.Bad, 0.3f);
        }

        void EndShot()
        {
            if (pending.final != null) table.Restore(pending.final); // online: exactly where the shooter's phone saw it stop
            var o = table.Resolve(turn, calledPocket);
            var mine = turn == MySeat;
            var centre = new Vector2(0f, TableFieldY + 120f);
            var points = 0;
            if (o.cleanBreak)
            {
                Banner("Clean break!", BannerKind.Gold, null, centre.y + 110f, 1.0f);
                points += 50;
            }
            if (o.respotEight) Say("The 8 is spotted again", centre - new Vector2(0f, 120f), Theme.TextDim, 54);
            if (o.combo >= 2 && !o.cleanBreak)
            {
                Banner("COMBO x" + o.combo + "!", BannerKind.Combo, null, centre.y, 0.9f);
                points += 20 * (o.combo - 1);
            }
            if (o.bank && !o.foul)
            {
                Say("Bank shot!", centre - new Vector2(0f, 90f), Theme.Diamond, 80);
                points += 30;
            }
            if (o.groupsAssigned)
            {
                var g = table.GroupOf[turn] == PoolTable.Solids ? "Solids" : "Stripes";
                var who = Mode.play == GameMode.PassAndPlay || !mine ? names[turn] + " is " : "You are ";
                Banner(who + g + "!", BannerKind.Info, null, centre.y + 200f, 1.1f);
            }
            if (o.foul && o.winner < 0)
            {
                // say who did what: "Nova potted the cue ball", then ball in hand for the other player
                var who = mine && Mode.play != GameMode.PassAndPlay ? "You" : names[turn];
                var what = o.scratch ? who + " potted the cue ball"
                    : o.foulReason == "Missed everything" ? who + " missed everything"
                    : o.foulReason == "Wrong ball first" ? who + " hit the wrong ball first"
                    : "Foul: " + o.foulReason;
                Banner(what, BannerKind.Foul, "Ball in hand", centre.y - 40f, 1.4f);
                if (mine) Score -= 20;
            }
            if (mine && !o.foul) Score += points + o.own * 40;
            ShowTally();

            phase = Phase.Pause;
            timer = 0.7f;
            afterPause = () =>
            {
                if (o.winner >= 0) GameOver(o.winner, o.winner == turn ? WinText(o.winner) : names[turn] + (o.eight ? " sank the 8 too soon" : " lost on the 8"));
                else if (turnsTaken >= MaxTurns) GameOver(FewerLeft(), "Out of shots");
                else if (o.extraTurn) match.Again();
                else match.Next();
            };
        }

        int FewerLeft()
        {
            int Left(int seat) => table.GroupOf[seat] < 0 ? 7 : table.Remaining(table.GroupOf[seat]);
            int a = Left(0), b = Left(1);
            return a < b ? 0 : b < a ? 1 : -1;
        }

        string WinText(int seat) =>
            Mode.play == GameMode.PassAndPlay ? names[seat] + " wins!" : seat == MySeat ? "YOU WIN!" : names[seat] + " wins";

        void GameOver(int winner, string message)
        {
            if (phase == Phase.Over) return;
            phase = Phase.Over;
            match.Stop();
            timer = 2.8f;
            won = winner == MySeat;
            Status("");
            HideGuide();
            var line = winner >= 0 && message.Contains("8") ? WinText(winner) : message;
            var celebrate = won || (Mode.play == GameMode.PassAndPlay && winner >= 0);
            Banner(line, celebrate ? BannerKind.Win : BannerKind.Lose, line != message ? message : null, TableFieldY + 60f, 2.3f);
            if (won)
            {
                Score += 300;
                Toast("Award earned: 8-Ball Win", -590f, 2.4f);
            }
        }

        /// <summary>The Fire Trail cue (epic skin): embers stream off the cue ball while it runs.</summary>
        void FireTrail(float dt)
        {
            var b = table.CueBall;
            if (!fireTrail || !b.active || b.vel.magnitude < 3f) return;
            trailTimer -= dt;
            if (trailTimer > 0f) return;
            trailTimer = 0.03f;
            var at = WorldToField(cam, World(b.pos, PoolTable.BallH));
            Burst(at, Random.value < 0.5f ? Theme.Flame : Theme.Coin, 2, 90f, 16f, 0.35f);
        }

        void Sound(ref float last, float pitch, float speed, float length)
        {
            if (speed < 0.6f || Elapsed - last < 0.035f) return;
            last = Elapsed;
            var k = Mathf.Clamp01(speed / 20f);
            // ball on ball is a bright clack; a cushion is a soft thump
            if (pitch > 500f) Sfx.Play(Cue.Clack, Mathf.Lerp(0.2f, 1f, k), 1.25f + 0.2f * k);
            else Sfx.Play(Cue.Thunk, Mathf.Lerp(0.12f, 0.5f, k), 1.5f + 0.2f * k);
        }

        // ---------- drawing ----------

        static Vector3 World(Vector2 p, float h = 0f) => new Vector3(p.x, h, p.y);

        Vector2 BoardPoint(Vector2 screen)
        {
            var ray = cam.ScreenPointToRay(screen);
            if (Mathf.Abs(ray.direction.y) < 1e-4f) return Vector2.zero;
            var t = (PoolTable.BallH - ray.origin.y) / ray.direction.y;
            var p = ray.origin + ray.direction * t;
            return new Vector2(p.x, p.z);
        }

        void ShowGuide(bool show)
        {
            foreach (var l in lines) l.Show(false);
            var (cuePath, ballPath) = Guide;
            var trace = table.TraceShot(table.CueBall.pos, aim, cuePath);
            if (show)
            {
                AimLine(0, trace.start + aim * PoolTable.R, trace.hit != null ? trace.end - aim * PoolTable.R : trace.end, Color.white);
                if (trace.hit != null)
                {
                    ghost.Show(true);
                    var c = WorldToField(cam, World(trace.end, PoolTable.BallH));
                    ghost.SetPos(c);
                    ghost.SetSize(Vector2.one * (WorldToField(cam, World(trace.end + Vector2.up * PoolTable.R, PoolTable.BallH)) - c).magnitude * 2f);
                    var legal = table.Legal(turn, trace.hit) || table.Breaking;
                    ghost.color = (legal ? Color.white : Theme.Bad).Alpha(0.8f);
                    AimLine(1, trace.hit.pos, trace.hit.pos + trace.hitDir * ballPath, legal ? Color.white : Theme.Bad);
                    if (trace.cueAfter != Vector2.zero && ballPath >= 1f)
                        AimLine(2, trace.end + trace.cueAfter * PoolTable.R, trace.end + trace.cueAfter * 1.4f, Color.white.Alpha(0.6f));
                    // on the 8, the pocket it is heading for is called until the player taps one
                    if (trace.hit == table.Eight && table.OnEight(turn) && !userCalled)
                        calledPocket = BestPocket(trace.hit.pos, trace.hitDir);
                }
                else ghost.Show(false);
            }
            else ghost.Show(false);
        }

        static int BestPocket(Vector2 from, Vector2 dir)
        {
            var best = 0;
            var bestDot = -2f;
            for (var k = 0; k < PoolTable.Pockets.Length; k++)
            {
                var d = Vector2.Dot((PoolTable.PocketAims[k] - from).normalized, dir);
                if (d > bestDot)
                {
                    bestDot = d;
                    best = k;
                }
            }
            return best;
        }

        /// <summary>One solid aim line (0 to 2) between two points of the table.</summary>
        void AimLine(int k, Vector2 a, Vector2 b, Color colour)
        {
            if (Vector2.Dot(b - a, k == 0 ? aim : b - a) <= 1e-4f) return; // the balls touch: nothing to draw
            var from = WorldToField(cam, World(a, PoolTable.BallH));
            var to = WorldToField(cam, World(b, PoolTable.BallH));
            var d = to - from;
            var turnTo = Quaternion.Euler(0f, 0f, Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg);
            for (var i = 0; i < 2; i++)
            {
                var line = lines[i * 3 + k];
                line.Show(true);
                line.color = i == 0 ? Color.black.Alpha(0.55f * colour.a) : colour;
                line.SetPos((from + to) * 0.5f);
                line.SetSize(d.magnitude + (i == 0 ? 4f : 0f), i == 0 ? 10f : 5f);
                line.rectTransform.localRotation = turnTo;
            }
        }

        void HideGuide()
        {
            foreach (var l in lines) l.Show(false);
            ghost.Show(false);
        }

        /// <summary>Framed every frame, in every state, so the table is right behind the start screen too.</summary>
        void LateUpdate() => FrameCamera();

        void Draw(float dt)
        {

            foreach (var pair in bodies)
            {
                var b = pair.Key;
                var body = pair.Value;
                if (b.active) sinking.Remove(b);
                if (sinking.TryGetValue(b, out var age))
                {
                    age += dt;
                    sinking[b] = age;
                    var k = Mathf.Clamp01(age / 0.3f);
                    body.gameObject.SetActive(k < 1f);
                    body.localPosition = World(Vector2.Lerp(b.dropFrom, b.pos, k * 2f), Mathf.Lerp(PoolTable.BallH, -0.7f, k * k)); // rolls over the edge, then falls
                    continue;
                }
                body.gameObject.SetActive(b.active);
                if (!b.active) continue;
                // turn with the ball's own roll, not its travel: it skids off the cue, and draw spins it backwards
                var v = World(b.roll);
                if (v.sqrMagnitude > 1e-6f)
                {
                    var axis = Vector3.Cross(Vector3.up, v).normalized;
                    body.localRotation = Quaternion.AngleAxis(v.magnitude * rollTime / PoolTable.R * Mathf.Rad2Deg, axis) * body.localRotation;
                }
                body.localPosition = World(b.pos, PoolTable.BallH);
            }

            // the cue: behind the cue ball along the aim, drawn back with the power, thrust forward on the strike
            var showCue = (phase == Phase.Aim || phase == Phase.Strike) && table.CueBall.active;
            if (cue != null)
            {
                cue.gameObject.SetActive(showCue);
                if (showCue)
                {
                    shownAim = aim;
                    if (phase == Phase.Aim) shownPower = power;
                    var pull = phase == Phase.Strike ? Mathf.Lerp(-0.1f, shownPower * 3f, strikeLeft / 0.09f) : shownPower * 3f;
                    var dir = World(shownAim).normalized;
                    var tip = World(table.CueBall.pos, PoolTable.BallH) - dir * (PoolTable.R + 0.15f + pull);
                    cue.localPosition = tip;
                    cue.localRotation = Quaternion.LookRotation(dir + Vector3.down * 0.1f, Vector3.up);
                }
            }

            // the power slider follows the pull
            var shown = phase == Phase.Aim ? power : 0f;
            var length = SliderTop.y - SliderBottom.y;
            sliderFill.Show(shown > 0.04f); // until then the knob covers it
            sliderFill.SetSize(46f, Mathf.Max(46f, length * shown));
            sliderFill.color = PowerColour(shown);
            sliderKnob.SetPos(SliderTop.x, SliderTop.y - length * shown);
            spinDot.SetPos(SpinAt + spin * (SpinSize * 0.38f));
            bigSpin.Show(drag == Drag.Spin);
            bigSpinDot.SetPos(spin * 244f * 0.38f);

            // the fine-aim wheel's ridges roll round, fading at the ends like a drum
            var wheelLength = WheelTop.y - WheelBottom.y;
            var span = wheelRidges.Count * WheelRidgeGap;
            for (var i = 0; i < wheelRidges.Count; i++)
            {
                var y = Mathf.Repeat(i * WheelRidgeGap + wheelRoll, span);
                var edge = Mathf.Clamp01(Mathf.Min(y, wheelLength - y) / 120f);
                wheelRidges[i].gameObject.SetActive(y <= wheelLength);
                wheelRidges[i].SetPos(WheelTop.x, WheelTop.y - y);
                wheelRidges[i].color = (drag == Drag.Fine ? Theme.Coin : Theme.TextDim).Alpha(0.25f + 0.75f * edge);
            }

            // ball in hand: a pulsing ring round the cue ball
            var placing = Playing && phase == Phase.Aim && LocalTurn && table.BallInHand;
            placeHint.Show(placing);
            if (placing)
            {
                var c = WorldToField(cam, World(table.CueBall.pos, PoolTable.BallH));
                placeHint.SetPos(c);
                placeHint.SetScale(1f + 0.15f * Mathf.Sin(Elapsed * 6f));
                placeHint.color = table.CanPlace(table.CueBall.pos) ? Theme.Good : Theme.Bad;
            }

            // the called pocket glows while the 8 is in play
            glow += dt;
            var calling = calledPocket >= 0 && (phase == Phase.Aim && table.OnEight(turn) || phase == Phase.Moving && onEightAtShot);
            pocketGlow.Show(calling);
            if (calling)
            {
                pocketGlow.SetPos(WorldToField(cam, World(PoolTable.Pockets[calledPocket])));
                pocketGlow.SetScale(1f + 0.2f * Mathf.Sin(glow * 7f));
            }

            for (var seat = 0; seat < 2; seat++)
            {
                var active = seat == turn && phase != Phase.Over;
                var waiting = active && match.WaitingForMove;
                cards[seat].Tick(active, waiting ? match.Timer.Fraction : 1f, waiting && match.Timer.Warning, dt, Elapsed);
            }

            // the power slider, fine wheel and spin ball are bright on your turn and dimmed on the opponent's
            var lit = phase == Phase.Aim && LocalTurn ? 1f : 0.35f;
            controls.alpha = Mathf.MoveTowards(controls.alpha, lit, dt * 3f);

            // potted balls roll along the rail to their place
            for (var i = 0; i < railBalls.Count; i++)
            {
                var (img, x) = railBalls[i];
                if (img == null) continue;
                var pos = img.GetPos();
                var nx = Mathf.MoveTowards(pos.x, x, dt * 900f);
                img.SetPos(nx, RailY);
                img.SetRot(img.transform.localEulerAngles.z + (pos.x - nx) / (RailBall * 0.5f) * Mathf.Rad2Deg);
            }

            for (var i = fades.Count - 1; i >= 0; i--)
            {
                var (img, age, life) = fades[i];
                age += dt;
                if (age >= life || img == null)
                {
                    if (img != null) Destroy(img.gameObject);
                    fades.RemoveAt(i);
                    continue;
                }
                var k = age / life;
                if (img.name == "Trophy")
                {
                    var pop = age < 0.25f ? Mathf.Lerp(0.2f, 1.25f, age / 0.25f) : Mathf.Lerp(1.25f, 1f, Mathf.Clamp01((age - 0.25f) / 0.2f));
                    img.transform.localScale = Vector3.one * pop;
                }
                else
                {
                    img.SetScale(1f + 0.8f * k);
                    img.color = img.color.Alpha(1f - k);
                }
                fades[i] = (img, age, life);
            }
        }

        /// <summary>Fits the table (long side up the screen) into its slot of the field on any screen shape.</summary>
        void FrameCamera()
        {
            if (cam == null) return;
            var left = FieldToScreen(new Vector2(-TableFieldWidth * 0.5f, TableFieldY));
            var right = FieldToScreen(new Vector2(TableFieldWidth * 0.5f, TableFieldY));
            var top = FieldToScreen(new Vector2(0f, TableFieldY + TableFieldHeight * 0.5f));
            var bottom = FieldToScreen(new Vector2(0f, TableFieldY - TableFieldHeight * 0.5f));
            var wantY = FieldToScreen(new Vector2(0f, TableFieldY)).y / Mathf.Max(1f, Screen.height);
            var fracW = Mathf.Clamp((right.x - left.x) / Mathf.Max(1f, Screen.width), 0.2f, 1f);
            var fracH = Mathf.Clamp((top.y - bottom.y) / Mathf.Max(1f, Screen.height), 0.2f, 1f);
            var el = CameraElevation * Mathf.Deg2Rad;
            var tanFromWidth = OutW * 0.5f / (CameraDistance * fracW) / Mathf.Max(0.1f, cam.aspect);
            var tanFromHeight = OutL * Mathf.Sin(el) * 0.5f / (CameraDistance * fracH);
            cam.fieldOfView = 2f * Mathf.Atan(Mathf.Max(tanFromWidth, tanFromHeight)) * Mathf.Rad2Deg;

            var turnRot = Quaternion.Euler(0f, 90f, 0f); // the long side (x) runs up the screen, head end at the bottom
            var back = turnRot * new Vector3(0f, Mathf.Sin(el), -Mathf.Cos(el)) * CameraDistance;
            var ahead = turnRot * Vector3.forward;
            var offset = 0f;
            for (var i = 0; i < 8; i++)
            {
                var target = ahead * offset;
                cam.transform.position = target + back;
                cam.transform.rotation = Quaternion.LookRotation(target - cam.transform.position, ahead);
                var vy = cam.WorldToViewportPoint(Vector3.zero).y;
                offset += (vy - wantY) * CameraDistance * 0.8f;
            }
        }
    }
}
