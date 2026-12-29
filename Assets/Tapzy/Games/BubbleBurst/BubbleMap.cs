using System;
using System.Collections.Generic;
using Tapzy.Contract;
using Tapzy.UI;
using UnityEngine;
using UnityEngine.UI;

namespace Tapzy.Games.BubbleBurst
{
    /// <summary>
    /// The way into Bubble Pop: a path of all 60 levels that climbs through five worlds, from the beach up to space. Every
    /// cleared level shows its best stars and can be played again; the player's face stands on the next one and hops there
    /// after a clear. A tap on a level opens its card: the board, the shots and what each star pays. The big button goes
    /// straight to the next level.
    /// </summary>
    public sealed class BubbleMap : MonoBehaviour
    {
        public sealed class World
        {
            public string name;
            /// <summary>The level buttons of this world, and the ground its levels are played on.</summary>
            public Color colour, ground;
        }

        public const int PerWorld = 12;
        public static readonly World[] Worlds =
        {
            new World { name = "Sunny Beach", colour = Theme.Hex("FF7A3D"), ground = Theme.Hex("F3CB8E") },
            new World { name = "Green Hills", colour = Theme.Hex("FF5FA8"), ground = Theme.Hex("BFE0A0") },
            new World { name = "Snowy Peaks", colour = Theme.Hex("3A8DF0"), ground = Theme.Hex("B9DDF0") },
            new World { name = "Cloud City", colour = Theme.Hex("FFC233"), ground = Theme.Hex("A9C6F5") },
            new World { name = "Outer Space", colour = Theme.Hex("A66BFF"), ground = Theme.Hex("C3B5EE") }
        };

        /// <summary>Which world a level belongs to.</summary>
        public static World WorldOf(int level) => Worlds[Mathf.Clamp((level - 1) / PerWorld, 0, Worlds.Length - 1)];

        // the pictures (ArtPrompts/draw_bubble_map.py) are laid out round this path
        const float First = 150f, Gap = 190f, WorldH = Gap * PerWorld, Swing = 285f, Sky = 260f;
        const float HeadH = 186f, FootH = 204f;
        const float StopSize = 132f, HereSize = 164f;
        static readonly Color Locked = Theme.Hex("8E94B8"), Unlit = Theme.Hex("6B6F94"), Ahead = new Color(1f, 1f, 1f, 0.5f);

        /// <summary>Where a level stands, from the middle of the map's lower edge.</summary>
        static Vector2 At(float level) => new Vector2(Swing * Mathf.Sin((level - 0.5f) * Mathf.PI / 3f), First + Gap * (level - 1f));

        RectTransform root, content, holder, pin, card;
        CanvasGroup note;
        Text noteText;
        Action<Image, int> decorate;
        Action<int> play;
        readonly RectTransform[] grounds = new RectTransform[Worlds.Length], paths = new RectTransform[Worlds.Length];
        readonly RectTransform[] stops = new RectTransform[LevelPlan.Count + 1];
        readonly Strip[] ways = new Strip[LevelPlan.Count + 1]; // [n] leads from level n to the next
        readonly List<Image> fresh = new List<Image>();          // the stars just won, still to land
        float scale, viewH, noteLeft, cardAge;
        int here;            // the level the player's face stands on
        int going;           // the one it is about to hop to, or 0
        float journey;       // seconds since the map opened with a hop to come
        Image splash;

        /// <summary>Fills root with the map. play gets the level that was picked, or 0 for Endless; decorate paints a bubble in the player's skin.</summary>
        public static BubbleMap Open(RectTransform root, Action<Image, int> decorate, Action<int> play, Action leave)
        {
            var map = root.gameObject.AddComponent<BubbleMap>();
            map.root = root;
            map.decorate = decorate;
            map.play = play;
            map.Build(leave);
            return map;
        }

