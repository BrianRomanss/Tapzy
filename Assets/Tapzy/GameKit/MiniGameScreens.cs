using System.Reflection;
using Tapzy.Contract;
using Tapzy.UI;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Tapzy.GameKit
{
    /// <summary>
    /// The screens every game shares, built from the hub's own cards, buttons and switches: the start screen (solo games)
    /// or the VS intro with everyone's face (board games), the pause menu, the revive offer and the end.
    /// </summary>
    public abstract partial class MiniGameBase
    {
        // ----- overlays -----

        RectTransform OpenOverlay(float dim)
        {
            CloseOverlay();
            HideCoach();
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

        /// <summary>The game's name without the app's in front: "Carrom", not "Tapzy Carrom".</summary>
        string Title
        {
            get
            {
                var info = GetType().GetCustomAttribute<MiniGameAttribute>();
                var title = info != null ? info.Title : name;
                return title.StartsWith("Tapzy ") ? title.Substring(6) : title;
            }
        }

        void ShowStart()
        {
            if (IsBoardGame && seatNames != null && seatNames.Length > 1)
            {
                ShowIntro();
                return;
            }
            var root = OpenOverlay(0.72f);
            if (!built && DrawStart(root)) return;
            var info = GetType().GetCustomAttribute<MiniGameAttribute>();
            var hero = Art.Get("hero_" + (info != null ? info.Id : ""));
            if (hero != null)
            {
                var rays = Ui.Box(root, Color.white.Alpha(0.22f), new Vector2(0f, 430f), new Vector2(980f, 980f), null, false);
                rays.sprite = Plates.Burst;
                rays.raycastTarget = false;
                var pic = Ui.Box(root, Color.white, new Vector2(0f, 430f), new Vector2(470f, 470f), null, false);
                pic.sprite = hero;
                pic.preserveAspect = true;
                pic.raycastTarget = false;
                pic.gameObject.AddComponent<Bob>();
            }
            Ui.FitLine(Ui.Label(root, Title, 120, Theme.Text, new Vector2(0f, 90f), new Vector2(1000f, 170f), bold: true), 60);
            if (!string.IsNullOrEmpty(Hint))
                Ui.FitLine(Kit.Strong(root, Hint, 50, Theme.Text, new Vector2(0f, -20f), new Vector2(960f, 76f), TextAnchor.MiddleCenter), 30);
            if (!built && soloVariants != null)
            {
                // solo games with two modes ask which one before the round is built
                var last = Mathf.Clamp(PlayerPrefs.GetInt(VariantKey, 0), 0, soloVariants.Length - 1);
                for (var i = 0; i < soloVariants.Length; i++)
                {
                    var index = i;
                    var b = Kit.Btn(root, soloVariants[i], i == last ? Theme.Good : Theme.Panel, new Vector2(0f, -190f - i * 176f), new Vector2(640f, 150f), () => StartRound(index), null, 64);
                    if (i == last) b.gameObject.AddComponent<Pulse>().amount = 0.025f;
                }
                return;
            }
            // a tap anywhere starts the round; this only says so
            var tap = Kit.Plate(root, Theme.Good, new Vector2(0f, -200f), new Vector2(640f, 150f), 40f, null, Kit.Edge);
            tap.raycastTarget = false;
            Ui.Label(tap.transform, "Tap to start", 64, Theme.Text, new Vector2(0f, 6f), new Vector2(600f, 110f), bold: true);
            tap.gameObject.AddComponent<Pulse>().amount = 0.025f;
        }

        string VariantKey => "tapzy_variant_" + (GetType().GetCustomAttribute<MiniGameAttribute>()?.Id ?? name);

        /// <summary>
        /// A solo game with modes can draw its own way in instead of the usual start screen (Bubble Pop's level map): it fills
        /// root, returns true, and calls <see cref="StartRound"/> once the player has picked, or <see cref="Quit"/>.
        /// </summary>
        protected virtual bool DrawStart(RectTransform root) => false;

        /// <summary>From a start screen that asks something: builds the round in the chosen mode and starts it.</summary>
        protected void StartRound(int variant)
        {
            PlayerPrefs.SetInt(VariantKey, variant);
            Build(variant);
            BeginPlay();
        }

        /// <summary>From the start screen or the VS intro into the round.</summary>
        void BeginPlay()
        {
            CloseOverlay();
            introSides.Clear();
            introAge = -1f;
            state = State.Playing;
            ClearPointer();
            pressValid = false; // the starting tap is not gameplay input
            OnPlayStarted();
        }

        // ----- who is playing -----

        /// <summary>The two sides of a two-player table in the VS intro: this phone's player blue, the other red.</summary>
        protected static readonly Color[] SideColours = { Theme.Hex("2F9BEF"), Theme.Hex("F0525F") };

        string[] seatNames;
        Color[] seatColours;
        Sprite[] seatFaces;

        /// <summary>Board games: who sits where, called from OnStart. It gives everyone a face and builds the VS intro.</summary>
        protected void SetSeats(string[] names, Color[] colours)
        {
            seatNames = names;
            seatColours = colours;
            seatFaces = new Sprite[names.Length];
            var used = new System.Collections.Generic.HashSet<int>();
            for (var i = 0; i < names.Length; i++)
            {
                // this phone's player first: they keep the face they have in the hub, and nobody else gets it
                var seat = i == 0 ? MySeat : i <= MySeat ? i - 1 : i;
                var face = Faces.IndexFor(NameOf(seat));
                while (!used.Add(face)) face = (face + 1) % Faces.Count;
                seatFaces[seat] = Faces.Get(face);
            }
        }

        bool IsMe(int seat) => seat == MySeat && Mode.play != GameMode.PassAndPlay;

        /// <summary>A seat's own name: the player's profile name for this phone's player, a bot's without "(CPU)".</summary>
        string NameOf(int seat) => IsMe(seat) ? (string.IsNullOrEmpty(Round.PlayerName) ? "You" : Round.PlayerName) : seatNames[seat].Replace(" (CPU)", "");

        /// <summary>A seat's face in its round frame.</summary>
        protected Image SeatFace(Transform parent, int seat, Vector2 pos, float size)
        {
            var img = Ui.Disc(parent, Color.white, pos, size);
            img.name = "Face " + seat;
            img.raycastTarget = false;
            if (seatFaces != null && seat < seatFaces.Length && seatFaces[seat] != null) img.sprite = seatFaces[seat];
            else img.color = seatColours != null && seat < seatColours.Length ? seatColours[seat] : Theme.Accent;
            return img;
        }

        // ----- the VS intro -----

        const float IntroSeconds = 2.7f, IntroOut = 0.25f;

        struct IntroSide { public RectTransform node; public Vector2 home; public float from; }

        readonly System.Collections.Generic.List<IntroSide> introSides = new System.Collections.Generic.List<IntroSide>();
        RectTransform introVs;
        CanvasGroup introFade;
        float introAge = -1f;
        bool introHit;

        /// <summary>Everyone at the table slides in with their face and name round a big VS. It moves on by itself; a tap skips it.</summary>
        void ShowIntro()
        {
            var n = seatNames.Length;
            var root = OpenOverlay(n == 2 ? 0.82f : 0.9f);
            introFade = root.gameObject.AddComponent<CanvasGroup>();
            introSides.Clear();
            introHit = false;
            introAge = 0f;
            // the same corners the players have on a board: this phone's player at the bottom left
            var spots = n == 2 ? new[] { new Vector2(-270f, 60f), new Vector2(270f, 60f) }
                : n == 3 ? new[] { new Vector2(0f, -235f), new Vector2(-270f, 290f), new Vector2(270f, 290f) }
                : new[] { new Vector2(-270f, -170f), new Vector2(-270f, 290f), new Vector2(270f, 290f), new Vector2(270f, -170f) };
            var size = n == 2 ? 300f : 230f;
            Ui.FitLine(Ui.Label(root, Title, 100, Theme.Text, new Vector2(0f, n == 2 ? 480f : 600f), new Vector2(1000f, 150f), bold: true), 60);
            for (var i = 0; i < n; i++)
            {
                var seat = (MySeat + i) % n;
                var spot = spots[i];
                var node = Ui.Node(root, "Side " + seat, spot, new Vector2(size + 200f, size + 200f));
                var glow = Ui.Box(node, seatColours[seat].Alpha(0.7f), new Vector2(0f, 40f), Vector2.one * size * 1.7f, null, false);
                glow.sprite = Plates.Glow;
                glow.raycastTarget = false;
                Kit.Dot(node, Theme.Outline, new Vector2(0f, 40f), size + 44f);
                Kit.Dot(node, seatColours[seat], new Vector2(0f, 40f), size + 30f);
                SeatFace(node, seat, new Vector2(0f, 40f), size);
                Ui.FitLine(Ui.Label(node, NameOf(seat), 60, Theme.Text, new Vector2(0f, -size * 0.5f - 28f), new Vector2(500f, 90f), bold: true), 30);
                var tag = IsMe(seat) ? "You" : seatNames[seat].EndsWith(" (CPU)") ? BotTag() : null;
                if (tag != null)
                {
                    var pill = Kit.Plate(node, IsMe(seat) ? Theme.Good : Theme.Inset, new Vector2(0f, -size * 0.5f - 98f), new Vector2(tag.Length * 19f + 60f, 54f), 999f, null, 0f, false);
                    pill.raycastTarget = false;
                    Kit.Strong(pill.transform, tag, 32, Theme.Text, new Vector2(0f, 1f), new Vector2(360f, 46f), TextAnchor.MiddleCenter);
                }
                introSides.Add(new IntroSide { node = node, home = spot, from = spot.x < 0f ? -900f : 900f });
                node.anchoredPosition = new Vector2(spot.x + (spot.x < 0f ? -900f : 900f), spot.y);
            }
            introVs = Ui.Node(root, "VS", new Vector2(0f, 100f), new Vector2(300f, 220f));
            var burst = Ui.Box(introVs, Theme.Coin.Alpha(0.8f), Vector2.zero, new Vector2(420f, 420f), null, false);
            burst.sprite = Plates.Burst;
            burst.raycastTarget = false;
            Ui.Label(introVs, "VS", 170, Theme.Coin, Vector2.zero, new Vector2(400f, 230f), bold: true);
            introVs.localScale = Vector3.zero;
            if (!string.IsNullOrEmpty(Hint))
                Ui.FitLine(Kit.Strong(root, Hint, 44, Theme.Text, new Vector2(0f, n == 2 ? -330f : -520f), new Vector2(980f, 70f), TextAnchor.MiddleCenter), 28);
            Sfx.Play(Cue.Whoosh, 0.5f, 0.9f);
        }

        string BotTag()
        {
            var info = GetType().GetCustomAttribute<MiniGameAttribute>();
            return Mode.play == GameMode.Bot && info != null && info.BotLevels ? "CPU · " + Mode.level : "CPU";
        }

        /// <summary>Skips to the end of the intro.</summary>
        void LeaveIntro() => introAge = Mathf.Max(introAge, IntroSeconds - IntroOut);

        void TickIntro(float dt)
        {
            introAge += dt;
            var left = Mathf.Clamp01((introAge - (IntroSeconds - IntroOut)) / IntroOut);
            for (var i = 0; i < introSides.Count; i++)
            {
                // slides in one after the other, a little past its place, and leaves the way it came
                var side = introSides[i];
                var t = Mathf.Clamp01((introAge - 0.09f * i) / 0.38f) - 1f;
                var into = 1f + 2.4f * t * t * t + 1.4f * t * t;
                side.node.anchoredPosition = side.home + new Vector2(side.from * (1f - into + left * left), 0f);
            }
            if (!introHit && introAge > 0.45f)
            {
                introHit = true;
                Sfx.Play(Cue.Thunk, 0.8f, 0.8f);
                Haptics.Strong();
            }
            var pop = Mathf.Clamp01((introAge - 0.45f) / 0.2f);
            introVs.localScale = Vector3.one * (pop <= 0f ? 0f : Mathf.Lerp(2.2f, 1f, pop * pop) * (1f + 0.03f * Mathf.Sin(introAge * 7f)) * (1f - left));
            introFade.alpha = 1f - left;
            if (introAge >= IntroSeconds) BeginPlay();
        }

        // ----- pause -----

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
            var root = OpenOverlay(0.78f);
            var card = Kit.Card(root, Vector2.zero, new Vector2(860f, 1010f)).transform;
            Ui.Label(card, "Paused", 100, Theme.Text, new Vector2(0f, 405f), new Vector2(800f, 150f), bold: true);
            Kit.Btn(card, "Resume", Theme.Good, new Vector2(0f, 245f), new Vector2(740f, 150f), TogglePause, null, 66);
            var box = Kit.Shape(card, Theme.Inset, new Vector2(0f, -40f), new Vector2(740f, 372f), 34f).transform;
            var size = new Vector2(720f, 112f);
            Switch.Row(box, Icon.Sound, "Sound", Sfx.Enabled, new Vector2(0f, 120f), size, w => Sfx.Enabled = w.On);
            Switch.Row(box, Icon.Music, "Music", Music.Enabled, new Vector2(0f, 0f), size, w =>
            {
                Music.Enabled = w.On;
                Music.Duck(true);
            });
            Switch.Row(box, Icon.Vibrate, "Vibration", Haptics.Enabled, new Vector2(0f, -120f), size, w =>
            {
                Haptics.Enabled = w.On;
                if (w.On) Haptics.Medium();
            });
            Kit.Btn(card, "Quit", Theme.Bad, new Vector2(0f, -360f), new Vector2(740f, 130f), Quit, null, 56);
        }

        void OnApplicationPause(bool pausing)
        {
            if (pausing && state == State.Playing && !paused) TogglePause();
        }

        // ----- revive -----

        void ShowContinue()
        {
            var root = OpenOverlay(0.8f);
            Sfx.Play(Cue.Whoosh, 0.5f, 0.6f); // a soft whoomp as the screen drops in
            Music.Duck(true);
            Haptics.Strong();
            var card = Kit.Card(root, new Vector2(0f, 20f), new Vector2(900f, 1120f)).transform;
            Ui.Label(card, "Game over", 100, Theme.Text, new Vector2(0f, 460f), new Vector2(840f, 150f), bold: true);
            Kit.Strong(card, "Score " + score.ToString("N0"), 54, Theme.TextDim, new Vector2(0f, 362f), new Vector2(840f, 76f), TextAnchor.MiddleCenter);
            // say exactly what the continue is worth right now
            Ui.FitLine(Kit.Strong(card, ContinueTease(), 44, Theme.Coin, new Vector2(0f, 285f), new Vector2(840f, 66f), TextAnchor.MiddleCenter), 28);

            // the countdown: a ring that empties around the seconds left
            var at = new Vector2(0f, 75f);
            Kit.Dot(card, Theme.Outline, at, 320f);
            Kit.Dot(card, Theme.Inset, at, 304f);
            continueRing = Kit.Ring(card, Theme.Good, at, 300f);
            continueRing.type = Image.Type.Filled;
            continueRing.fillMethod = Image.FillMethod.Radial360;
            continueRing.fillOrigin = (int)Image.Origin360.Top;
            continueRing.fillClockwise = false;
            continueCount = Ui.Label(card, Mathf.CeilToInt(ContinueSeconds).ToString(), 150, Theme.Text, at, new Vector2(260f, 200f), bold: true);

            // the "video" sign says it means watching an ad
            var watch = Kit.IconLabelBtn(card, "Revive", Icon.Play, Theme.Good, new Vector2(0f, -235f), new Vector2(740f, 180f), () =>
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
                    Say("GO!", new Vector2(0f, 200f), Theme.Good, 130);
                    Flash(Theme.Good, 0.25f);
                    Sfx.Great();
                });
            }, null, 80);
            watch.gameObject.AddComponent<Pulse>().amount = 0.025f;
            Kit.Strong(card, "Watch a short ad", 34, Theme.TextDim, new Vector2(0f, -358f), new Vector2(700f, 50f), TextAnchor.MiddleCenter);
            Kit.Btn(card, "No thanks", Theme.Inset, new Vector2(0f, -455f), new Vector2(420f, 104f), Finish, null, 44);
            continueLeft = ContinueSeconds;
        }

        string ContinueTease()
        {
            if (best > 0 && score > best) return "New best run! Keep it alive";
            if (best > 0 && score * 2 >= best) return "Only " + (best - score + 1).ToString("N0") + " to beat your best!";
            return "One free revive this round";
        }

        // ----- the end -----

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
            if (IsBoardGame)
                Ui.Label(root, Won ? "You won!" : "Game over", 130, Won ? Theme.Coin : Theme.Text, new Vector2(0f, 180f), new Vector2(1000f, 200f), bold: true);
            else
            {
                Ui.Label(root, "Score", 60, Theme.TextDim, new Vector2(0f, 260f), new Vector2(900f, 80f));
                Ui.Label(root, score.ToString("N0"), 150, Theme.Text, new Vector2(0f, 130f), new Vector2(1000f, 200f), bold: true);
            }
            Ui.Btn(root, "Play again", Theme.Primary, new Vector2(0f, -120f), new Vector2(560f, 150f), Reload);
        }

        /// <summary>Back to the hub without a result.</summary>
        protected void Quit()
        {
            if (Round.Active) Round.Abandon();
            else Reload();
        }

        static void Reload() => SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
    }
}
