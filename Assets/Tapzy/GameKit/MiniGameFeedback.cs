using System.Collections.Generic;
using Tapzy.UI;
using UnityEngine;
using UnityEngine.UI;

namespace Tapzy.GameKit
{
    /// <summary>The look and sound of a <see cref="MiniGameBase.Banner"/>.</summary>
    public enum BannerKind
    {
        /// <summary>Red ribbon, gold letters, tilted: "COMBO SHOT!", "COMBO 6".</summary>
        Combo,
        /// <summary>Blue strip, white letters: "You are Stripes!", "Level 3".</summary>
        Info,
        /// <summary>Dark strip with a small line under it: "Foul", "Potting the striker is a foul".</summary>
        Foul,
        /// <summary>Dark strip, big gold letters and confetti: "YOU WIN!".</summary>
        Win,
        /// <summary>Dark strip, white letters, no fanfare: "Nova wins".</summary>
        Lose,
        /// <summary>Gold ribbon with sparkles, tilted: "PERFECT CLEAR!", "Legendary Comeback".</summary>
        Gold
    }

    /// <summary>
    /// The shared feedback set every game uses for its big moments (look pass, Dec 2026): banners that
    /// slide across the board, praise callouts that climb with a streak, confetti and toasts. Each
    /// one carries its own sound and vibration, so the four games feel like one family.
    /// </summary>
    public abstract partial class MiniGameBase
    {
        static readonly string[] PraiseWords = { "Good!", "Great!", "Excellent!", "Fantastic!", "Amazing!", "Unbelievable!" };
        static readonly Color[] PraiseColours = { Theme.Hex("7CFF4D"), Theme.Hex("3DE0FF"), Theme.Hex("FFD400"), Theme.Hex("FF9A1F"), Theme.Hex("FF3D7F"), Theme.Hex("C77DFF") };

        const float BannerIn = 0.24f, BannerOut = 0.2f;

        struct BannerReq { public string text, sub; public BannerKind kind; public float y, hold; public bool sound; }

        readonly List<BannerReq> bannerQueue = new List<BannerReq>();
        RectTransform banner;
        Text bannerText;
        BannerReq bannerNow;
        float bannerAge;

        RectTransform toast;
        float toastAge, toastLife;
        string toastNext;
        float toastNextY, toastNextSeconds, toastWaited;

        /// <summary>
        /// A strip that slides in from the left, holds, and slides out to the right. Banners queue, so two
        /// on the same frame play one after the other. <paramref name="y"/> is in Field coordinates.
        /// </summary>
        protected void Banner(string text, BannerKind kind, string sub = null, float y = 200f, float hold = 1.1f, bool sound = true)
        {
            if (bannerQueue.Count >= 3) bannerQueue.RemoveAt(0); // keep up with play instead of lagging behind it
            bannerQueue.Add(new BannerReq { text = text, sub = sub, kind = kind, y = y, hold = hold, sound = sound });
            if (banner == null) NextBanner();
        }

        // ----- words: one at a time -----

        struct Word { public string text; public Vector2 pos; public Color color; public int size; public float life, waited; public bool must; }

        const float WordStays = 0.5f, WordWaits = 2.5f;
        readonly List<Word> words = new List<Word>(); // waiting for their turn
        Word wordNow;
        Text wordText;
        float wordAge;

        /// <summary>
        /// Words in the middle of the action that everyone should read: "Frenzy!", "Cover the queen!". Only one message is on
        /// screen at a time: while a banner or another word shows, this one waits its turn, and if it has to wait so long that
        /// its moment has passed it is dropped. <paramref name="must"/> words are never dropped.
        /// </summary>
        protected void Say(string text, Vector2 pos, Color color, int size = 72, float life = 0.9f, bool must = false)
        {
            if (wordText != null && wordNow.text == text && wordAge < 0.3f) return; // the same news twice
            if (words.Exists(w => w.text == text)) return;
            if (words.Count >= 2)
            {
                var old = words.FindIndex(w => !w.must);
                if (old >= 0) words.RemoveAt(old);
            }
            words.Add(new Word { text = text, pos = pos, color = color, size = size, life = Mathf.Max(0.3f, life), must = must });
            if (wordText == null && !BannerShowing) NextWord();
        }

