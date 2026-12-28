using System.Collections.Generic;
using Tapzy.Contract;
using Tapzy.UI;
using UnityEngine;
using UnityEngine.UI;

namespace Tapzy.GameKit
{
    /// <summary>
    /// Emotes for the board games: six faces along the bottom of the screen, one tap to send. The face pops up in a speech
    /// bubble at the sender's place. Bots have feelings about the game too, and often answer. Online they travel beside the move
    /// log, never in it, so they cannot disturb a match. Only these six pictures can be sent, never words.
    /// </summary>
    public abstract partial class MiniGameBase
    {
        protected enum Feeling { Laugh, Love, Cool, Wow, Cry, Angry }

        const float EmoteRest = 2f;      // seconds before the player can send another
        const float BotRest = 2.5f;      // bots together speak no more often than this
        const float BubbleLife = 2f, BubbleSize = 200f, EmoteButton = 126f, EmoteGap = 24f;

        static readonly string[] FeelingArt = { "emote_laugh", "emote_love", "emote_cool", "emote_wow", "emote_cry", "emote_angry" };

        /// <summary>What a bot may answer to each feeling.</summary>
        static readonly Feeling[][] Answers =
        {
            new[] { Feeling.Laugh, Feeling.Angry, Feeling.Cry }, new[] { Feeling.Love, Feeling.Laugh, Feeling.Cool },
            new[] { Feeling.Wow, Feeling.Laugh, Feeling.Cool }, new[] { Feeling.Cool, Feeling.Laugh },
            new[] { Feeling.Laugh, Feeling.Love }, new[] { Feeling.Laugh, Feeling.Wow, Feeling.Cool }
        };

        class Bubble { public RectTransform node, face; public int seat; public Feeling feeling; public float age, rest; }
        struct Reaction { public int seat; public Feeling feeling; public float wait; }

        readonly List<Bubble> bubbles = new List<Bubble>();
        readonly List<Reaction> reactions = new List<Reaction>();
        RectTransform emoteBar;
        CanvasGroup emoteFade;
        float emoteRest, botRest;

        /// <summary>Whose emote a tap on the bar sends: this phone's player, or on a shared phone whoever has the dice.</summary>
        int EmoteSeat => Mode.play == GameMode.PassAndPlay ? dieSeat : MySeat;

        /// <summary>Where a player's speech bubble points: just off the middle of their face, in the Field.</summary>
        Vector2 EmoteSpot(int seat) => seatCards[seat].face + new Vector2(20f, 20f);

        /// <summary>The row of six faces.</summary>
        void BuildEmoteBar(Vector2 at)
        {
            var count = FeelingArt.Length;
            var width = count * EmoteButton + (count - 1) * EmoteGap;
            emoteBar = Ui.Node(Field, "Emotes", at, new Vector2(width + 60f, EmoteButton + 24f));
            Kit.Shape(emoteBar, Theme.Dark.Alpha(0.4f), Vector2.zero, emoteBar.sizeDelta, 60f).raycastTarget = false;
            emoteFade = emoteBar.gameObject.AddComponent<CanvasGroup>();
            for (var i = 0; i < count; i++)
            {
                var feeling = (Feeling)i;
                var face = Ui.Box(emoteBar, Color.white, new Vector2(-width * 0.5f + EmoteButton * 0.5f + i * (EmoteButton + EmoteGap), 0f), Vector2.one * EmoteButton, null, false);
                face.name = "Emote " + feeling;
                face.sprite = Art.Get(FeelingArt[i]);
                face.preserveAspect = true;
                face.raycastTarget = true;
                var button = face.gameObject.AddComponent<Button>();
                button.transition = Selectable.Transition.None;
                button.onClick.AddListener(() => SendEmote(feeling));
                face.gameObject.AddComponent<Squash>();
            }
            MatchLink.EmoteReceived += (seat, id) =>
            {
                if (this != null && seat != MySeat && id >= 0 && id < FeelingArt.Length) ShowEmote(seat, (Feeling)id);
            };
        }

        /// <summary>Clears the row of faces away while the game needs the place for buttons.</summary>
        protected void ShowEmoteBar(bool on) => emoteBar.Show(on);

        /// <summary>True for a touch on the row of faces, which is not a touch on the game.</summary>
        bool OnEmoteBar(Vector2 at) =>
            emoteBar != null && Mathf.Abs(at.x - emoteBar.anchoredPosition.x) < emoteBar.sizeDelta.x * 0.5f && Mathf.Abs(at.y - emoteBar.anchoredPosition.y) < emoteBar.sizeDelta.y * 0.5f + 10f;

