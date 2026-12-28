using System.Collections.Generic;
using Tapzy.Contract;
using Tapzy.GameKit;
using Tapzy.GameKit.Match;
using Tapzy.UI;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;
using Piece = Tapzy.Games.Carrom.CarromTable.Piece;

namespace Tapzy.Games.Carrom
{
    /// <summary>
    /// Tapzy Carrom in 3D (GDD v2). The board and pieces are the Blender models, seen by a fixed camera
    /// looking straight down; the physics stays flat (<see cref="CarromTable"/>), so shots
    /// are predictable and replay the same everywhere.
    ///
    /// Controls: drag along your baseline to place the striker; press anywhere else (or on the striker),
    /// pull back and let go to shoot. The dotted line shows the striker's path and its first bounce
    /// (on Easy also where the coin it hits will go); the ring round the striker shows the power.
    ///
    /// Modes: vs a bot (Easy / Medium / Hard: aim noise, and Hard banks off the walls), two players
    /// on one phone (the view turns to whoever shoots), online seats (v1.1). Quick rules: first to
    /// pocket all nine, or the most points when the 5-minute clock runs out (see CarromTable).
    ///
    /// Score (the phone's first player): 30 per own coin, 80 for a covered queen, 300 for winning,
    /// minus 20 per foul.
    ///
    /// Look pass (Dec 2026, after the reference videos): the camera looks straight down on a deep-blue
    /// spotlight, both players sit at the top (green glow and timer ring on whoever shoots, their tally,
    /// queen badge), a striker slider at the bottom lights up on your turn, the power arrow turns
    /// yellow to orange to red, and the big moments are banners: COMBO SHOT!, Foul, Queen covered!, YOU WIN.
    /// </summary>
    [MiniGame("carrom", "Tapzy Carrom", Kind = "Board", Colour = "FF8F2B", Order = 5, DiamondLimit = 5, PassAndPlay = true, Online = true,
        MaxScorePerSecond = 3f, ScoreBase = 700f, MinDuration = 20f, MissionScore = 200)]
    public class CarromGame : MiniGameBase
    {
        const float TurnSeconds = 20f;
        const int IdleLimit = 3;            // turns the player may sleep through against a bot before forfeiting
        const float MatchSeconds = 300f;    // Quick mode: the most points when the clock runs out
        const float BoardFieldY = 30f;      // where the board's centre sits on the 1080 x 1920 field
        const float BoardFieldWidth = 1056f;
        const float CameraElevation = 89.5f; // degrees above the board: straight down, so the board reads flat
        const float PlayersY = 705f;        // the two player panels above the board
        const float SliderY = -640f;        // the striker slider under the board
        const float SliderHalf = 360f;
        const float CameraDistance = 30f; // far back with a narrow lens, so the board barely shows perspective
        const float SlideBand = 0.5f;       // presses this close to your baseline slide the striker

        /// <summary>The board skin: a texture set from Tools/Blender/carrom.py ("red_lacquer"...).</summary>
        string boardSkin = "classic_wood";
        Color strikerTint = Color.white;

        enum Phase { Aim, Moving, Pause, Over }

        CarromTable table;
        TurnManager<Shot> match;
        OnlineLink<Shot> online;
        float[] pendingFinal;
        Phase phase;
        int turn;
        int decided = -1; // a shot already won the match; the banner waits out the short pause
        float timer, slowLeft, camShake, yaw, yawTarget, powderTimer, lastTickX, lastClick = -1f;
        int potsThisShot, powerStep;
        bool won, sliding, aiming, placed;
        Vector2 pressBoard;
        Shot? botPlan;
        BotHand botHand;
        float botTime;
        System.Action afterPause;
        readonly string[] names = new string[2];

        // 3D
        Camera cam;
        Transform world;
        readonly Dictionary<Piece, Transform> bodies = new Dictionary<Piece, Transform>();
        readonly Dictionary<Piece, float> yawOf = new Dictionary<Piece, float>();
        readonly Dictionary<Piece, float> sinking = new Dictionary<Piece, float>();
        Material strikerMat;
        float strikerShownX;

        // screen
        readonly List<Image> aimDots = new List<Image>();
        Image ghost, powerBack, powerRing, powerArrow, powerTip;
        readonly Image[] queenBadge = new Image[2];
        readonly PlayerBadge[] badges = new PlayerBadge[2];
        readonly Text[] nameText = new Text[2], tallyText = new Text[2];
        Text status;
        // the striker slider
        Image sliderBar, sliderThumb;
        bool sliderDrag;
        float queenPunch;
        float devPower; // screenshot tool only: hold an aim on screen

        struct Fx
        {
            public Image image;
            public Vector3 world;      // follows this point of the board (the camera may turn)
            public float age, life, grow;
            public bool crown;
        }
        readonly List<Fx> fx = new List<Fx>();

        protected override string Hint => "Pull back to shoot. Pocket all 9!";
        protected override bool World3D => true;
        // online there is no shared clock between phones, so the match runs to nine coins
        protected override float TimeLimit => OnlinePlay ? 0f : MatchSeconds;
        protected override Color Background => Theme.Hex("0A1640");

        static Color SeatColour(int seat) => seat == 0 ? Theme.Hex("F2E6C9") : Theme.Hex("2E2A28");

