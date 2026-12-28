using System.Reflection;
using Tapzy.UI;
using UnityEngine;
using UnityEngine.UI;

namespace Tapzy.GameKit
{
    /// <summary>What the teaching hand does over the game.</summary>
    public enum HandMove
    {
        /// <summary>Presses one spot.</summary>
        Tap,
        /// <summary>Presses, pulls to another spot, holds, lets go.</summary>
        Drag,
        /// <summary>A quick stroke through.</summary>
        Swipe
    }

    /// <summary>One thing to show a new player: the hand's move (Field coordinates) and a line of words.</summary>
    public struct Lesson
    {
        public HandMove move;
        public Vector2 from, to;
        public string line;
        /// <summary>Where the words sit, clear of the hand and of what it points at.</summary>
        public Vector2 at;
        /// <summary>Which of the game's <see cref="MiniGameBase.Lessons"/> this is, from 0.</summary>
        public int step;
    }

    /// <summary>
    /// A hand that shows new players what to do. It appears when the player could act but has not, and steps aside the moment
    /// they touch the screen. Once they have done it twice it never comes back in that game.
    /// </summary>
    public abstract partial class MiniGameBase
    {
        const int LessonsNeeded = 2;
        const float HandSize = 210f, HandWait = 0.7f;
        // the fingertip inside the picture, so the hand turns and presses about it
        static readonly Vector2 FingerTip = new Vector2(0.406f, 0.93f);

        /// <summary>
        /// A game's lesson for this very moment, or false while there is nothing for the player to do. Asked every frame until
        /// the player has <see cref="Learned"/> it, so the spots may move and the lesson may change with the turn.
        /// </summary>
        protected virtual bool Teach(out Lesson lesson)
        {
            lesson = default;
            return false;
        }

        /// <summary>How many different things the game teaches; each is learned on its own.</summary>
        protected virtual int Lessons => 1;

        /// <summary>The player did what lesson <paramref name="step"/> shows.</summary>
        protected void Learned(int step = 0)
        {
            handIdle = -0.8f; // enough of a pause for what they did to play out
            LoadTaught();
            if (taught[step] >= LessonsNeeded) return;
            taught[step]++;
            PlayerPrefs.SetInt(TaughtKey(step), taught[step]);
        }

        /// <summary>True once the player needs no more of this lesson.</summary>
        protected bool Knows(int step)
        {
            LoadTaught();
            return taught[step] >= LessonsNeeded;
        }

        void LoadTaught()
        {
            if (taught != null) return;
            taught = new int[Lessons];
            for (var i = 0; i < taught.Length; i++) taught[i] = PlayerPrefs.GetInt(TaughtKey(i), 0);
        }

        /// <summary>True until the player has shown they know everything the game teaches.</summary>
        bool Learning
        {
            get
            {
                foreach (var times in taught)
                    if (times < LessonsNeeded) return true;
                return false;
            }
        }

        RectTransform coach, hand, coachLine;
        Image handImage, ripple, stroke;
        CanvasGroup coachFade;
        Text coachText;
        string coachWords;
        float handIdle, handAge;
        int[] taught; // how often the player has done each lesson

        string TaughtKey(int step)
        {
            var info = GetType().GetCustomAttribute<MiniGameAttribute>();
            return "tapzy_taught_" + (info != null ? info.Id : name) + (step > 0 ? "_" + step : "");
        }

        void TickCoach(float dt)
        {
            LoadTaught();
            Lesson lesson = default;
            var can = state == State.Playing && !paused && !PointerHeld && !Talking && Learning && Teach(out lesson) && taught[lesson.step] < LessonsNeeded;
            handIdle = can ? handIdle + dt : Mathf.Min(handIdle, 0f);
            var on = can && handIdle > HandWait;
            if (!on)
            {
                if (coach == null || !coach.gameObject.activeSelf) return;
                coachFade.alpha -= dt * 8f;
                if (coachFade.alpha <= 0f) coach.Show(false);
                return;
            }
            if (coach == null) BuildCoach();
            if (!coach.gameObject.activeSelf)
            {
                coach.Show(true);
                coachFade.alpha = 0f;
                handAge = 0f;
            }
            coachFade.alpha = Mathf.Min(1f, coachFade.alpha + dt * 6f);
            if (coachWords != lesson.line)
            {
                coachWords = lesson.line;
                coachText.text = lesson.line;
                var width = Mathf.Min(1000f, Ui.WidthOf(coachText) + 90f);
                coachLine.sizeDelta = new Vector2(width, 88f);
                coachText.SetSize(width - 60f, 80f);
            }
            coachLine.anchoredPosition = lesson.at;
            MoveHand(lesson, dt);
        }

