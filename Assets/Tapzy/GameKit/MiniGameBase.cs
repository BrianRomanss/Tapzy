using System.Collections.Generic;
using System.Reflection;
using Tapzy.Contract;
using Tapzy.UI;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Pointer = UnityEngine.InputSystem.Pointer;

namespace Tapzy.GameKit
{
    /// <summary>
    /// Base class for every mini-game. It owns everything the games have in common: the canvas,
    /// the HUD (score, timer, pause), the start / pause / continue overlays, one-thumb input,
    /// the seeded random generator, and reporting the result through <see cref="Round"/>.
    ///
    /// A game subclasses this, adds [MiniGame], builds its objects in OnStart and advances them
    /// in OnTick. It calls EndRound() when the player fails or finishes.
    ///
    /// COORDINATES: all gameplay happens inside <see cref="Field"/>, a fixed 1080 x 1920 rect with
    /// the origin at its centre (x: -540..540, y: -960..960, y up). The top 200 units (y > 760)
    /// sit under the HUD, so keep interactive things below y = 760.
    ///
    /// A game scene also runs on its own (press Play in the game scene): it then picks its own
    /// seed and shows a retry overlay instead of reporting to the hub.
    /// </summary>
    public abstract partial class MiniGameBase : MonoBehaviour
    {
        enum State { Ready, Playing, Ended }

        // ----- what a game overrides -----

        /// <summary>Build the round. Use Rng for anything random.</summary>
        protected abstract void OnStart();

        /// <summary>Called every frame while the round is live and not paused. dt is clamped to 0.05.</summary>
        protected abstract void OnTick(float dt);

        /// <summary>Seconds on the countdown clock, or 0 for rounds that end on failure only.</summary>
        protected virtual float TimeLimit => 0f;

        /// <summary>Clock reached zero. Default ends the round.</summary>
        protected virtual void OnTimeUp() => EndRound();

        /// <summary>True if a failed run can be continued once by watching a rewarded ad.</summary>
        protected virtual bool AllowContinue => false;

        /// <summary>Player earned a continue: undo the failure (clear hazards, restore a life...).</summary>
        protected virtual void OnContinue() { }

        /// <summary>At most five words shown under the title before the first tap.</summary>
        protected virtual string Hint => "";

        protected virtual Color Background => Theme.GameBg;

        /// <summary>
        /// 3D games (Carrom, Pool): the canvas background turns see-through so the scene camera shows
        /// behind the HUD, and the camera clears to <see cref="Background"/> instead.
        /// </summary>
        protected virtual bool World3D => false;

        /// <summary>
        /// Score-chase layout (Block Burst): a gold crown with the best score at the top left that counts up
        /// live once beaten, and a bigger score in the middle. Off by default ("Best N" under the score).
        /// </summary>
        protected virtual bool CrownBest => false;

        /// <summary>The HUD (score, clock, pause) for games that add their own touch to it, such as a glow behind the score.</summary>
        protected RectTransform HudRoot => hudRoot;

        /// <summary>Where the live score sits in <see cref="HudRoot"/> (anchored to the top centre).</summary>
        protected Vector2 ScorePos => scoreText != null ? scoreText.rectTransform.anchoredPosition : Vector2.zero;

        // ----- what a game uses -----

        protected RectTransform Field { get; private set; }
        protected System.Random Rng { get; private set; }
        protected long Seed { get; private set; }
        protected float Elapsed { get; private set; }

        /// <summary>The mode the hub started this round in (solo, bot level, pass-and-play, online).</summary>
        protected RoundMode Mode => Round.Active ? Round.Mode : RoundMode.VsBot(BotLevel.Medium);

        /// <summary>
        /// Board games: set when the player wins the match (or pass EndRound(true)).
        /// Solo games with their own win (stars, boss logs): set Tier instead.
        /// </summary>
        protected bool Won { get; set; }

        /// <summary>Solo games that decide their own diamonds: 1 or 2 (0 = none). Score-target games leave it 0.</summary>
        protected int Tier { get; set; }

        /// <summary>
        /// Score-target games playing a mode with its own win (Bubble Pop levels): set true so the backend
        /// pays by <see cref="Tier"/> instead of by the score.
        /// </summary>
        protected bool OwnWin { get; set; }

        /// <summary>
        /// The rule set this round plays, an index into [MiniGame] Variants. Board games get it from the
        /// mode screen; solo games with more than one variant ask on the start screen, before OnStart runs.
        /// </summary>
        protected int Variant { get; private set; }
        protected bool Playing => state == State.Playing && !paused;

        protected int Score
        {
            get => score;
            set
            {
                var next = Mathf.Max(0, value);
                var gained = next > score;
                score = next;
                if (scoreText == null) return;
                scoreText.text = score.ToString("N0");
                if (!gained) return;

                // punch on distinct scoring moments, not on counters that tick up every frame
                if (Time.unscaledTime - lastScoreChange > 0.15f) scorePunch = 1f;
                lastScoreChange = Time.unscaledTime;

                if (beatBest && CrownBest) bestText.text = score.ToString("N0"); // the crown counts up with the run
                if (best > 0 && !beatBest && score > best && state == State.Playing)
                {
                    beatBest = true;
                    bestText.text = CrownBest ? score.ToString("N0") : "New best!";
                    bestText.color = Theme.Coin;
                    Pop("NEW BEST!", new Vector2(0f, 520f), Theme.Coin, 96);
                    Flash(Theme.Coin, 0.25f);
                    Sfx.Play(Cue.Best, 0.8f);
                    Haptics.Medium();
                }
                if (state == State.Playing) CheckTargets();
            }
        }