        void SendEmote(Feeling feeling)
        {
            if (emoteRest > 0f || !Playing) return;
            emoteRest = EmoteRest;
            ShowEmote(EmoteSeat, feeling);
            Haptics.Light();
            if (Mode.play == GameMode.Online) MatchLink.SendEmote((int)feeling);
            if (Mode.play != GameMode.Bot || seatNames == null) return;
            // one of the bots often has something to say to that
            var seat = (MySeat + Random.Range(1, seatNames.Length)) % seatNames.Length;
            if (Random.value < 0.75f) React(seat, Random.Range(0.8f, 1.7f), Answers[(int)feeling]);
        }

        /// <summary>A bot shows how it feels about what just happened, now and then. Cosmetic: it never decides anything.</summary>
        protected void BotFeels(int seat, float chance, params Feeling[] options)
        {
            if (botRest > 0f || Random.value > chance) return;
            React(seat, 0.25f, options);
        }

        void React(int seat, float wait, Feeling[] options)
        {
            botRest = BotRest + wait;
            reactions.Add(new Reaction { seat = seat, wait = wait, feeling = options[Random.Range(0, options.Length)] });
        }

        /// <summary>Pops a feeling up in a speech bubble at a player's place. A new one takes the old one's place.</summary>
        protected void ShowEmote(int seat, Feeling feeling)
        {
            for (var i = bubbles.Count - 1; i >= 0; i--)
                if (bubbles[i].seat == seat) RemoveBubble(i);
            // the tail's tip touches the face; the bubble stands above it, or hangs below a face near the top of the screen
            var spot = EmoteSpot(seat);
            var side = spot.y > 450f ? -1f : 1f;
            var node = Ui.Node(popLayer, "Emote bubble " + seat, spot + new Vector2(18f, 38f * side), Vector2.one * BubbleSize);
            node.pivot = new Vector2(0.4f, side > 0f ? 0.04f : 0.96f);
            node.localScale = Vector3.zero;
            var back = Ui.Fill(node, "Bubble").gameObject.AddComponent<Image>();
            back.sprite = Art.Get("emote_bubble");
            back.raycastTarget = false;
            back.transform.localScale = new Vector3(1f, side, 1f);
            var face = Ui.Box(node, Color.white, new Vector2(0f, BubbleSize * 0.07f * side), Vector2.one * BubbleSize * 0.66f, null, false);
            face.sprite = Art.Get(FeelingArt[(int)feeling]);
            face.raycastTarget = false;
            bubbles.Add(new Bubble { node = node, face = face.rectTransform, rest = BubbleSize * 0.07f * side, seat = seat, feeling = feeling });
            Sfx.Play(Cue.Pop, 0.8f, feeling == Feeling.Angry ? 0.7f : feeling == Feeling.Cry ? 0.85f : feeling == Feeling.Love ? 1.4f : 1.15f);
        }

        void RemoveBubble(int i)
        {
            bubbles[i].node.gameObject.SetActive(false);
            Destroy(bubbles[i].node.gameObject);
            bubbles.RemoveAt(i);
        }

        void TickEmotes(float dt)
        {
            botRest -= dt;
            if (emoteRest > 0f) emoteRest -= dt;
            if (emoteFade != null) emoteFade.alpha = Mathf.MoveTowards(emoteFade.alpha, emoteRest > 0f ? 0.4f : 1f, dt * 5f);
            for (var i = reactions.Count - 1; i >= 0; i--)
            {
                var r = reactions[i];
                r.wait -= dt;
                reactions[i] = r;
                if (r.wait > 0f) continue;
                reactions.RemoveAt(i);
                if (state != State.Ready) ShowEmote(r.seat, r.feeling);
            }
            for (var i = bubbles.Count - 1; i >= 0; i--)
            {
                var b = bubbles[i];
                b.age += dt;
                if (b.age >= BubbleLife)
                {
                    RemoveBubble(i);
                    continue;
                }
                // springs out of the face, lives a little in its own way, and shrinks back
                var t = Mathf.Clamp01(b.age / 0.28f) - 1f;
                var size = 1f + 2.7f * t * t * t + 1.7f * t * t;
                b.node.localScale = Vector3.one * (size * Mathf.Clamp01((BubbleLife - b.age) / 0.16f));
                var s = Mathf.Sin(b.age * (b.feeling == Feeling.Angry ? 46f : b.feeling == Feeling.Laugh ? 22f : 8f));
                b.face.localEulerAngles = new Vector3(0f, 0f, b.feeling == Feeling.Laugh ? s * 7f : b.feeling == Feeling.Cool ? s * 5f : b.feeling == Feeling.Angry ? s * 3f : 0f);
                b.face.localScale = Vector3.one * (b.feeling == Feeling.Love || b.feeling == Feeling.Wow ? 1f + 0.07f * s : 1f);
                b.face.anchoredPosition = new Vector2(0f, b.rest + (b.feeling == Feeling.Cry ? s * 5f : 0f));
            }
        }
    }
}