        bool LocalTurn => match != null && match.WaitingForMove && match.CurrentPlayer.Kind == SeatKind.Local;

        // ---------- setup ----------

        protected override void OnStart()
        {
            table = new CarromTable(Rand(0f, Mathf.PI * 2f));
            table.Hit += (speed, at) =>
            {
                Click(700f, speed);
                if (speed > 9f) camShake = Mathf.Max(camShake, 0.05f);
            };
            table.Wall += (speed, at) => Click(330f, speed);
            table.Dropped += OnDropped;

            BuildWorld();
            BuildScreen();

            var seats = Seats.For<Shot>(Mode, 2, Rng, BotShot, 0f, 1f);
            for (var i = 0; i < 2; i++) names[i] = seats[i].Name;
            match = new TurnManager<Shot>(seats, OnMove, TurnSeconds);
            match.TurnStarted += OnTurnStarted;
            match.TimedOut += OnTimedOut;
            if (OnlinePlay)
            {
                // online: shots go through the match log, with where everything came to rest on the shooter's phone
                online = new OnlineLink<Shot>(match, null,
                    seat => new BotPlayer<Shot>(new Bot(names[seat] + "'s stand-in", BotPreset.Medium), BotShot), PlayAhead);
                yaw = yawTarget = MySeat == 1 ? 180f : 0f; // seat 1 shoots from the far side: the board turns to face them
            }
            match.Timer.WarningTick += s =>
            {
                if (!LocalTurn) return;
                badges[turn].Beat();
                Sfx.Play(Cue.Tick, 0.6f, 1.2f, false);
            };
            SetSeats(names, SideColours);
            for (var i = 0; i < 2; i++)
            {
                nameText[i].text = names[i];
                SeatFace(badges[i].Face, i, Vector2.zero, 124f);
                // a coin at its corner shows which colour the player pockets
                var coin = new Vector2(i == 0 ? 46f : -46f, -46f);
                Kit.Dot(badges[i].Face, Theme.Outline, coin, 60f);
                Kit.Dot(badges[i].Face, SeatColour(i), coin, 50f);
                Kit.Dot(badges[i].Face, SeatColour(i) * 0.82f, coin, 26f);
            }
            ShowTally();
            match.Start(0);
            Draw(0f);
        }

        void BuildWorld()
        {
            cam = Camera.main;
            if (cam == null) cam = new GameObject("Main Camera") { tag = "MainCamera" }.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Background;
            cam.orthographic = false; // game scenes start with the 2D games' orthographic camera
            cam.nearClipPlane = 0.5f;
            cam.farClipPlane = 60f;

            boardSkin = SkinOf("Board") ?? "classic_wood";
            world = new GameObject("Board3D").transform;
            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.intensity = 1.25f;
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = 0.55f;
            sun.transform.rotation = Quaternion.Euler(62f, -30f, 0f);
            sun.transform.SetParent(world, true);
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.52f, 0.5f, 0.6f);

            var models = ModelSet.Load("Carrom");
            if (models == null)
            {
                Debug.LogError("Carrom: no model set. Run Tapzy > Setup Project.");
                return;
            }
            models.Spotlight(world, Theme.Hex("1C3A86"), Theme.Hex("060E28"), 26f, -0.45f); // deep blue, a pool of light under the board
            models.Spawn("Board_Surface", models.Material(models.Texture("carrom_surface_" + boardSkin), 0.45f), world);
            // the month's frame is pale and takes the month's gem colour
            var frameTint = boardSkin == Looks.Month ? SkinColour("Board") : null;
            models.Spawn("Board_Frame", models.Material(models.Texture("carrom_frame_" + boardSkin), 0.7f, 0f, frameTint), world);
            models.Spawn("Board_Pockets", models.Material(null, 0.1f, 0f, Theme.Hex("141018")), world);

            var looks = new Dictionary<int, (string mesh, string tex)>
            {
                { CarromTable.White, ("Coin_White", "carrom_coin_white") },
                { CarromTable.Black, ("Coin_Black", "carrom_coin_black") },
                { CarromTable.Queen, ("Queen", "carrom_coin_queen") },
                { CarromTable.Striker, ("Striker", "carrom_coin_striker") },
            };
            var mats = new Dictionary<int, Material>();
            foreach (var p in table.Pieces)
            {
                var look = looks[p.kind];
                if (!mats.TryGetValue(p.kind, out var mat))
                {
                    mat = models.Material(models.Texture(look.tex), 0.65f);
                    if (p.kind == CarromTable.Striker)
                    {
                        strikerMat = mat;
                        if (SkinOf("Striker") == "gold_striker")
                        {
                            // a polished gold striker
                            strikerTint = Theme.Hex("FFD966");
                            mat.SetFloat("_Metallic", 0.8f);
                            mat.SetFloat("_Smoothness", 0.85f);
                        }
                        else if (SkinOf("Striker") == Looks.Month) mat.SetTexture("_BaseMap", models.Texture("carrom_coin_striker_" + Looks.Month));
                    }
                    mats[p.kind] = mat;
                }
                var go = models.Spawn(look.mesh, mat, world, look.mesh + "_" + p.id);
                go.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.On;
                bodies[p] = go.transform;
                yawOf[p] = Rand(0f, 360f);
            }
        }