        /// <summary>Takes a message away. It is hidden at once: Destroy only happens at the end of the frame, when the next one already shows.</summary>
        static void Remove(Component message)
        {
            if (message == null) return;
            message.Show(false);
            Destroy(message.gameObject);
        }

        /// <summary>True while a banner or a word is on screen.</summary>
        bool Talking => BannerShowing || wordText != null;

        bool CoveredByWords(float y) => wordText != null && Mathf.Abs(wordText.GetPos().y - y) < 170f || banner != null && Mathf.Abs(bannerNow.y - y) < 190f;

        void NextWord()
        {
            if (words.Count == 0) return;
            wordNow = words[0];
            words.RemoveAt(0);
            wordAge = 0f;
            wordText = Ui.Label(popLayer, wordNow.text, wordNow.size, wordNow.color, wordNow.pos, new Vector2(1060f, wordNow.size * 1.5f), bold: true);
            wordText.name = "Word";
            wordText.raycastTarget = false;
            Ui.FitLine(wordText, 36);
            // beside the edge of the screen it moves in until all of it can be read
            var room = Mathf.Max(0f, 520f - Ui.WidthOf(wordText) * 0.6f);
            wordNow.pos.x = Mathf.Clamp(wordNow.pos.x, -room, room);
            wordText.SetScale(0.6f);
        }

        /// <summary>A banner is coming: the word on screen leaves, and comes back afterwards if it had only just appeared.</summary>
        void ClearWord()
        {
            if (wordText == null) return;
            if (wordAge < WordStays * 0.7f) words.Insert(0, wordNow);
            Remove(wordText);
            wordText = null;
        }

        void TickWords(float dt)
        {
            for (var i = words.Count - 1; i >= 0; i--)
            {
                var w = words[i];
                w.waited += dt;
                if (w.waited > WordWaits && !w.must) words.RemoveAt(i);
                else words[i] = w;
            }
            if (wordText == null)
            {
                if (!BannerShowing) NextWord();
                return;
            }
            wordAge += dt;
            if (words.Count > 0 && wordAge > WordStays) wordNow.life = Mathf.Min(wordNow.life, wordAge + 0.12f); // someone is waiting
            if (wordAge >= wordNow.life)
            {
                Remove(wordText);
                wordText = null;
                if (!BannerShowing) NextWord();
                return;
            }
            // pops in past full size, settles, drifts up a little and fades over its last moment
            wordText.SetPos(wordNow.pos + new Vector2(0f, 70f * wordAge));
            wordText.SetScale(wordAge < 0.1f ? Mathf.Lerp(0.6f, 1.25f, wordAge / 0.1f) : Mathf.Lerp(1.25f, 1f, (wordAge - 0.1f) / 0.12f));
            wordText.color = wordNow.color.Alpha(Mathf.Clamp01((wordNow.life - wordAge) / 0.3f));
        }

        /// <summary>Pass and play: whose turn it is now, for the person holding the phone.</summary>
        protected void PassTo(string who, float y) => Banner("Pass to " + who, BannerKind.Info, null, y, 1.2f);

        /// <summary>True while a banner is on screen or waiting.</summary>
        protected bool BannerShowing => banner != null || bannerQueue.Count > 0;

        /// <summary>
        /// A word of praise that climbs with a streak: level 0 "Good!", 1 "Great!", 2 "Excellent!"... with a
        /// chime that rises in pitch and a vibration that grows punchier.
        /// </summary>
        protected void Praise(int level, Vector2 pos)
        {
            var i = Mathf.Clamp(level, 0, PraiseWords.Length - 1);
            Say(PraiseWords[i], pos, PraiseColours[i], 96 + 8 * i, 1.0f);
            Burst(pos, PraiseColours[i], 10 + 2 * i, 600f, 20f, 0.6f);
            Sfx.Rise(4 + 3 * i, 523f);
            Haptics.Ramp(i + 1);
        }