        /// <summary>Seconds left on the clock. Games may add or subtract (bonus time, penalties).</summary>
        protected float TimeLeft { get; set; }

        /// <summary>Pointer in Field coordinates. Valid whenever a finger or mouse exists.</summary>
        protected Vector2 PointerPos { get; private set; }
        /// <summary>Pointer in screen pixels, for ray casts into a 3D scene.</summary>
        protected Vector2 PointerScreen { get; private set; }
        /// <summary>True on the frame a press begins.</summary>
        protected bool PointerDown { get; private set; }
        /// <summary>True while pressed.</summary>
        protected bool PointerHeld { get; private set; }
        /// <summary>True on the frame a press ends.</summary>
        protected bool PointerUp { get; private set; }
        /// <summary>Where the current (or last) press began.</summary>
        protected Vector2 PointerDownPos { get; private set; }
        /// <summary>One-shot: (-1,0) (1,0) (0,1) (0,-1) on the frame a press first travels 70 units, else zero.</summary>
        protected Vector2Int Swipe { get; private set; }
        /// <summary>True on the frame a press ends without having become a swipe.</summary>
        protected bool Tapped { get; private set; }

        /// <summary>This phone's seat at a board game: 0, except in an online match (where seats match on every phone).</summary>
        protected int MySeat => Mode.play == GameMode.Online ? Mode.localSeat : 0;

        /// <summary>An online match is being played (moves go through <see cref="Tapzy.Contract.MatchLink"/>).</summary>
        protected bool OnlinePlay => Mode.play == GameMode.Online && MatchLink.Active;

        /// <summary>The equipped skin's key for a slot ("red_lacquer"), or null for the game's default look.</summary>
        protected string SkinOf(string slot) => Round.Active ? Round.Skin(slot)?.id : null;

        /// <summary>The equipped skin's main colour for a slot, or null for the default look.</summary>
        protected Color? SkinColour(string slot)
        {
            var s = Round.Active ? Round.Skin(slot) : null;
            return s.HasValue && !string.IsNullOrEmpty(s.Value.colour) ? Theme.Hex(s.Value.colour) : (Color?)null;
        }

        protected float Rand(float min, float max) => min + (float)Rng.NextDouble() * (max - min);
        /// <summary>min inclusive, max exclusive.</summary>
        protected int Rand(int min, int max) => Rng.Next(min, max);

        protected Image Box(Vector2 pos, Vector2 size, Color color, bool rounded = true) => Ui.Box(Field, color, pos, size, null, rounded);
        protected Image Disc(Vector2 pos, float diameter, Color color) => Ui.Disc(Field, color, pos, diameter);
        /// <summary>Where a point of the 3D scene appears, in Field coordinates (for pops, bursts and aim dots).</summary>
        protected Vector2 WorldToField(Camera cam, Vector3 world)
        {
            var screen = cam.WorldToScreenPoint(world);
            RectTransformUtility.ScreenPointToLocalPointInRectangle(Field, screen, null, out var local);
            return local;
        }

        /// <summary>Where a point of the Field appears on screen, in pixels.</summary>
        protected Vector2 FieldToScreen(Vector2 local) => RectTransformUtility.WorldToScreenPoint(null, Field.TransformPoint(local));

        protected Text Label(string text, Vector2 pos, int size, Color color, float width = 900f) =>
            Ui.Label(Field, text, size, color, pos, new Vector2(width, size * 1.4f), bold: true);

        /// <summary>Floating text that drifts up and fades ("+10", "Miss"). <paramref name="life"/> in seconds.</summary>
        protected void Pop(string text, Vector2 pos, Color color, int size = 56, float life = 0.7f)
        {
            var t = Ui.Label(popLayer, text, size, color, pos, new Vector2(Mathf.Max(600f, size * 10f), size * 1.4f), bold: true);
            t.SetScale(0.6f);
            pops.Add(new PopText { text = t, age = 0f, life = Mathf.Max(0.2f, life) });
        }

        /// <summary>Rattles the playfield. Use it for hits, crashes and big clears.</summary>
        protected void Shake(float strength = 22f, float seconds = 0.3f)
        {
            shakeStrength = strength;
            shakeLeft = shakeTime = Mathf.Max(0.01f, seconds);
        }

        /// <summary>
        /// A burst of dots flying out from <paramref name="pos"/> (Field coordinates) and fading: dust,
        /// sparks, juice, fireworks. Cosmetic, so it uses Unity's random and leaves the seeded Rng alone.
        /// </summary>
        /// <param name="gravity">Downward pull in units/s²; 0 for an even burst, ~1500 for falling debris.</param>
        protected void Burst(Vector2 pos, Color color, int count = 12, float speed = 520f, float size = 24f, float life = 0.6f, float gravity = 0f)
        {
            if (fxLayer == null) fxLayer = Ui.Node(Field, "Fx", Vector2.zero, new Vector2(Ui.W, Ui.H));
            fxLayer.SetAsLastSibling();
            for (var i = 0; i < count; i++)
            {
                var angle = (i + Random.value * 0.8f) / count * Mathf.PI * 2f;
                var v = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * speed * Random.Range(0.45f, 1f);
                var dot = Ui.Disc(fxLayer, color, pos, size * Random.Range(0.6f, 1.2f));
                dot.raycastTarget = false;
                sparks.Add(new Spark { image = dot, vel = v, life = life * Random.Range(0.7f, 1.1f), gravity = gravity });
            }
        }