        void BuildScreen()
        {
            for (var i = 0; i < 26; i++)
            {
                var d = Disc(Vector2.zero, 15f, Color.white);
                d.Show(false);
                aimDots.Add(d);
            }
            ghost = Ring(Vector2.zero, 40f, Color.white.Alpha(0.7f));
            ghost.Show(false);
            powerBack = Ring(Vector2.zero, 100f, Color.white.Alpha(0.18f));
            powerRing = Ring(Vector2.zero, 100f, Theme.Good);
            powerRing.type = Image.Type.Filled;
            powerRing.fillMethod = Image.FillMethod.Radial360;
            powerRing.fillOrigin = (int)Image.Origin360.Top;
            powerBack.Show(false);
            powerRing.Show(false);
            // the power arrow: points the way the striker will go, yellow to orange to red as the pull grows
            powerArrow = Box(Vector2.zero, new Vector2(22f, 100f), Theme.Coin, false);
            powerArrow.rectTransform.pivot = new Vector2(0.5f, 0f);
            powerTip = Ui.Box(powerArrow.transform, Theme.Coin, new Vector2(0f, 100f), new Vector2(52f, 52f), null, false);
            powerTip.SetRot(45f);
            powerArrow.Show(false);

            // the players, side by side above the board: avatar, name, pocketed count, queen badge
            for (var seat = 0; seat < 2; seat++)
            {
                var side = seat == 0 ? -1f : 1f;
                var at = new Vector2(side * 420f, PlayersY);
                badges[seat] = new PlayerBadge(Field, at, 124f);

                var align = seat == 0 ? TextAnchor.MiddleLeft : TextAnchor.MiddleRight;
                var textX = side * 195f;
                nameText[seat] = Ui.Label(Field, "", 34, Theme.Text, new Vector2(textX, PlayersY + 40f), new Vector2(270f, 48f), align, null, true);
                Ui.Fit(nameText[seat], 22);
                tallyText[seat] = Ui.Label(Field, "", 30, Theme.TextDim, new Vector2(textX, PlayersY - 12f), new Vector2(270f, 44f), align);
                Ui.Fit(tallyText[seat], 20);
                queenBadge[seat] = Disc(new Vector2(side * 300f, PlayersY - 70f), 46f, Theme.Hex("D32F2F"));
                var crown = Ui.Box(queenBadge[seat].transform, Theme.Coin, new Vector2(0f, 1f), new Vector2(28f, 22f), null, false);
                crown.sprite = Tapzy.UI.Shapes.Crown;
                queenBadge[seat].Show(false);
            }
            status = Label("", new Vector2(0f, -552f), 50, Theme.Text, 1040f);

            // the striker slider: drag it to move the striker along your line
            sliderBar = Box(new Vector2(0f, SliderY), new Vector2(SliderHalf * 2f + 60f, 54f), Theme.Hex("8A5A2B"));
            sliderBar.raycastTarget = false;
            Ui.Box(sliderBar.transform, Theme.Hex("5C3A18"), Vector2.zero, new Vector2(SliderHalf * 2f + 20f, 18f));
            sliderThumb = Disc(new Vector2(0f, SliderY), 84f, Theme.Hex("F4E6C4"));
            Ui.Disc(sliderThumb.transform, Theme.Hex("E0873A"), Vector2.zero, 56f);
            Ui.Disc(sliderThumb.transform, Theme.Hex("F4E6C4"), Vector2.zero, 30f);
        }

        /// <summary>First the slider, then the shot.</summary>
        protected override bool Teach(out Lesson lesson)
        {
            lesson = default;
            if (phase != Phase.Aim || !LocalTurn) return false;
            var thumb = sliderThumb.GetPos();
            var striker = WorldToField(cam, World(table.StrikerPiece.pos));
            lesson = !placed
                ? new Lesson { move = HandMove.Drag, from = thumb, to = thumb + new Vector2(thumb.x > 0f ? -230f : 230f, 0f), line = "Slide to place the striker", at = new Vector2(0f, -885f) }
                : new Lesson { move = HandMove.Drag, from = striker, to = striker + new Vector2(-50f, -230f), line = "Pull back, then let go", at = new Vector2(0f, -780f) };
            return true;
        }

        Image Ring(Vector2 pos, float size, Color colour)
        {
            var img = Disc(pos, size, colour);
            img.sprite = Kit.RingSprite;
            return img;
        }

        void ShowTally()
        {
            for (var seat = 0; seat < 2; seat++)
            {
                var n = table.Pocketed[CarromTable.ColourOf(seat)];
                var pts = table.Points(seat);
                tallyText[seat].text = n + "/" + CarromTable.CoinsEach + " coins  ·  " + pts + " pts";
                var had = queenBadge[seat].gameObject.activeSelf;
                queenBadge[seat].Show(table.QueenOwner == seat);
                if (!had && table.QueenOwner == seat) queenPunch = 1f; // the queen locks in with a pop
            }
        }

        // ---------- turns ----------