        void Build(Action leave)
        {
            // where the player stood last time: after a clear the face hops on from there
            var next = LevelProgress.Next;
            here = LevelProgress.Shown;
            if (here < next)
            {
                here = next - 1;
                going = next;
            }
            LevelProgress.Shown = next;

            var bars = Ui.Column(root, "Bars"); // keeps clear of the notch and the gesture bar
            var head = HeadH - bars.offsetMax.y;
            var foot = FootH + bars.offsetMin.y;
            var unit = Mathf.Min(Screen.width / Ui.W, Screen.height / Ui.H);
            var width = Screen.width / unit;
            scale = Mathf.Max(1f, width / Ui.W); // a tablet's wider screen gets a larger map, not an edge
            viewH = Screen.height / unit - head - foot;

            var back = Ui.Fill(root, "Back").gameObject.AddComponent<Image>();
            back.color = Theme.Hex("140F3C");
            content = Ui.Scroll(Ui.Fill(root, "Map", 0f, head, 0f, foot));
            content.GetComponentInParent<ScrollRect>().movementType = ScrollRect.MovementType.Clamped;
            Ui.SetContentHeight(content, (WorldH * Worlds.Length + Sky) * scale);
            holder = Ui.Node(content, "Holder", Vector2.zero, Vector2.zero, Ui.Bottom);
            holder.localScale = new Vector3(scale, scale, 1f);
            for (var w = 0; w < Worlds.Length; w++) grounds[w] = Ui.Node(holder, "Ground " + (w + 1), new Vector2(0f, WorldH * (w + 0.5f)), new Vector2(Ui.W, WorldH + 2f));
            for (var i = 0; i < 9; i++)
            {
                var star = Ui.Box(holder, Theme.Hex("FFF3C4"), new Vector2(-470f + i * 118f, WorldH * Worlds.Length + 50f + i * 83 % 190), Vector2.one * (16f + i * 7 % 12), null, false);
                star.sprite = Tapzy.UI.Shapes.Sparkle;
                star.gameObject.AddComponent<Twinkle>().offset = i * 1.3f;
            }
            for (var w = 0; w < Worlds.Length; w++) paths[w] = Ui.Node(holder, "Path " + (w + 1), Vector2.zero, Vector2.zero);

            pin = Ui.Node(holder, "Player", PinAt(here), Vector2.zero);
            var frame = Ui.Picture(pin, "bubble_pin", new Vector2(0f, 62f), new Vector2(100f, 124f));
            if (frame != null)
            {
                Kit.Face(frame.transform, Round.PlayerName, new Vector2(0f, 12f), 76f);
                frame.gameObject.AddComponent<Bob>().sway = 0f;
            }
            splash = Kit.Ring(holder, Color.clear, Vector2.zero, 200f);
            splash.raycastTarget = false;

            Bars(bars, width, head, foot, leave);
            Focus(here);
            Show();
        }

        void Bars(RectTransform bars, float width, float head, float foot, Action leave)
        {
            var top = Ui.Box(root, Theme.Bg, new Vector2(0f, -head * 0.5f), new Vector2(width + 8f, head), Ui.Top, false);
            top.raycastTarget = true;
            Ui.Box(root, Theme.Outline, new Vector2(0f, -head), new Vector2(width + 8f, 8f), Ui.Top, false);
            var low = Ui.Box(root, Theme.Bg, new Vector2(0f, foot * 0.5f), new Vector2(width + 8f, foot), Ui.Bottom, false);
            low.raycastTarget = true;
            Ui.Box(root, Theme.Outline, new Vector2(0f, foot), new Vector2(width + 8f, 8f), Ui.Bottom, false);
            bars.SetAsLastSibling();

            Kit.Back(bars, leave, new Vector2(-456f, -92f));
            Ui.Label(bars, "Bubble Pop", 72, Theme.Text, new Vector2(-150f, -92f), new Vector2(440f, 110f), TextAnchor.MiddleLeft, Ui.Top, true);
            var total = Kit.Shape(bars, Theme.Inset, new Vector2(360f, -92f), new Vector2(300f, 96f), 999f, Ui.Top);
            Star(total.transform, new Vector2(-98f, 2f), 72f, Theme.Coin);
            Ui.FitLine(Ui.Label(total.transform, LevelProgress.TotalStars() + "/" + LevelPlan.Count * 3, 50, Theme.Text, new Vector2(38f, 2f), new Vector2(200f, 80f), bold: true), 34);

            var next = LevelProgress.Next;
            Kit.Btn(bars, "Play level " + next, Theme.Good, new Vector2(-170f, 104f), new Vector2(660f, 150f), () => play(next), Ui.Bottom, 64).gameObject.AddComponent<Pulse>().amount = 0.02f;
            Kit.Btn(bars, "Endless", Theme.Accent, new Vector2(340f, 104f), new Vector2(320f, 150f), () => play(0), Ui.Bottom, 54);

            var plate = Kit.Plate(bars, Theme.Inset, new Vector2(0f, FootH + 80f), new Vector2(720f, 100f), 999f, Ui.Bottom, 0f, false);
            plate.raycastTarget = false;
            noteText = Kit.Strong(plate.transform, "", 42, Theme.Text, new Vector2(0f, 1f), new Vector2(680f, 70f), TextAnchor.MiddleCenter);
            note = plate.gameObject.AddComponent<CanvasGroup>();
            note.alpha = 0f;
            note.blocksRaycasts = false;
        }