        /// <summary>
        /// Freezes the game for a moment (GDD: 2 to 4 frames on big moments) so a hit lands with weight.
        /// The clock and OnTick stop; effects keep playing.
        /// </summary>
        protected void HitStop(float seconds = 0.05f) => hitStopLeft = Mathf.Max(hitStopLeft, seconds);

        /// <summary>
        /// The combo counter (GDD feedback toolkit): "Combo x3" that grows bigger and shakes harder with
        /// each step. Call it with the new count; <see cref="BreakCombo"/> fades it out quietly.
        /// </summary>
        protected void ShowCombo(int count, string label = "Combo x")
        {
            if (comboText == null)
            {
                comboText = Ui.Label(popLayer, "", 72, Theme.Coin, new Vector2(0f, 560f), new Vector2(900f, 110f), bold: true);
                comboText.raycastTarget = false;
            }
            comboText.text = label + count;
            comboText.color = Color.Lerp(Theme.Coin, Theme.Flame, Mathf.Clamp01((count - 2) / 6f));
            comboStep = Mathf.Min(count, 10);
            comboPunch = 1f;
            comboHold = 1.6f;
            if (count >= 3) Burst(new Vector2(0f, 560f), comboText.color, 8 + count, 640f, 18f, 0.5f); // star burst behind a real streak
        }

        protected void BreakCombo() => comboHold = Mathf.Min(comboHold, 0f);

        /// <summary>A full-screen colour flash that fades out in a fraction of a second.</summary>
        protected void Flash(Color color, float alpha = 0.35f)
        {
            if (flash != null) flash.color = color.Alpha(alpha);
        }

        /// <summary>A match is over: true if the player won. A win is celebrated instead of shaken, and never offers a continue.</summary>
        protected void EndRound(bool won)
        {
            if (state != State.Playing) return;
            Won = won;
            if (!won)
            {
                EndRound();
                return;
            }
            state = State.Ended;
            Flash(Theme.Good, 0.3f);
            if (!IsBoardGame)
            {
                Sfx.Play(Cue.Win, 0.9f);
                Haptics.Strong();
            }
            Finish();
        }

        /// <summary>The player failed or finished. Offers the one continue if allowed, then reports the score.</summary>
        protected void EndRound()
        {
            if (state != State.Playing) return;
            state = State.Ended;
            if (IsBoardGame) { } // board games cheer or sigh on their own banner, a moment before this
            else if (!timeUp)
            {
                // a failure should be felt, a clock running out should not
                Shake();
                Flash(Theme.Bad);
                Sfx.Play(Cue.Fall, 0.8f);
                Haptics.Strong();
            }
            else
            {
                Pop("TIME!", new Vector2(0f, 200f), Theme.Coin, 130);
                Sfx.Play(Cue.Jingle, 0.85f);
                Haptics.Medium();
            }
            if (AllowContinue && !continueUsed && Round.CanOfferContinue) ShowContinue();
            else Finish();
        }

        // ----- round feedback -----

        bool IsBoardGame => GetType().GetCustomAttribute<MiniGameAttribute>()?.Kind == "Board";

        /// <summary>The round is under way: a short "go" so the start is felt.</summary>
        void OnPlayStarted()
        {
            Sfx.Play(Cue.PowerUp, 0.45f, 1.1f);
            Haptics.Light();
            var info = GetType().GetCustomAttribute<MiniGameAttribute>();
            if (info == null || info.Kind != "Board") Pop("GO!", new Vector2(0f, 200f), Theme.Good, 130);
        }

        /// <summary>
        /// Score-target games show the next diamond's score under the live score, filling as it comes
        /// closer. Board games and modes with their own win (Bubble Pop levels) don't have one.
        /// </summary>
        void BuildTargets()
        {
            var info = GetType().GetCustomAttribute<MiniGameAttribute>();
            if (!Round.Active || Round.Target1 <= 0 || OwnWin || (info != null && info.Kind == "Board") || hudRoot == null) return;
            targetRow = new GameObject("NextDiamond", typeof(RectTransform)).GetComponent<RectTransform>();
            targetRow.SetParent(hudRoot, false);
            targetRow.anchorMin = targetRow.anchorMax = Ui.Top;
            targetRow.anchoredPosition = new Vector2(0f, CrownBest ? -280f : -236f);
            targetRow.sizeDelta = new Vector2(620f, 56f);
            Kit.Draw(targetRow, Icon.Diamond, new Vector2(-TargetBarWidth * 0.5f - 40f, 0f), 46f);
            var track = Ui.Box(targetRow, Theme.Inset, Vector2.zero, new Vector2(TargetBarWidth, 18f));
            track.raycastTarget = false;
            targetFill = Ui.Box(targetRow, Theme.Diamond, new Vector2(-TargetBarWidth * 0.5f, 0f), new Vector2(0f, 18f));
            targetFill.rectTransform.pivot = new Vector2(0f, 0.5f);
            targetFill.raycastTarget = false;
            targetText = Ui.Label(targetRow, "", 30, Theme.Diamond, new Vector2(TargetBarWidth * 0.5f + 95f, 0f), new Vector2(170f, 44f), TextAnchor.MiddleLeft, null, true);
            RefreshTargets();
        }