        void OnTurnStarted(Turn<Shot> t)
        {
            turn = t.Seat;
            phase = Phase.Aim;
            sliding = aiming = false;
            botPlan = null;
            botHand = null;
            HideAim();
            table.PlaceStriker(turn, table.FreeSpot(turn, 0f));
            strikerShownX = table.StrikerPiece.pos.x;
            if (Mode.play == GameMode.PassAndPlay) yawTarget = turn == 0 ? 0f : 180f;

            var player = match.CurrentPlayer;
            if (player.Kind == SeatKind.Local)
            {
                status.text = Mode.play == GameMode.PassAndPlay ? names[turn] + ": your shot" : t.Again ? "Shoot again!" : "Your turn!";
                if (match.NeedsHandOff) PassTo(names[turn], BoardFieldY);
                else if (!t.Again)
                {
                    // a turn of your own begins: a soft chime and a light tap
                    Sfx.Play(Cue.Select, 0.5f, 1.15f);
                    Haptics.Light();
                }
            }
            else
            {
                status.text = player.Name + " is aiming";
                if (player is BotPlayer<Shot> bp)
                {
                    // decided now so the bot can be seen lining it up; the board cannot change while it thinks.
                    // Its hand then plays it out like a person: settles the striker, glances, aims, draws back.
                    botPlan = Plan(turn, bp.Bot);
                    var forward = CarromTable.ForwardOf(turn) > 0f ? 90f : -90f;
                    var v = botPlan.Value.vel;
                    botHand = new BotHand(bp.Bot.Level, forward, Mathf.Atan2(v.y, v.x) * Mathf.Rad2Deg, PowerOf(v),
                        table.StrikerPiece.pos.x, botPlan.Value.x, CarromTable.BaseHalf * 0.4f, 35f);
                    botTime = 0f;
                    var hand = botHand;
                    bp.ThinkTime = _ => hand.Duration;
                }
            }
            if (table.QueenPending == turn) status.text = "Cover the queen!";
            status.color = turn == MySeat ? Theme.Text : Theme.TextDim;
        }

        Shot BotShot(Bot bot)
        {
            var plan = botPlan ?? Plan(turn, bot);
            botPlan = null;
            return plan;
        }

        Shot Plan(int seat, Bot bot)
        {
            var noise = bot.Preset.AimNoiseDegrees * 1.9f * (bot.Blunders(Rng) ? 3f : 1f);
            return table.PlanShot(seat, noise, bot.Preset.BanksShots, Rng);
        }

        void OnTimedOut(int seat)
        {
            // against a bot, a player who keeps sleeping through turns forfeits; otherwise a fair shot is played for them
            if (Mode.play == GameMode.Bot && seat == 0 && match.MissedTurns(0) >= IdleLimit)
            {
                GameOver(1, "Timed out");
                return;
            }
            if (match.CurrentPlayer.Kind != SeatKind.Local) return;
            match.CurrentTurn.Submit(table.PlanShot(seat, 6f, false, Rng));
        }

        /// <summary>Online: plays the shot out on a copy of the table and attaches where every piece stopped (GDD).</summary>
        Shot PlayAhead(int seat, Shot shot)
        {
            var ahead = table.Clone();
            ahead.Shoot(seat, shot);
            ahead.Settle();
            shot.final = ahead.Snapshot();
            return shot;
        }