        // ----- the map -----

        static Vector2 PinAt(int level) => At(level) + new Vector2(0f, HereSize * 0.5f - 14f);

        /// <summary>Scrolls so that a level is a little below the middle.</summary>
        void Focus(float level)
        {
            var most = content.sizeDelta.y - viewH;
            var fromBottom = Mathf.Clamp(At(level).y * scale - viewH * 0.42f, 0f, most);
            content.anchoredPosition = new Vector2(0f, most - fromBottom);
        }

        /// <summary>Only the worlds in sight are there; each is built the first time it comes near.</summary>
        void Show()
        {
            var low = (content.sizeDelta.y - viewH - content.anchoredPosition.y) / scale;
            var high = low + viewH / scale;
            for (var w = 0; w < Worlds.Length; w++)
            {
                var near = w * WorldH - 300f < high && (w + 1) * WorldH + 300f > low;
                if (near && paths[w].childCount == 0) BuildWorld(w);
                if (paths[w].gameObject.activeSelf == near) continue;
                paths[w].gameObject.SetActive(near);
                grounds[w].gameObject.SetActive(near);
            }
        }

        void BuildWorld(int w)
        {
            var picture = grounds[w].gameObject.AddComponent<Image>();
            picture.sprite = Art.Get("bubble_world_" + (w + 1));
            if (picture.sprite == null) picture.color = Worlds[w].ground;
            picture.raycastTarget = false;

            var first = w * PerWorld + 1;
            var last = first + PerWorld - 1;
            var sign = Kit.Plate(paths[w], Theme.Panel, new Vector2(-258f, w * WorldH + 340f), new Vector2(450f, 150f), 40f);
            sign.raycastTarget = false;
            Ui.FitLine(Ui.Label(sign.transform, Worlds[w].name, 56, Theme.Text, new Vector2(0f, 32f), new Vector2(400f, 74f), bold: true), 34);
            if (first <= LevelProgress.Next)
            {
                Star(sign.transform, new Vector2(-66f, -32f), 50f, Theme.Coin);
                Kit.Strong(sign.transform, LevelProgress.TotalStars(first, last) + "/" + PerWorld * 3, 42, Theme.Text, new Vector2(70f, -32f), new Vector2(200f, 56f));
            }
            else
            {
                Kit.Draw(sign.transform, Icon.Lock, new Vector2(-148f, -32f), 46f);
                Kit.Strong(sign.transform, "Clear level " + (first - 1), 38, Theme.TextDim, new Vector2(40f, -32f), new Vector2(320f, 56f));
            }
            for (var n = first; n <= last && n < LevelPlan.Count; n++) ways[n] = Way(n);
            for (var n = first; n <= last; n++) Stop(n);
        }

        /// <summary>The dots from one level to the next.</summary>
        Strip Way(int n)
        {
            // it starts near this button and stops short of the next one's stars
            const float after = 76f, before = 108f, space = 42f;
            Vector2 a = At(n), b = At(n + 1);
            var fine = new List<Vector2>();
            for (var t = 0; t <= 120; t++)
            {
                var p = new Vector2(At(n + t / 120f).x, Mathf.Lerp(a.y, b.y, t / 120f));
                if (Vector2.Distance(p, a) > after && Vector2.Distance(p, b) > before) fine.Add(p - a);
            }
            var length = 0f;
            for (var i = 1; i < fine.Count; i++) length += Vector2.Distance(fine[i - 1], fine[i]);
            var count = Mathf.Max(1, Mathf.FloorToInt(length / space + 0.2f));
            var path = new Vector2[count + 1];
            var half = new float[count + 1];
            var slice = new Vector2[count];
            var at = 0;
            var gone = 0f;
            for (var i = 0; i <= count; i++)
            {
                var want = Mathf.Clamp((length - count * space) * 0.5f + i * space, 0f, length); // evenly spaced, in the middle
                while (at < fine.Count - 2 && gone + Vector2.Distance(fine[at], fine[at + 1]) < want)
                {
                    gone += Vector2.Distance(fine[at], fine[at + 1]);
                    at++;
                }
                path[i] = Vector2.Lerp(fine[at], fine[at + 1], (want - gone) / Mathf.Max(0.01f, Vector2.Distance(fine[at], fine[at + 1])));
                half[i] = space * 0.5f;
                if (i < count) slice[i] = new Vector2(0f, 1f);
            }
            return Strip.Lay(Ui.Node(paths[(n - 1) / PerWorld], "Way " + n, a, Vector2.zero), "Dots", "bubble_step", n < here ? Color.white : Ahead, path, half, slice);
        }