        void CheckTargets()
        {
            if (targetRow == null) return;
            while (targetsHit < 2)
            {
                var next = targetsHit == 0 ? Round.Target1 : Round.Target2;
                if (next <= 0 || score < next) break;
                targetsHit++;
                CelebrateTarget(targetsHit);
            }
            RefreshTargets();
        }

        void RefreshTargets()
        {
            if (targetRow == null) return;
            var next = targetsHit == 0 ? Round.Target1 : targetsHit == 1 ? Round.Target2 : 0;
            if (next <= 0)
            {
                targetFill.SetSize(TargetBarWidth, 18f);
                targetText.text = "Done!";
                return;
            }
            var from = targetsHit == 0 ? 0 : Round.Target1;
            targetFill.SetSize(TargetBarWidth * Mathf.Clamp01((float)(score - from) / Mathf.Max(1, next - from)), 18f);
            targetText.text = next.ToString("N0");
        }

        /// <summary>A diamond target reached mid-run: the app's main reward moment, so it is loud and clear. Cheered as a diamond only when one is really coming.</summary>
        void CelebrateTarget(int n)
        {
            targetPunch = 1f;
            var paying = !continueUsed && Round.DiamondsLeft >= n;
            if (paying)
            {
                Pop("+1 DIAMOND!", new Vector2(0f, 600f), Theme.Diamond, 90);
                Burst(new Vector2(0f, 700f), Theme.Diamond, 18, 760f, 26f, 0.8f);
                Flash(Theme.Diamond, 0.25f);
                Sfx.Play(Cue.PowerUp, 0.85f);
                Sfx.Play(Cue.Glass, 0.7f);
                Haptics.Medium();
            }
            else
            {
                // the target still counts, but today's diamonds for this game are used up (or the run was continued)
                Pop(continueUsed ? "Target reached" : "Target reached · no diamonds left today", new Vector2(0f, 600f), Theme.TextDim, 48);
                Sfx.Play(Cue.Glass, 0.5f);
            }
        }

        // ----- internals -----

        const float SwipeDistance = 70f;
        const float ContinueSeconds = 5f;

        struct PopText { public Text text; public float age, life; }
        /// <summary>A burst dot or a confetti piece. spin: degrees/s; keep: no shrink or drag (confetti).</summary>
        struct Spark { public Image image; public Vector2 vel; public float age, life, gravity, spin; public bool keep; }

        State state = State.Ready;
        bool paused, continueUsed, swiped, pressValid;
        int score;
        Canvas canvas;
        RectTransform popLayer, pauseRect;
        Text scoreText, timeText;
        GameObject overlay;
        readonly List<PopText> pops = new List<PopText>();
        readonly List<Spark> sparks = new List<Spark>();
        RectTransform fxLayer;
        float hitStopLeft;
        Text comboText;
        float comboPunch, comboHold;
        int comboStep;
        bool built;
        string[] soloVariants;

        // feedback
        int best, lastSecond = -1, lastHalf = -1;
        bool beatBest, timeUp;
        float scorePunch, timePunch, lastScoreChange = -1f;
        // the next diamond: a slim bar under the score in score-target games
        RectTransform hudRoot, targetRow;
        Image targetFill;
        Text targetText;
        int targetsHit;
        float targetPunch;
        const float TargetBarWidth = 340f;
        float shakeLeft, shakeTime, shakeStrength, continueLeft;
        Text bestText;
        Image flash;
        Image continueRing;
        Text continueCount;

        void Awake()
        {
            Application.targetFrameRate = 60;
            Seed = Round.Active ? Round.Seed : System.DateTime.UtcNow.Ticks;
            Rng = new System.Random(unchecked((int)(Seed ^ (Seed >> 32))));
            BuildCanvas();
        }

        void Start()
        {
            var info = GetType().GetCustomAttribute<MiniGameAttribute>();
            if (info != null && info.Kind != "Board" && !string.IsNullOrEmpty(info.Variants) && info.Variants.Contains(","))
                soloVariants = info.Variants.Split(',');
            if (soloVariants == null) Build(info != null && info.Kind == "Board" ? Mode.variant : 0);
            ShowStart();
        }

        /// <summary>Builds the round once its variant is known.</summary>
        void Build(int variant)
        {
            if (built) return;
            built = true;
            Variant = variant;
            TimeLeft = TimeLimit;
            OnStart();
            BuildTargets();
            Score = score;
            UpdateClock();
        }