        void MoveHand(Lesson lesson, float dt)
        {
            handAge += dt;
            float appear = 0.25f, press = 0.18f, travel = lesson.move == HandMove.Tap ? 0f : lesson.move == HandMove.Swipe ? 0.32f : 0.85f,
                hold = lesson.move == HandMove.Drag ? 0.3f : 0.08f, release = 0.4f;
            var length = appear + press + travel + hold + release;
            var t = handAge % length;
            var moved = travel <= 0f ? 1f : Mathf.SmoothStep(0f, 1f, (t - appear - press) / travel);
            var at = Vector2.Lerp(lesson.from, lesson.to, lesson.move == HandMove.Tap ? 0f : moved);
            var down = Mathf.Clamp01((t - appear) / press) * (1f - Mathf.Clamp01((t - length + release) / 0.15f));
            var left = Mathf.Clamp01((t - length + 0.2f) / 0.2f);
            hand.anchoredPosition = at;
            // near the right edge the hand comes in from the left, so it stays on the screen
            var flip = Mathf.Max(lesson.from.x, lesson.to.x) > 360f ? -1f : 1f;
            var size = Mathf.Lerp(1.12f, 0.92f, down);
            hand.localScale = new Vector3(size * flip, size, 1f);
            hand.localEulerAngles = new Vector3(0f, 0f, 16f * flip);
            handImage.color = Color.white.Alpha(Mathf.Clamp01(t / appear) * (1f - left));

            // a ring spreads from the fingertip as it touches down
            var wave = Mathf.Clamp01((t - appear - press * 0.6f) / 0.45f);
            ripple.SetPos(lesson.from);
            ripple.SetScale(0.3f + 0.9f * wave);
            ripple.color = Color.white.Alpha(wave <= 0f ? 0f : 0.85f * (1f - wave));

            // and a pale line follows it along
            var d = at - lesson.from;
            stroke.Show(lesson.move != HandMove.Tap && d.magnitude > 4f);
            stroke.SetPos(lesson.from + d * 0.5f);
            stroke.SetSize(d.magnitude + 26f, 26f);
            stroke.SetRot(Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg);
            stroke.color = Color.white.Alpha(0.45f * (1f - left));
        }

        /// <summary>Out of the way at once, for a menu.</summary>
        void HideCoach()
        {
            if (coach != null) coach.Show(false);
            handIdle = 0f;
        }

        void BuildCoach()
        {
            coach = Ui.Node(canvas.transform, "Coach", Vector2.zero, new Vector2(Ui.W, Ui.H));
            coach.SetSiblingIndex(popLayer.GetSiblingIndex()); // over the game, under its messages and the pause button
            coachFade = coach.gameObject.AddComponent<CanvasGroup>();
            coachFade.blocksRaycasts = false;
            stroke = Kit.Shape(coach, Color.white, Vector2.zero, new Vector2(26f, 26f), 13f);
            ripple = Kit.Ring(coach, Color.white, Vector2.zero, 170f);
            var plate = Kit.Plate(coach, Theme.Inset, Vector2.zero, new Vector2(400f, 88f), 999f, null, 0f, false);
            coachLine = plate.rectTransform;
            coachText = Kit.Strong(coachLine, "", 42, Theme.Text, new Vector2(0f, 2f), new Vector2(940f, 80f), TextAnchor.MiddleCenter);
            coachText.horizontalOverflow = HorizontalWrapMode.Overflow;
            handImage = Ui.Box(coach, Color.white, Vector2.zero, new Vector2(HandSize, HandSize), null, false);
            handImage.name = "Hand";
            handImage.sprite = Art.Get("ip_hand");
            handImage.enabled = handImage.sprite != null;
            hand = handImage.rectTransform;
            hand.pivot = FingerTip;
            foreach (var g in coach.GetComponentsInChildren<Graphic>(true)) g.raycastTarget = false;
            coach.Show(false);
        }
    }
}