        /// <summary>Draws a level's button, or draws it again after it changed.</summary>
        void Stop(int n)
        {
            var old = stops[n];
            var open = n <= here;
            var size = n == here ? HereSize : StopSize;
            var node = stops[n] = Ui.Node(paths[(n - 1) / PerWorld], "Level " + n, At(n), Vector2.one * size);
            if (old != null)
            {
                node.SetSiblingIndex(old.GetSiblingIndex());
                Destroy(old.gameObject);
            }
            if (n == here)
            {
                var glow = Ui.Box(node, Color.white.Alpha(0.85f), Vector2.zero, Vector2.one * size * 1.9f, null, false);
                glow.sprite = Plates.Glow;
            }
            var face = Ui.Box(node, open ? WorldOf(n).colour : Locked, Vector2.zero, Vector2.one * size, null, false);
            face.sprite = Art.Get("bubble_node") ?? Kit.Circle;
            Ui.Label(node, n.ToString(), open ? Mathf.RoundToInt(size * 0.42f) : 46, open ? Theme.Text : Theme.Hex("E2E4F2"), new Vector2(0f, open ? 5f : 18f), new Vector2(size, 80f), bold: true);
            if (!open) Kit.Draw(node, Icon.Lock, new Vector2(0f, -24f), 42f);
            var stars = LevelProgress.Stars(n);
            if (open && stars > 0)
                for (var i = 0; i < 3; i++)
                {
                    var star = Star(node, new Vector2((i - 1) * 44f, -size * 0.5f + (i == 1 ? -8f : 0f)), 54f, i < stars ? Theme.Coin : Unlit);
                    if (n != here || going == 0 || i >= stars) continue;
                    star.SetScale(0f); // just won: they land one by one before the hop
                    fresh.Add(star);
                }
            Kit.Tap(node, () =>
            {
                if (n <= LevelProgress.Next) OpenCard(n);
                else Note("Clear level " + LevelProgress.Next + " first");
            });
            if (n == here && going == 0) node.gameObject.AddComponent<Pulse>().amount = 0.035f;
        }

        /// <summary>An outlined star, tinted.</summary>
        public static Image Star(Transform parent, Vector2 pos, float size, Color colour)
        {
            var star = Ui.Box(parent, colour, pos, Vector2.one * size, null, false);
            star.sprite = Art.Get("bubble_star") ?? Tapzy.UI.Shapes.Star;
            return star;
        }

        void Note(string text)
        {
            noteText.text = text;
            noteLeft = 1.8f;
            Haptics.Light();
        }

        // ----- a level's card -----