        /// <summary>
        /// A colour over the whole screen but under everything in the Field, starting clear. Use it rather than
        /// a Box in the Field, which is 1920 high and leaves the top and bottom of a taller phone untouched.
        /// </summary>
        protected Image Wash()
        {
            var layer = Ui.Fill(Field.parent, "Wash");
            layer.SetSiblingIndex(Field.GetSiblingIndex());
            var img = layer.gameObject.AddComponent<Image>();
            img.color = Color.clear;
            img.raycastTarget = false;
            return img;
        }

        /// <summary>Changes the backdrop picture, for games whose look depends on a skin or a theme.</summary>
        protected void SetBackdrop(string artName) => Ui.Backdrop(canvas.transform.Find("Background").GetComponent<Image>(), artName);

        void BuildCanvas()
        {
            canvas = Ui.Canvas("GameCanvas", 0);
            var bg = Ui.Fill(canvas.transform, "Background").gameObject.AddComponent<Image>();
            bg.color = Background;
            bg.raycastTarget = false;
            var info = GetType().GetCustomAttribute<MiniGameAttribute>();
            if (World3D)
            {
                bg.color = Color.clear;
                var cam = Camera.main;
                if (cam != null)
                {
                    cam.clearFlags = CameraClearFlags.SolidColor;
                    cam.backgroundColor = Background;
                }
            }
            else if (info != null) Ui.Backdrop(bg, "bg_" + info.Id); // optional per-game backdrop art

            Field = Ui.Node(canvas.transform, "Field", Vector2.zero, new Vector2(Ui.W, Ui.H));
            Field.gameObject.AddComponent<RectMask2D>();
            popLayer = Ui.Node(canvas.transform, "Pops", Vector2.zero, new Vector2(Ui.W, Ui.H));
            flash = Ui.Fill(canvas.transform, "Flash").gameObject.AddComponent<Image>();
            flash.color = Color.clear;
            flash.raycastTarget = false;

            var hud = Ui.Column(canvas.transform, "Hud");
            hudRoot = hud;
            best = Round.Active ? Round.Best : 0; // the score to chase, shown right under the live score
            bestText = Ui.Label(hud, best > 0 ? "Best " + best.ToString("N0") : "", 30, Theme.TextDim, new Vector2(0f, -182f), new Vector2(500f, 40f), anchor: Ui.Top);
            scoreText = Ui.Label(hud, "0", 96, Theme.Text, new Vector2(0f, -110f), new Vector2(500f, 130f), anchor: Ui.Top, bold: true);
            timeText = Ui.Label(hud, "", 64, Theme.Coin, new Vector2(-390f, -110f), new Vector2(260f, 100f), TextAnchor.MiddleLeft, Ui.Top, true);
            var pause = Ui.Btn(hud, "II", Theme.PanelLight, new Vector2(440f, -110f), new Vector2(120f, 120f), TogglePause, Ui.Top, 48);
            pauseRect = (RectTransform)pause.transform;

            if (CrownBest)
            {
                var crown = Ui.Box(hud, Theme.Coin, new Vector2(-460f, -110f), new Vector2(72f, 58f), Ui.Top, false);
                crown.sprite = Shapes.Crown;
                bestText.text = best.ToString("N0");
                bestText.color = Theme.Coin;
                bestText.fontSize = 54;
                bestText.font = Ui.Font;
                bestText.alignment = TextAnchor.MiddleLeft;
                bestText.rectTransform.anchoredPosition = new Vector2(-260f, -110f);
                bestText.rectTransform.sizeDelta = new Vector2(320f, 80f);
                scoreText.fontSize = 150;
                scoreText.rectTransform.anchoredPosition = new Vector2(0f, -170f);
                scoreText.rectTransform.sizeDelta = new Vector2(700f, 190f);
            }

            // board games are won or lost: their points still count for the leaderboard, but a number
            // on screen only distracts, so the HUD keeps just the clock and the pause button
            if (info != null && info.Kind == "Board")
            {
                scoreText.gameObject.SetActive(false);
                bestText.gameObject.SetActive(false);
            }
        }

        void Update()
        {
            var dt = Mathf.Min(Time.deltaTime, 0.05f);
            ReadPointer();
            TickPops(dt);
            TickSparks(dt);
            TickFeedback(dt);
            TickBanners(dt);
            TickToast(dt);

            if (state == State.Playing && !built) Build(0); // started without the start screen (tests, screenshots)
            if (state == State.Ready)
            {
                if (PointerDown && overlay != null && built)
                {
                    CloseOverlay();
                    state = State.Playing;
                    ClearPointer();
                    pressValid = false; // the starting tap is not gameplay input
                    OnPlayStarted();
                }
                return;
            }
            if (state != State.Playing || paused) return;
            if (hitStopLeft > 0f)
            {
                hitStopLeft -= Time.unscaledDeltaTime;
                return;
            }

            Elapsed += dt;
            if (TimeLimit > 0f)
            {
                TimeLeft -= dt;
                if (TimeLeft <= 0f)
                {
                    TimeLeft = 0f;
                    UpdateClock();
                    timeUp = true;
                    OnTimeUp();
                    timeUp = false;
                    return;
                }
                UpdateClock();
            }
            OnTick(dt);
        }