        void OnMove(int seat, Shot shot)
        {
            pendingFinal = shot.final;
            if (phase == Phase.Over) return;
            HideAim();
            table.Shoot(seat, shot);
            strikerShownX = table.StrikerPiece.pos.x;
            phase = Phase.Moving;
            potsThisShot = 0;
            status.text = "";
            // the flick: a sharp clack, harder on a strong shot, and the board jolts on a big break
            var power = PowerOf(shot.vel);
            Sfx.Play(Cue.Clack, 0.5f + 0.5f * power, 0.8f + 0.3f * power);
            if (power > 0.75f) camShake = Mathf.Max(camShake, 0.06f);
            if (match.CurrentPlayer.Kind == SeatKind.Local) Haptics.Medium();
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
                    if (devPower > 0f && LocalTurn) ShowAim(new Vector2(0.35f, CarromTable.ForwardOf(turn)).normalized, devPower, false);
                    else if (botPlan.HasValue && match.WaitingForMove)
                    {
                        if (botHand == null) ShowAim(botPlan.Value.vel.normalized, PowerOf(botPlan.Value.vel), false);
                        else
                        {
                            botTime += dt;
                            var (angle, power, slide) = botHand.Sample(botTime);
                            // the planned spot is where it ends up, so the striker is placed exactly there for the shot
                            table.PlaceStriker(turn, botTime >= botHand.SlideEnd ? botPlan.Value.x : slide);
                            if (botTime < botHand.SlideEnd) HideAim();
                            else ShowAim(new Vector2(Mathf.Cos(angle * Mathf.Deg2Rad), Mathf.Sin(angle * Mathf.Deg2Rad)), power, false);
                        }
                    }
                    break;

                case Phase.Moving:
                    var scale = slowLeft > 0f ? 0.3f : 1f;
                    slowLeft -= dt;
                    table.Advance(dt * scale);
                    Powder(dt);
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

        protected override void OnTimeUp()
        {
            // the clock runs out mid-match: the most points wins (a shot in flight does not count)
            if (phase != Phase.Over)
            {
                // the clock ran out in the pause after the winning shot: that shot settled it, not the points
                if (decided >= 0)
                {
                    GameOver(decided, WinText(decided));
                    return;
                }
                int a = table.Points(0), b = table.Points(1);
                var winner = a > b ? 0 : b > a ? 1 : -1;
                GameOver(winner, winner < 0 ? "Time! A draw" : "Time! " + WinText(winner));
                return;
            }
            timer -= Time.deltaTime;
            Draw(Time.deltaTime);
            if (timer <= 0f) EndRound(won);
        }

        void TickInput()
        {
            var board = BoardPoint(PointerScreen);
            var s = table.StrikerPiece;
            // the slider under the board moves the striker too
            if (PointerDown && Mathf.Abs(PointerPos.y - SliderY) < 80f && Mathf.Abs(PointerPos.x) < SliderHalf + 70f)
            {
                sliderDrag = placed = true;
                sliding = aiming = false;
            }
            if (sliderDrag)
            {
                if (PointerHeld)
                {
                    var x = Mathf.Clamp(PointerPos.x / SliderHalf, -1f, 1f) * CarromTable.BaseHalf;
                    x *= ScreenSign;
                    if (Mathf.Abs(x - lastTickX) > 0.3f)
                    {
                        lastTickX = x;
                        Haptics.Tick();
                    }
                    table.PlaceStriker(turn, x);
                }
                if (!PointerHeld) sliderDrag = false;
                return;
            }
            if (PointerDown)
            {
                var onLine = Mathf.Abs(board.y - CarromTable.BaseOf(turn)) < SlideBand && Mathf.Abs(board.x) < CarromTable.BaseHalf + 0.6f;
                var onStriker = (board - s.pos).magnitude < CarromTable.StrikerR * 1.6f;
                sliding = onLine && !onStriker;
                placed |= sliding;
                aiming = !sliding;
                pressBoard = board;
                powerStep = 0;
            }

            if (sliding && PointerHeld)
            {
                var x = Mathf.Clamp(board.x, -CarromTable.BaseHalf, CarromTable.BaseHalf);
                if (Mathf.Abs(x - lastTickX) > 0.3f)
                {
                    lastTickX = x; // a light tick every few centimetres of travel
                    Haptics.Light();
                }
                table.PlaceStriker(turn, x);
            }
            if (sliding && PointerUp) sliding = false;

            if (!aiming || !(PointerHeld || PointerUp)) return;
            // slingshot: the striker flies the opposite way to the pull, harder the further you pull
            var pull = pressBoard - board;
            var power = Mathf.Clamp01((pull.magnitude - 0.12f) / 2.6f);
            var dir = pull.normalized;
            var valid = power > 0.04f && dir.y * CarromTable.ForwardOf(turn) > 0.05f;
            if (valid)
            {
                ShowAim(dir, power, Mode.play == GameMode.Bot && Mode.level == BotLevel.Easy);
                var step = Mathf.FloorToInt(power * 10f);
                if (step > powerStep)
                {
                    Sfx.Rise(step, 330f, 0.04f, 0.15f);
                    if (step >= 7) Haptics.Tick(); // the red zone ticks under the thumb
                }
                powerStep = step;
            }
            else HideAim();

            if (!PointerUp) return;
            aiming = false;
            if (!valid) HideAim();
            else if (table.StrikerBlocked)
            {
                HideAim();
                Pop("Move the striker", WorldToField(cam, World(s.pos)) + new Vector2(0f, 90f), Theme.Bad, 52);
                Sfx.Play(Cue.Error, 0.6f);
            }
            else
            {
                Learned();
                ((LocalPlayer<Shot>)match.CurrentPlayer).Submit(new Shot { x = s.pos.x, vel = dir * Mathf.Lerp(CarromTable.MinShot, CarromTable.MaxShot, power) });
            }
        }

        /// <summary>1 while the board's +x runs to the right of the screen, -1 while the view is turned round.</summary>
        float ScreenSign => Mathf.Cos(yaw * Mathf.Deg2Rad) >= 0f ? 1f : -1f;

        static float PowerOf(Vector2 vel) => Mathf.InverseLerp(CarromTable.MinShot, CarromTable.MaxShot, vel.magnitude);

        // ---------- shot events ----------

        void OnDropped(Piece p, int pocket)
        {
            sinking[p] = 0f;
            var at = World(CarromTable.Pockets[pocket]);
            var field = WorldToField(cam, at);
            if (p.kind == CarromTable.Striker)
            {
                Flash(Theme.Bad, 0.35f);
                Sfx.Play(Cue.Thunk, 0.8f, 0.8f); // it drops in...
                Sfx.Play(Cue.Error, 0.8f, 0.7f); // ...and that's a foul
                return;
            }

            Sfx.Play(Cue.Thunk, 0.85f, 0.95f); // a soft wooden thud into the pocket
            Sfx.Rise(potsThisShot * 3, 660f, 0.06f, 0.14f);
            Haptics.Medium();
            AddRim(at);
            potsThisShot++;
            Pop("+1", field + new Vector2(0f, 70f), Theme.Good, 64);
            if (potsThisShot == 2) Banner("COMBO SHOT!", BannerKind.Combo, null, BoardFieldY + 120f, 0.9f);
            else if (potsThisShot >= 3)
            {
                Banner("COMBO SHOT x" + potsThisShot + "!", BannerKind.Combo, null, BoardFieldY + 120f, 0.9f);
                Burst(field, Theme.Coin, 26, 700f, 26f, 0.8f);
                Flash(Theme.Coin, 0.25f);
            }
            if (p.kind == CarromTable.Queen)
            {
                slowLeft = 0.5f;
                AddCrown(at);
                Say("Cover the queen!", new Vector2(0f, BoardFieldY - 60f), Theme.Hex("FF6B6B"), 84);
            }
        }

        void EndShot()
        {
            if (pendingFinal != null) table.Restore(pendingFinal); // online: exactly where the shooter's phone saw it stop
            pendingFinal = null;
            var o = table.Resolve(turn);
            var mine = turn == MySeat;
            var centre = new Vector2(0f, BoardFieldY);
            var points = 0;
            if (o.foul)
            {
                var back = o.penaltyCoins > 0 ? "  ·  " + o.penaltyCoins + " coin back to the centre" : "";
                Banner("Foul", BannerKind.Foul, "Potting the striker is a foul" + back, centre.y + 60f, 1.3f, mine || Mode.play != GameMode.Online);
                if (mine) Score -= 20;
            }
            if (o.queenCovered)
            {
                Banner("Queen covered!", BannerKind.Info, null, centre.y - 60f, 1.0f);
                Sfx.Play(Cue.Glass, 0.7f);
                points += 80;
            }
            else if (o.queenReturned && !o.foul) Say("The queen goes back", centre, Theme.TextDim, 64);
            if (o.lastCoinEarly) Say("Pocket the queen first!", centre - new Vector2(0f, 90f), Theme.Bad, 64);
            points += o.own * 30;
            if (mine && points > 0) Score += points;
            ShowTally();

            phase = Phase.Pause;
            timer = 0.8f;
            decided = o.winner;
            afterPause = () =>
            {
                if (o.winner >= 0) GameOver(o.winner, WinText(o.winner));
                else if (o.extraTurn) match.Again();
                else match.Next();
            };
        }

        string WinText(int seat) =>
            Mode.play == GameMode.PassAndPlay ? names[seat] + " wins!" : seat == MySeat ? "YOU WIN!" : names[seat] + " wins";

        void GameOver(int winner, string message)
        {
            if (phase == Phase.Over) return;
            phase = Phase.Over;
            match.Stop();
            timer = 2.4f;
            won = winner == MySeat;
            status.text = "";
            HideAim();
            // a win (or a pass-and-play winner) gets the gold banner and confetti; a loss or a draw a quiet strip
            var celebrate = won || (Mode.play == GameMode.PassAndPlay && winner >= 0);
            Banner(message, celebrate ? BannerKind.Win : BannerKind.Lose, null, BoardFieldY, 2.0f);
            if (won)
            {
                Score += 300;
                Flash(Theme.Good, 0.3f);
            }
        }

        void Click(float pitch, float strength)
        {
            if (strength < 0.9f || Elapsed - lastClick < 0.04f) return;
            lastClick = Elapsed;
            // a wooden clack between pieces, a duller knock off the frame; louder and a little higher on a harder hit
            var k = Mathf.Clamp01(strength / CarromTable.MaxShot);
            if (pitch > 500f) Sfx.Play(Cue.Clack, Mathf.Lerp(0.25f, 1f, k), 0.95f + 0.2f * k);
            else Sfx.Play(Cue.Thunk, Mathf.Lerp(0.15f, 0.6f, k), 1.4f + 0.2f * k);
        }

        void Powder(float dt)
        {
            var s = table.StrikerPiece;
            if (!s.active || s.vel.magnitude < 2f) return;
            powderTimer -= dt;
            if (powderTimer > 0f) return;
            powderTimer = 0.035f;
            var img = Disc(Vector2.zero, 30f, Color.white.Alpha(0.16f));
            img.raycastTarget = false;
            fx.Add(new Fx { image = img, world = World(s.pos) + Vector3.down * 0.03f, life = 0.7f, grow = 0.6f });
        }

        void AddRim(Vector3 at)
        {
            var img = Ring(Vector2.zero, 105f, Theme.Coin);
            fx.Add(new Fx { image = img, world = at, life = 0.45f, grow = 1.2f });
        }

        void AddCrown(Vector3 at)
        {
            // a little crown built from boxes, spun by squashing it sideways
            var root = Ui.Node(Field, "Crown", Vector2.zero, new Vector2(120f, 100f));
            var gold = Theme.Coin;
            var baseBar = Ui.Box(root, gold, new Vector2(0f, -22f), new Vector2(96f, 26f));
            for (var i = -1; i <= 1; i++)
            {
                var spike = Ui.Box(root, gold, new Vector2(i * 34f, 8f), new Vector2(26f, 26f), null, false);
                spike.SetRot(45f);
                Ui.Disc(root, gold, new Vector2(i * 34f, 30f), 18f);
            }
            Ui.Disc(root, Theme.Hex("D32F2F"), new Vector2(0f, -22f), 16f);
            var img = root.gameObject.AddComponent<Image>();
            img.color = Color.clear;
            img.raycastTarget = false;
            fx.Add(new Fx { image = img, world = at, life = 1.3f, crown = true });
        }

        // ---------- drawing ----------

        static Vector3 World(Vector2 board, float height = 0f) => new Vector3(board.x, height, board.y);

        Vector2 BoardPoint(Vector2 screen)
        {
            var ray = cam.ScreenPointToRay(screen);
            if (Mathf.Abs(ray.direction.y) < 1e-4f) return Vector2.zero;
            var t = -ray.origin.y / ray.direction.y;
            var p = ray.origin + ray.direction * t;
            return new Vector2(p.x, p.z);
        }

        void ShowAim(Vector2 dir, float power, bool coinLine)
        {
            var s = table.StrikerPiece;
            var trace = table.TraceShot(s.pos, dir);
            var used = 0;
            const float gap = 0.26f;
            var carry = gap * 0.8f;
            for (var i = 1; i < trace.points.Count && used < aimDots.Count; i++)
            {
                var a = trace.points[i - 1];
                var b = trace.points[i];
                var len = (b - a).magnitude;
                for (var d = carry; d < len && used < aimDots.Count; d += gap)
                {
                    var dot = aimDots[used++];
                    dot.Show(true);
                    dot.color = Color.white.Alpha(0.9f - 0.025f * used);
                    dot.SetPos(WorldToField(cam, World(Vector2.Lerp(a, b, d / len), 0.02f)));
                    dot.SetScale(1f);
                }
                carry = gap - (len - carry) % gap;
            }
            var end = trace.points[trace.points.Count - 1];
            if (trace.hit != null)
            {
                // a ghost striker where it meets the coin, and on Easy the way that coin will go
                ghost.Show(true);
                var c = WorldToField(cam, World(end));
                ghost.SetPos(c);
                var edge = WorldToField(cam, World(end + Vector2.right * CarromTable.StrikerR));
                ghost.SetSize(Vector2.one * (edge - c).magnitude * 2f);
                if (coinLine)
                    for (var k = 1; k <= 5 && used < aimDots.Count; k++)
                    {
                        var dot = aimDots[used++];
                        dot.Show(true);
                        dot.color = Theme.Coin.Alpha(1f - k * 0.15f);
                        dot.SetPos(WorldToField(cam, World(trace.hit.pos + trace.hitDir * (trace.hit.r + k * 0.22f), 0.02f)));
                        dot.SetScale(1.2f);
                    }
            }
            else ghost.Show(false);
            for (var i = used; i < aimDots.Count; i++) aimDots[i].Show(false);

            var centre = WorldToField(cam, World(s.pos));
            var r = (WorldToField(cam, World(s.pos + Vector2.right * CarromTable.StrikerR)) - centre).magnitude;
            var size = r * 2f + 60f;
            powerBack.Show(true);
            powerRing.Show(true);
            powerBack.SetPos(centre);
            powerRing.SetPos(centre);
            powerBack.SetSize(size, size);
            powerRing.SetSize(size, size);
            powerRing.fillAmount = power;
            var heat = PowerColour(power);
            powerRing.color = heat;
            powerBack.color = Color.white.Alpha(0.14f);

            // the arrow from the striker along the shot, longer and hotter the harder the pull
            var ahead = WorldToField(cam, World(s.pos + dir));
            var screenDir = (ahead - centre).normalized;
            powerArrow.Show(true);
            powerArrow.SetPos(centre + screenDir * (r + 8f));
            powerArrow.SetSize(22f, 60f + 200f * power);
            powerArrow.SetRot(Mathf.Atan2(screenDir.y, screenDir.x) * Mathf.Rad2Deg - 90f);
            powerArrow.color = heat;
            powerTip.color = heat;
            powerTip.SetPos(0f, 60f + 200f * power);
        }

        /// <summary>Screenshot tool only (DevCapture): a strong aim held on screen and a combo banner.</summary>
        void DevShowcase()
        {
            devPower = 0.85f;
            match.TurnSeconds = TurnSeconds;
            match.Timer.Start(TurnSeconds);
            Banner("COMBO SHOT!", BannerKind.Combo, null, BoardFieldY + 120f, 2f, false);
        }

        /// <summary>Yellow, then orange, then red as the shot gets harder.</summary>
        static Color PowerColour(float power) => power < 0.5f
            ? Color.Lerp(Theme.Hex("FFD54A"), Theme.Hex("FF8A1F"), power / 0.5f)
            : Color.Lerp(Theme.Hex("FF8A1F"), Theme.Hex("F03A2E"), (power - 0.5f) / 0.5f);

        void HideAim()
        {
            foreach (var d in aimDots) d.Show(false);
            ghost.Show(false);
            powerBack.Show(false);
            powerRing.Show(false);
            powerArrow.Show(false);
        }

        /// <summary>Framed every frame, in every state, so the board is right behind the start screen too.</summary>
        void LateUpdate() => FrameCamera(Time.deltaTime);

        void Draw(float dt)
        {

            var s = table.StrikerPiece;
            strikerShownX = phase == Phase.Moving ? s.pos.x : Mathf.Lerp(strikerShownX, s.pos.x, 1f - Mathf.Exp(-14f * dt));
            foreach (var pair in bodies)
            {
                var p = pair.Key;
                var body = pair.Value;
                var height = p.kind == CarromTable.Striker ? CarromTable.StrikerH : CarromTable.CoinH;
                if (p.active) sinking.Remove(p);
                if (sinking.TryGetValue(p, out var age))
                {
                    // drops into the pocket and shrinks out of sight
                    age += dt;
                    sinking[p] = age;
                    var k = Mathf.Clamp01(age / 0.3f);
                    body.gameObject.SetActive(k < 1f);
                    body.localPosition = World(p.pos, Mathf.Lerp(height * 0.5f, -0.35f, k * k));
                    body.localScale = Vector3.one * (1f - 0.4f * k);
                    continue;
                }
                body.gameObject.SetActive(p.active);
                if (!p.active) continue;
                yawOf[p] += p.vel.magnitude * dt * 50f;
                var pos = p == s ? new Vector2(strikerShownX, s.pos.y) : p.pos;
                body.localPosition = World(pos, height * 0.5f);
                body.localRotation = Quaternion.Euler(0f, yawOf[p], 0f);
                body.localScale = Vector3.one;
            }
            if (strikerMat != null)
                strikerMat.SetColor("_BaseColor", phase == Phase.Aim && LocalTurn && table.StrikerBlocked ? Theme.Bad : strikerTint);

            // whose turn: a green glow and a ring that drains, thumping red in the last five seconds
            queenPunch = Mathf.Max(0f, queenPunch - dt * 2.5f);
            for (var seat = 0; seat < 2; seat++)
            {
                var active = seat == turn && phase != Phase.Over;
                var waiting = active && match.WaitingForMove;
                badges[seat].Tick(active, waiting ? match.Timer.Fraction : 1f, waiting && match.Timer.Warning, dt, Elapsed);
                nameText[seat].color = active ? Theme.Text : Theme.TextDim;
                queenBadge[seat].SetScale(1f + 0.5f * queenPunch);
            }

            // the slider follows the striker: lit wood on your turn, dimmed otherwise
            if (sliderThumb != null)
            {
                var mine = phase == Phase.Aim && LocalTurn;
                var x = strikerShownX / CarromTable.BaseHalf * SliderHalf;
                x *= ScreenSign;
                sliderThumb.SetPos(Mathf.Clamp(x, -SliderHalf, SliderHalf), SliderY);
                sliderBar.color = mine ? Theme.Hex("C8873A") : Theme.Hex("5A4A3E").Alpha(0.6f);
                sliderThumb.color = Theme.Hex("F4E6C4").Alpha(mine ? 1f : 0.45f);
            }

            for (var i = fx.Count - 1; i >= 0; i--)
            {
                var f = fx[i];
                f.age += dt;
                if (f.age >= f.life || f.image == null)
                {
                    if (f.image != null) Destroy(f.image.gameObject);
                    fx.RemoveAt(i);
                    continue;
                }
                var k = f.age / f.life;
                var at = WorldToField(cam, f.world);
                if (f.crown)
                {
                    f.image.SetPos(at + new Vector2(0f, 80f + 40f * k));
                    f.image.transform.localScale = new Vector3(Mathf.Cos(f.age * 9f), 1f, 1f) * (k < 0.15f ? k / 0.15f : 1f);
                    foreach (var g in f.image.GetComponentsInChildren<Graphic>())
                        if (g != f.image) g.color = g.color.Alpha(1f - Mathf.Clamp01((k - 0.75f) / 0.25f));
                }
                else
                {
                    f.image.SetPos(at);
                    f.image.SetScale(1f + f.grow * k);
                    f.image.color = f.image.color.Alpha((1f - k) * (f.grow > 1f ? 1f : 0.16f));
                }
                fx[i] = f;
            }
        }

        /// <summary>
        /// Points the camera at the board from a little off vertical, sized so the board spans the field's
        /// width and sits at <see cref="BoardFieldY"/> on any screen shape. In pass-and-play it turns to face
        /// whoever is shooting.
        /// </summary>
        void FrameCamera(float dt)
        {
            if (cam == null) return;
            yaw = Mathf.LerpAngle(yaw, yawTarget, 1f - Mathf.Exp(-5f * dt));
            var left = FieldToScreen(new Vector2(-BoardFieldWidth * 0.5f, BoardFieldY));
            var right = FieldToScreen(new Vector2(BoardFieldWidth * 0.5f, BoardFieldY));
            var wantY = FieldToScreen(new Vector2(0f, BoardFieldY)).y / Mathf.Max(1f, Screen.height);
            var frac = Mathf.Clamp((right.x - left.x) / Mathf.Max(1f, Screen.width), 0.2f, 1f);
            const float span = (CarromTable.Half + CarromTable.Frame) * 2f; // surface plus both frame sides
            var halfTan = span * 0.5f / (CameraDistance * frac);
            cam.fieldOfView = 2f * Mathf.Atan(halfTan / Mathf.Max(0.1f, cam.aspect)) * Mathf.Rad2Deg;

            var turnRot = Quaternion.Euler(0f, yaw, 0f);
            var el = CameraElevation * Mathf.Deg2Rad;
            var back = turnRot * new Vector3(0f, Mathf.Sin(el), -Mathf.Cos(el)) * CameraDistance;
            var ahead = turnRot * Vector3.forward;
            var offset = 0f;
            for (var i = 0; i < 8; i++)
            {
                // nudge the aim point until the board's centre lands where the layout wants it
                var target = ahead * offset;
                cam.transform.position = target + back;
                cam.transform.rotation = Quaternion.LookRotation(target - cam.transform.position, ahead);
                var vy = cam.WorldToViewportPoint(Vector3.zero).y;
                offset += (vy - wantY) * CameraDistance * 0.8f;
            }
            if (camShake > 0f)
            {
                camShake = Mathf.Max(0f, camShake - dt * 0.5f);
                cam.transform.position += Random.insideUnitSphere * camShake;
            }
        }
    }
}