        /// <summary>A shower of paper confetti from the top of the screen, over everything.</summary>
        protected void Confetti(int count = 70)
        {
            for (var i = 0; i < count; i++)
            {
                var colour = Theme.Palette[Random.Range(0, Theme.Palette.Length)];
                var piece = Ui.Box(popLayer, colour, new Vector2(Random.Range(-Ui.W * 0.5f, Ui.W * 0.5f), Ui.H * 0.5f + Random.Range(20f, 400f)),
                    new Vector2(Random.Range(16f, 24f), Random.Range(26f, 40f)), null, false);
                piece.SetRot(Random.Range(0f, 360f));
                sparks.Add(new Spark
                {
                    image = piece, vel = new Vector2(Random.Range(-160f, 160f), Random.Range(-500f, -150f)),
                    life = Random.Range(2.2f, 3f), gravity = 420f, spin = Random.Range(-600f, 600f), keep = true
                });
            }
        }

        /// <summary>A small dark pill that fades in, rests and fades out: "It's your turn", "Award earned: 8-ball win".</summary>
        protected void Toast(string text, float y = -760f, float seconds = 1.8f)
        {
            if (Talking)
            {
                // after the message on screen, and only the latest
                toastNext = text;
                toastNextY = y;
                toastNextSeconds = seconds;
                toastWaited = 0f;
                return;
            }
            toastNext = null;
            Remove(toast);
            var width = Mathf.Clamp(text.Length * 24f + 120f, 360f, 980f);
            var pill = Ui.Box(popLayer, new Color(0.05f, 0.04f, 0.12f, 0.88f), new Vector2(0f, y), new Vector2(width, 96f));
            Ui.Label(pill.transform, text, 40, Theme.Text, Vector2.zero, new Vector2(width - 40f, 90f), bold: true);
            toast = pill.rectTransform;
            toastAge = 0f;
            toastLife = seconds;
            var group = pill.gameObject.AddComponent<CanvasGroup>();
            group.alpha = 0f;
            Sfx.Play(Cue.Select, 0.45f);
        }

        // ----- internals -----

        void NextBanner()
        {
            Remove(banner);
            banner = null;
            if (bannerQueue.Count == 0) return;
            ClearWord();
            bannerNow = bannerQueue[0];
            bannerQueue.RemoveAt(0);
            bannerAge = 0f;

            var k = bannerNow.kind;
            var tall = k == BannerKind.Win ? 200f : bannerNow.sub != null ? 190f : 150f;
            banner = Ui.Node(popLayer, "Banner", new Vector2(-Ui.W - 200f, bannerNow.y), new Vector2(Ui.W + 240f, tall));
            banner.SetAsLastSibling();
            if (k == BannerKind.Combo || k == BannerKind.Gold) banner.localEulerAngles = new Vector3(0f, 0f, 5f);

            Color strip, edge, ink;
            switch (k)
            {
                case BannerKind.Combo: strip = Theme.Hex("D7263D"); edge = Theme.Hex("FFD54A"); ink = Theme.Hex("FFE066"); break;
                case BannerKind.Info: strip = Theme.Hex("2D7FF9"); edge = Theme.Hex("9CC8FF"); ink = Theme.Text; break;
                case BannerKind.Gold: strip = Theme.Hex("FFB300"); edge = Theme.Hex("FFF1A8"); ink = Theme.Hex("7A2E00"); break;
                case BannerKind.Win: strip = new Color(0.08f, 0.06f, 0.14f, 0.92f); edge = Theme.Coin; ink = Theme.Coin; break;
                default: strip = new Color(0.06f, 0.05f, 0.1f, 0.9f); edge = new Color(1f, 1f, 1f, 0.25f); ink = Theme.Text; break;
            }
            var body = Ui.Box(banner, strip, Vector2.zero, new Vector2(Ui.W + 240f, tall), null, false);
            body.raycastTarget = false;
            Ui.Box(banner, edge, new Vector2(0f, tall * 0.5f - 5f), new Vector2(Ui.W + 240f, 10f), null, false);
            Ui.Box(banner, edge, new Vector2(0f, -tall * 0.5f + 5f), new Vector2(Ui.W + 240f, 10f), null, false);

            var size = k == BannerKind.Win ? 120 : 88;
            var textY = bannerNow.sub != null ? 22f : 0f;
            bannerText = Ui.Label(banner, bannerNow.text, size, ink, new Vector2(0f, textY), new Vector2(Ui.W, size * 1.3f), bold: true);
            Ui.Fit(bannerText, 48);
            if (k == BannerKind.Gold || k == BannerKind.Combo)
            {
                // a dark rim keeps gold or yellow letters readable on a bright ribbon
                var rim = bannerText.GetComponent<Outline>();
                if (rim == null) rim = bannerText.gameObject.AddComponent<Outline>();
                rim.effectColor = k == BannerKind.Gold ? Theme.Hex("FFFFFF").Alpha(0.6f) : Theme.Hex("5A0010");
                rim.effectDistance = new Vector2(4f, -4f);
            }
            if (bannerNow.sub != null)
                Ui.Label(banner, bannerNow.sub, 40, ink.Alpha(0.85f), new Vector2(0f, -48f), new Vector2(Ui.W - 80f, 56f));

            if (!bannerNow.sound) return;
            switch (k)
            {
                case BannerKind.Combo: Sfx.Play(Cue.PowerUp, 0.6f, 1.2f); Haptics.Double(); break;
                case BannerKind.Info: Sfx.Play(Cue.Confirm, 0.7f); Haptics.Double(); break;
                case BannerKind.Foul: Sfx.Play(Cue.Error, 0.8f, 0.75f); Haptics.Buzz(); break;
                case BannerKind.Win: Sfx.Play(Cue.Win, 0.9f); Haptics.Celebrate(); Confetti(); break;
                case BannerKind.Lose: Sfx.Play(Cue.Fall, 0.55f); Haptics.Medium(); break;
                case BannerKind.Gold:
                    Sfx.Play(Cue.PowerUp, 0.8f);
                    Sfx.Play(Cue.Glass, 0.6f);
                    Haptics.Celebrate();
                    break;
            }
        }