        void UpdateClock()
        {
            if (TimeLimit <= 0f) return;
            var second = Mathf.CeilToInt(TimeLeft);
            timeText.text = second.ToString();
            timeText.color = TimeLeft <= 10f ? Theme.Bad : Theme.Coin;
            // the last ten seconds tick and the clock thumps; the last three tick twice a second, higher
            var half = Mathf.CeilToInt(TimeLeft * 2f);
            if (state == State.Playing && TimeLeft > 0f)
            {
                if (TimeLeft <= 3f && half != lastHalf)
                {
                    var whole = half % 2 == 0;
                    if (whole) timePunch = 1f;
                    Sfx.Play(Cue.Tick, whole ? 0.9f : 0.6f, whole ? 1.3f : 1.15f, false);
                    if (whole) Haptics.Light();
                }
                else if (second != lastSecond && second <= 10 && TimeLeft > 3f)
                {
                    timePunch = 1f;
                    Sfx.Play(Cue.Tick, 0.6f, 1f, false);
                }
            }
            lastSecond = second;
            lastHalf = half;
        }

        void TickFeedback(float dt)
        {
            if (comboText != null)
            {
                comboPunch = Mathf.Max(0f, comboPunch - dt * 4f);
                comboHold -= dt;
                var alpha = Mathf.Clamp01(comboHold < 0f ? 1f + comboHold / 0.4f : 1f);
                comboText.color = comboText.color.Alpha(alpha);
                comboText.SetScale((1f + 0.08f * comboStep) * (1f + 0.35f * comboPunch));
                var jitter = comboPunch * (4f + 2.5f * comboStep); // shakes harder with every step
                comboText.rectTransform.anchoredPosition = new Vector2(0f, 560f) + new Vector2(Random.Range(-jitter, jitter), Random.Range(-jitter, jitter));
            }
            if (scorePunch > 0f)
            {
                scorePunch = Mathf.Max(0f, scorePunch - dt * 6f);
                scoreText.SetScale(1f + 0.28f * scorePunch);
            }
            if (targetRow != null)
            {
                targetPunch = Mathf.Max(0f, targetPunch - dt * 3f);
                targetRow.localScale = Vector3.one * (1f + 0.3f * targetPunch);
            }
            if (timePunch > 0f)
            {
                timePunch = Mathf.Max(0f, timePunch - dt * 5f);
                timeText.SetScale(1f + 0.35f * timePunch);
            }
            if (shakeLeft > 0f)
            {
                // cosmetic only, so it uses Unity's random and leaves the seeded Rng untouched
                shakeLeft -= dt;
                var k = shakeLeft > 0f ? shakeStrength * shakeLeft / shakeTime : 0f;
                Field.anchoredPosition = new Vector2(Random.Range(-k, k), Random.Range(-k, k));
            }
            if (flash.color.a > 0f)
            {
                var c = flash.color;
                c.a = Mathf.Max(0f, c.a - dt * 1.6f);
                flash.color = c;
            }
            if (continueLeft > 0f)
            {
                // the continue offer runs out on its own, like an arcade "continue?" screen
                continueLeft -= dt;
                if (continueLeft <= 0f) Finish();
                else if (continueRing != null)
                {
                    continueRing.fillAmount = continueLeft / ContinueSeconds;
                    var second = Mathf.CeilToInt(continueLeft);
                    if (continueCount.text != second.ToString())
                    {
                        continueCount.text = second.ToString();
                        continueCount.SetScale(1.3f);
                        Sfx.Play(Cue.Tick, 0.6f, 1f, false);
                        Haptics.Tick();
                    }
                    continueCount.SetScale(Mathf.MoveTowards(continueCount.transform.localScale.x, 1f, dt * 2.5f));
                }
            }
        }

        void ReadPointer()
        {
            PointerDown = PointerUp = Tapped = false;
            Swipe = Vector2Int.zero;
            var p = Pointer.current;
            if (p == null)
            {
                PointerHeld = false;
                return;
            }
            Vector2 screen = p.position.ReadValue();
            PointerScreen = screen;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(Field, screen, null, out var local);
            PointerPos = local;

            if (p.press.wasPressedThisFrame)
            {
                // presses on the pause button, or while an overlay is up (other than "tap to start"), are not gameplay
                var onPause = RectTransformUtility.RectangleContainsScreenPoint(pauseRect, screen, null);
                pressValid = !onPause && !paused && (state == State.Playing || state == State.Ready);
                if (pressValid)
                {
                    PointerDown = true;
                    PointerDownPos = local;
                    swiped = false;
                }
            }
            PointerHeld = pressValid && p.press.isPressed;

            if (PointerHeld && !swiped)
            {
                var d = local - PointerDownPos;
                if (d.magnitude >= SwipeDistance)
                {
                    swiped = true;
                    Swipe = Mathf.Abs(d.x) > Mathf.Abs(d.y)
                        ? new Vector2Int(d.x > 0 ? 1 : -1, 0)
                        : new Vector2Int(0, d.y > 0 ? 1 : -1);
                }
            }

            if (p.press.wasReleasedThisFrame && pressValid)
            {
                PointerUp = true;
                Tapped = !swiped;
                pressValid = false;
                PointerHeld = false;
            }
        }

        void ClearPointer()
        {
            PointerDown = PointerHeld = PointerUp = Tapped = false;
            Swipe = Vector2Int.zero;
        }