        void OpenCard(int n)
        {
            CloseCard();
            noteLeft = 0f;
            var plan = new LevelPlan(n);
            card = Ui.Fill(root, "LevelCard");
            var dim = Ui.Dim(card, 0.72f).gameObject.AddComponent<Button>();
            dim.transition = Selectable.Transition.None;
            dim.onClick.AddListener(CloseCard);
            var size = new Vector2(880f, 1200f);
            var body = Kit.Card(card, new Vector2(0f, 20f), size);
            body.raycastTarget = true;
            body.name = "Body";
            cardAge = 0f;
            body.transform.localScale = Vector3.one * 0.85f;
            var at = body.transform;
            Ui.Label(at, "Level " + n, 96, Theme.Text, new Vector2(0f, 505f), new Vector2(640f, 140f), bold: true);
            Kit.IconBtn(at, Icon.Cross, Theme.Bad, new Vector2(370f, 520f), 104f, CloseCard);
            var stars = LevelProgress.Stars(n);
            for (var i = 0; i < 3; i++) Star(at, new Vector2((i - 1) * 150f, i == 1 ? 366f : 350f), i == 1 ? 164f : 140f, i < stars ? Theme.Coin : Unlit);

            // the board as it will hang there
            var board = Kit.Shape(at, WorldOf(n).ground, new Vector2(0f, 45f), new Vector2(760f, 410f), 34f).transform;
            var d = Mathf.Min(370f / (1f + 0.87f * (plan.rows.Count - 1)), 60f);
            var top = (1f + 0.87f * (plan.rows.Count - 1)) * d * 0.5f - d * 0.5f;
            for (var r = 0; r < plan.rows.Count; r++)
            for (var c = 0; c < LevelPlan.Cols; c++)
            {
                if (plan.rows[r][c] == LevelPlan.Empty) continue;
                var bubble = Ui.Disc(board, Color.white, new Vector2(LevelPlan.Across(r, c) * d, top - r * 0.87f * d), d * 0.96f);
                decorate(bubble, plan.rows[r][c]);
            }

            Kit.Strong(at, "Clear the board in " + plan.shotLimit + " shots", 44, Theme.Text, new Vector2(0f, -205f), new Vector2(800f, 64f), TextAnchor.MiddleCenter);
            for (var two = 0; two < 2; two++)
            {
                // what the second and the third star take, and the diamond each pays once
                var pill = Kit.Shape(at, Theme.Inset, new Vector2(two == 0 ? -195f : 195f, -300f), new Vector2(370f, 104f), 30f).transform;
                var count = two + 2;
                for (var i = 0; i < count; i++) Star(pill, new Vector2(-148f + i * 36f, 0f), 50f, Theme.Coin);
                Kit.Strong(pill, plan.marks[count - 1].ToString("N0"), 42, Theme.Text, new Vector2(count == 2 ? 14f : 38f, 0f), new Vector2(150f, 60f), TextAnchor.MiddleCenter);
                Kit.Draw(pill, LevelProgress.Paid(n) >= count - 1 ? Icon.Check : Icon.Diamond, new Vector2(145f, 0f), 56f);
            }
            Kit.Btn(at, stars > 0 ? "Play again" : "Play", Theme.Good, new Vector2(0f, -465f), new Vector2(760f, 160f), () => play(n), null, 72).gameObject.AddComponent<Pulse>().amount = 0.02f;
        }

        void CloseCard()
        {
            if (card != null) Destroy(card.gameObject);
            card = null;
        }

        // ----- every frame -----

        void Update()
        {
            var dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            if (going > 0) Travel(dt);
            Show();
            if (splash.color.a > 0f)
            {
                splash.SetScale(splash.transform.localScale.x + dt * 3.2f);
                splash.color = splash.color.Alpha(Mathf.Max(0f, splash.color.a - dt * 2.2f));
            }
            noteLeft -= dt;
            note.alpha = Mathf.Clamp01(noteLeft * 4f);
            if (card != null && cardAge < 0.2f)
            {
                cardAge += dt;
                var k = 1f - Mathf.Clamp01(cardAge / 0.2f);
                card.Find("Body").localScale = Vector3.one * (1f - 0.15f * k * k);
            }
        }

        /// <summary>After a clear: the stars land on the level, the path lights up and the player's face hops on to the next one.</summary>
        void Travel(float dt)
        {
            const float start = 0.45f, each = 0.22f, hop = 0.6f;
            var before = journey;
            journey += dt;
            for (var i = 0; i < fresh.Count; i++)
            {
                var from = start + i * each;
                if (journey < from || fresh[i] == null) continue;
                if (before < from)
                {
                    Sfx.Rise(new[] { 0, 4, 7 }[i], 523f, 0.14f, 0.25f);
                    Haptics.Tick();
                }
                var t = Mathf.Clamp01((journey - from) / 0.25f);
                fresh[i].SetScale(t < 0.6f ? Mathf.Lerp(0f, 1.45f, t / 0.6f) : Mathf.Lerp(1.45f, 1f, (t - 0.6f) / 0.4f));
            }
            var leave = start + fresh.Count * each + 0.3f;
            if (journey < leave) return;
            if (before < leave)
            {
                if (ways[here] != null) ways[here].color = Color.white;
                Sfx.Play(Cue.Hop, 0.8f);
            }
            var k = Mathf.Clamp01((journey - leave) / hop);
            var ease = k * k * (3f - 2f * k);
            pin.SetPos(Vector2.Lerp(PinAt(here), PinAt(going), ease) + new Vector2(0f, 150f * Mathf.Sin(k * Mathf.PI)));
            if (k < 1f) return;

            var was = here;
            here = going;
            going = 0;
            fresh.Clear();
            Stop(was);
            Stop(here);
            splash.transform.SetAsLastSibling();
            pin.SetAsLastSibling();
            splash.SetPos(At(here));
            splash.SetScale(0.7f);
            splash.color = Color.white;
            Sfx.Play(Cue.Glass, 0.7f, 1.1f);
            Haptics.Light();
        }
    }
}