        void TickBanners(float dt)
        {
            if (banner == null) return;
            bannerAge += dt;
            var hold = bannerNow.hold;
            float x;
            if (bannerAge < BannerIn)
            {
                // slides in a little past centre, then settles
                var t = bannerAge / BannerIn;
                const float back = 1.6f;
                var e = 1f + (back + 1f) * Mathf.Pow(t - 1f, 3f) + back * Mathf.Pow(t - 1f, 2f);
                x = Mathf.LerpUnclamped(-Ui.W - 200f, 0f, e);
            }
            else if (bannerAge < BannerIn + hold)
            {
                x = 0f;
                if (bannerAge - dt < BannerIn && (bannerNow.kind == BannerKind.Gold || bannerNow.kind == BannerKind.Win))
                {
                    Burst(new Vector2(-380f, bannerNow.y), Theme.Coin, 14, 700f, 22f, 0.7f);
                    Burst(new Vector2(380f, bannerNow.y), Theme.Coin, 14, 700f, 22f, 0.7f);
                }
            }
            else if (bannerAge < BannerIn + hold + BannerOut)
            {
                var t = (bannerAge - BannerIn - hold) / BannerOut;
                x = Mathf.Lerp(0f, Ui.W + 200f, t * t);
            }
            else
            {
                NextBanner();
                return;
            }
            banner.anchoredPosition = new Vector2(x, bannerNow.y);
            // the letters land with a punch just after the strip arrives
            var punch = Mathf.Clamp01(1f - Mathf.Abs(bannerAge - BannerIn) / 0.15f);
            bannerText.SetScale(1f + 0.18f * punch);
        }

        void TickToast(float dt)
        {
            if (toastNext != null)
            {
                toastWaited += dt;
                if (toastWaited > 4f) toastNext = null;
                else if (!Talking) Toast(toastNext, toastNextY, toastNextSeconds);
            }
            if (toast == null) return;
            toastAge += dt;
            var group = toast.GetComponent<CanvasGroup>();
            group.alpha = Mathf.Clamp01(Mathf.Min(toastAge / 0.15f, (toastLife - toastAge) / 0.3f));
            if (toastAge >= toastLife)
            {
                Destroy(toast.gameObject);
                toast = null;
            }
        }
    }
}