        void TickPops(float dt)
        {
            for (var i = pops.Count - 1; i >= 0; i--)
            {
                var p = pops[i];
                p.age += dt;
                if (p.age >= p.life)
                {
                    Destroy(p.text.gameObject);
                    pops.RemoveAt(i);
                    continue;
                }
                p.text.rectTransform.anchoredPosition += new Vector2(0f, 220f * dt);
                // pop in past full size, then settle
                p.text.SetScale(p.age < 0.1f
                    ? Mathf.Lerp(0.6f, 1.25f, p.age / 0.1f)
                    : Mathf.Lerp(1.25f, 1f, Mathf.Clamp01((p.age - 0.1f) / 0.12f)));
                var c = p.text.color;
                c.a = Mathf.Clamp01((p.life - p.age) / 0.35f); // stays solid, then fades over its last moment
                p.text.color = c;
                pops[i] = p;
            }
        }

        void TickSparks(float dt)
        {
            for (var i = sparks.Count - 1; i >= 0; i--)
            {
                var p = sparks[i];
                p.age += dt;
                if (p.age >= p.life || p.image == null)
                {
                    if (p.image != null) Destroy(p.image.gameObject);
                    sparks.RemoveAt(i);
                    continue;
                }
                if (!p.keep) p.vel *= 1f - Mathf.Min(1f, 2.5f * dt); // air drag, so bursts slow down instead of flying off
                p.vel.y -= p.gravity * dt;
                if (p.keep) p.vel.y = Mathf.Max(p.vel.y, -520f); // paper flutters down at a steady speed
                p.image.rectTransform.anchoredPosition += p.vel * dt;
                var k = p.age / p.life;
                if (p.spin != 0f) p.image.transform.localEulerAngles += new Vector3(0f, 0f, p.spin * dt);
                if (p.keep) p.image.color = p.image.color.Alpha(Mathf.Clamp01((p.life - p.age) / 0.4f));
                else
                {
                    p.image.color = p.image.color.Alpha(1f - k * k);
                    p.image.SetScale(1f - 0.5f * k);
                }
                sparks[i] = p;
            }
        }

        // ----- overlays -----

        RectTransform OpenOverlay(float dim)
        {
            CloseOverlay();
            var root = Ui.Fill(canvas.transform, "Overlay");
            overlay = root.gameObject;
            Ui.Dim(root, dim);
            return root;
        }

        void CloseOverlay()
        {
            if (overlay != null) Destroy(overlay);
            overlay = null;
        }

        void ShowStart()
        {
            var root = OpenOverlay(0.6f);
            var info = GetType().GetCustomAttribute<MiniGameAttribute>();
            Ui.Label(root, info != null ? info.Title : name, 110, Theme.Text, new Vector2(0f, 220f), new Vector2(1000f, 160f), bold: true);
            if (!string.IsNullOrEmpty(Hint))
                Ui.Label(root, Hint, 54, Theme.TextDim, new Vector2(0f, 80f), new Vector2(960f, 80f));
            if (!built && soloVariants != null)
            {
                // solo games with two modes ask which one before the round is built
                var key = "tapzy_variant_" + (info != null ? info.Id : name);
                var last = Mathf.Clamp(PlayerPrefs.GetInt(key, 0), 0, soloVariants.Length - 1);
                for (var i = 0; i < soloVariants.Length; i++)
                {
                    var index = i;
                    var b = Ui.Btn(root, soloVariants[i], i == last ? Theme.Primary : Theme.PanelLight,
                        new Vector2(0f, -120f - i * 180f), new Vector2(620f, 150f), () =>
                        {
                            PlayerPrefs.SetInt(key, index);
                            Build(index);
                            CloseOverlay();
                            ClearPointer();
                            pressValid = false;
                            state = State.Playing;
                            OnPlayStarted();
                        });
                    if (i == last) b.gameObject.AddComponent<Pulse>();
                }
                return;
            }
            Ui.Label(root, "Tap to start", 60, Theme.Coin, new Vector2(0f, -160f), new Vector2(900f, 90f), bold: true);
        }

        void TogglePause()
        {
            if (state != State.Playing) return;
            if (paused)
            {
                paused = false;
                Music.Duck(false);
                CloseOverlay();
                return;
            }
            paused = true;
            Music.Duck(true);
            ClearPointer();
            var root = OpenOverlay(0.85f);
            Ui.Label(root, "Paused", 100, Theme.Text, new Vector2(0f, 260f), new Vector2(900f, 140f), bold: true);
            Ui.Btn(root, "Resume", Theme.Primary, new Vector2(0f, 20f), new Vector2(560f, 150f), TogglePause);
            Ui.Btn(root, Sfx.Enabled ? "Sound: On" : "Sound: Off", Theme.PanelLight, new Vector2(0f, -160f), new Vector2(560f, 130f), () =>
            {
                Sfx.Enabled = !Sfx.Enabled;
                paused = false;
                TogglePause(); // rebuild with the new label
            });
            Ui.Btn(root, Music.Enabled ? "Music: On" : "Music: Off", Theme.PanelLight, new Vector2(0f, -320f), new Vector2(560f, 130f), () =>
            {
                Music.Enabled = !Music.Enabled;
                paused = false;
                TogglePause();
            });
            Ui.Btn(root, Haptics.Enabled ? "Vibration: On" : "Vibration: Off", Theme.PanelLight, new Vector2(0f, -480f), new Vector2(560f, 130f), () =>
            {
                Haptics.Enabled = !Haptics.Enabled;
                if (Haptics.Enabled) Haptics.Medium();
                paused = false;
                TogglePause();
            });
            Ui.Btn(root, "Quit", Theme.Bad, new Vector2(0f, -640f), new Vector2(560f, 130f), Quit);
        }

        void OnApplicationPause(bool pausing)
        {
            if (pausing && state == State.Playing && !paused) TogglePause();
        }

        void ShowContinue()
        {
            var root = OpenOverlay(0.85f);
            Sfx.Play(Cue.Whoosh, 0.5f, 0.6f); // a soft whoomp as the screen drops in
            Music.Duck(true);
            Haptics.Strong();
            Ui.Label(root, "Game Over", 110, Theme.Text, new Vector2(0f, 500f), new Vector2(900f, 150f), bold: true);
            Ui.Label(root, "Score " + score.ToString("N0"), 60, Theme.TextDim, new Vector2(0f, 390f), new Vector2(900f, 80f));
            // say exactly what the continue is worth right now
            Ui.Label(root, ContinueTease(), 48, Theme.Coin, new Vector2(0f, 300f), new Vector2(980f, 66f), bold: true);

            // the countdown: a ring that empties around the seconds left
            Kit.Ring(root, Theme.PanelLight, new Vector2(0f, 60f), 300f);
            continueRing = Kit.Ring(root, Theme.Good, new Vector2(0f, 60f), 300f);
            continueRing.type = Image.Type.Filled;
            continueRing.fillMethod = Image.FillMethod.Radial360;
            continueRing.fillOrigin = (int)Image.Origin360.Top;
            continueRing.fillClockwise = false;
            continueCount = Ui.Label(root, Mathf.CeilToInt(ContinueSeconds).ToString(), 150, Theme.Text, new Vector2(0f, 60f), new Vector2(260f, 200f), bold: true);

            var watch = Ui.Btn(root, "", Theme.Good, new Vector2(0f, -220f), new Vector2(620f, 170f), () =>
            {
                continueLeft = 0f;
                CloseOverlay();
                Round.RequestContinue(watched =>
                {
                    if (!watched)
                    {
                        Finish();
                        return;
                    }
                    continueUsed = true;
                    Music.Duck(false);
                    OnContinue();
                    ClearPointer();
                    pressValid = false;
                    state = State.Playing;
                    Pop("GO!", new Vector2(0f, 200f), Theme.Good, 120);
                    Flash(Theme.Good, 0.25f);
                    Sfx.Great();
                });
            });
            watch.gameObject.AddComponent<Pulse>();
            // a small "video" badge, then the word, so it reads as "watch an ad to revive"
            var badge = Ui.Box(watch.transform, Theme.Good.Shade(0.55f), new Vector2(-170f, 6f), new Vector2(100f, 80f));
            Kit.Draw(badge.transform, Icon.Play, new Vector2(4f, 0f), 54f, Color.white);
            Ui.Label(watch.transform, "Revive", 72, Theme.Text, new Vector2(60f, 6f), new Vector2(360f, 110f), bold: true);

            var skip = Ui.Label(root, "No thanks", 48, Theme.TextDim, new Vector2(0f, -420f), new Vector2(500f, 100f), bold: true);
            skip.raycastTarget = true;
            Kit.Tap(skip.transform, Finish);
            continueLeft = ContinueSeconds;
        }

        string ContinueTease()
        {
            if (best > 0 && score > best) return "New best run! Keep it alive";
            if (best > 0 && score * 2 >= best) return "Only " + (best - score + 1).ToString("N0") + " to beat your best!";
            return "One free revive this round";
        }

        void Finish()
        {
            continueLeft = 0f;
            CloseOverlay();
            state = State.Ended;
            if (Round.Active)
            {
                // a continue is a gameplay item, so the round pays coins only (ground rule 7)
                Round.Report(new GameResult
                {
                    score = score, duration = Elapsed, won = Won || Tier > 0, tier = Tier, usedItem = continueUsed, ownWin = OwnWin,
                    placement = Won ? 1 : 0
                });
                return;
            }
            // running the scene on its own, without the hub
            var root = OpenOverlay(0.85f);
            var info = GetType().GetCustomAttribute<MiniGameAttribute>();
            if (info != null && info.Kind == "Board")
                Ui.Label(root, Won ? "You won!" : "Game over", 130, Won ? Theme.Coin : Theme.Text, new Vector2(0f, 180f), new Vector2(1000f, 200f), bold: true);
            else
            {
                Ui.Label(root, "Score", 60, Theme.TextDim, new Vector2(0f, 260f), new Vector2(900f, 80f));
                Ui.Label(root, score.ToString("N0"), 150, Theme.Text, new Vector2(0f, 130f), new Vector2(1000f, 200f), bold: true);
            }
            Ui.Btn(root, "Play again", Theme.Primary, new Vector2(0f, -120f), new Vector2(560f, 150f), Reload);
        }

        void Quit()
        {
            if (Round.Active) Round.Abandon();
            else Reload();
        }

        static void Reload() => SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
    }
}
