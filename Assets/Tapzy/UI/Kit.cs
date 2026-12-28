using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Tapzy.UI
{
    public enum Icon
    {
        Coin, Diamond, Flame, Home, Games, Missions, Shop, Redeem, Gift, Chest, Lock, Globe, Phone, Trophy, Play, Check, Back, Info, Wheel,
        ChestOpen, Calendar, Star, Crown, Clipboard, Heart, Settings, Sound, Music, Bell, Vibrate, Pause, Cross
    }

    /// <summary>
    /// The component set for the hub and the games' controls (new look, Dec 2026): outlined cards and
    /// buttons with a darker lower edge, chips, balance pills, progress bars, icons and player faces.
    /// Plates are drawn in code; icons and faces are art files, with a simple stand-in while one is missing.
    /// </summary>
    public static class Kit
    {
        /// <summary>Thickness of a button's darker lower edge. Its label sits half of this above the middle.</summary>
        public const float Edge = 12f;

        static readonly Dictionary<int, Sprite> rounded = new Dictionary<int, Sprite>();
        static Sprite circle, bigCircle, ring;

        // ---------- shapes ----------

        /// <summary>A rimless rounded rectangle with the given corner radius (clamped to half the height).</summary>
        public static Image Shape(Transform parent, Color color, Vector2 pos, Vector2 size, float radius, Vector2? anchor = null)
        {
            var img = Ui.Box(parent, color, pos, size, anchor, false);
            var r = Mathf.Clamp(Mathf.RoundToInt(Mathf.Min(radius, Mathf.Min(size.x, size.y) * 0.5f)), 2, 120);
            img.sprite = Rounded(r);
            img.type = Image.Type.Sliced;
            return img;
        }

        /// <summary>A raised plate: black rim, flat face, darker lower edge and a light inner line. Cards and buttons use it.</summary>
        public static Image Plate(Transform parent, Color color, Vector2 pos, Vector2 size, float radius, Vector2? anchor = null, float edge = 8f, bool shine = true)
        {
            var img = Ui.Box(parent, color, pos, size, anchor, false);
            img.sprite = Plates.Plate(Corner(size, radius, edge), Mathf.RoundToInt(edge));
            img.type = Image.Type.Sliced;
            if (shine) Shine(img.transform, size, radius, edge);
            return img;
        }

        /// <summary>The light inner line and glint of a plate of this size. Add it by hand when something lies between the two.</summary>
        public static void Shine(Transform plate, Vector2 size, float radius, float edge = 8f)
        {
            var light = Ui.Fill(plate, "Shine").gameObject.AddComponent<Image>();
            light.sprite = Plates.Shine(Corner(size, radius, edge), Mathf.RoundToInt(edge));
            light.type = Image.Type.Sliced;
            light.raycastTarget = false;
        }

        /// <summary>A plate's corner size: even sizes only, so a handful of pictures covers every card.</summary>
        static int Corner(Vector2 size, float radius, float edge) =>
            Mathf.Clamp(Mathf.RoundToInt(Mathf.Min(radius, (Mathf.Min(size.x, size.y) - edge) * 0.5f - 2f) * 0.5f) * 2, 10, 90);

        public static Image Card(Transform parent, Vector2 pos, Vector2 size, Color? color = null, Vector2? anchor = null) =>
            Plate(parent, color ?? Theme.Panel, pos, size, CardRadius(size), anchor);

        /// <summary>Small tiles get smaller corners, so they stay tiles.</summary>
        static float CardRadius(Vector2 size) => Mathf.Min(Theme.CardRadius, Mathf.Min(size.x, size.y) * 0.24f);

        /// <summary>A card with a coloured outline (selected tiles, the Continue card, the restore warning).</summary>
        public static Image OutlinedCard(Transform parent, Vector2 pos, Vector2 size, Color outline, Color? fill = null, float width = 8f, Vector2? anchor = null)
        {
            const float edge = 6f;
            var radius = CardRadius(size);
            var border = Plate(parent, outline, pos, size, radius, anchor, edge, false);
            float side = Plates.Rim + width, low = Plates.RimBottom + edge + width - 2f;
            Shape(border.transform, fill ?? Theme.Panel, new Vector2(0f, (low - side) * 0.5f), size - new Vector2(side * 2f, side + low), radius - side);
            return border;
        }

        public static Image Dot(Transform parent, Color color, Vector2 pos, float diameter, Vector2? anchor = null)
        {
            var img = Ui.Box(parent, color, pos, new Vector2(diameter, diameter), anchor, false);
            img.sprite = Circle;
            return img;
        }

        public static Image Ring(Transform parent, Color color, Vector2 pos, float diameter, Vector2? anchor = null)
        {
            var img = Ui.Box(parent, color, pos, new Vector2(diameter, diameter), anchor, false);
            img.sprite = RingSprite;
            return img;
        }

        public static Text Label(Transform parent, string text, int size, Color color, Vector2 pos, Vector2 box,
            TextAnchor align = TextAnchor.MiddleLeft, bool bold = false, Vector2? anchor = null)
        {
            var t = Ui.Label(parent, text, size, color, pos, box, align, anchor, bold, false);
            return t;
        }

        /// <summary>Bold body text: readable mixed-case lettering for names and numbers.</summary>
        public static Text Strong(Transform parent, string text, int size, Color color, Vector2 pos, Vector2 box,
            TextAnchor align = TextAnchor.MiddleLeft, Vector2? anchor = null)
        {
            var t = Ui.Label(parent, text, size, color, pos, box, align, anchor, false, false);
            t.font = Ui.StrongFont;
            return t;
        }

        // ---------- controls ----------

        /// <summary>
        /// A chunky button: outlined, with a darker lower edge, that squashes under the finger. Light colours get dark
        /// lettering, the rest white with a black rim. A label too long for the button shrinks to fit.
        /// </summary>
        public static UnityEngine.UI.Button Btn(Transform parent, string label, Color color, Vector2 pos, Vector2 size, Action onClick,
            Vector2? anchor = null, int fontSize = 46, Color? textColor = null)
        {
            var plate = Plate(parent, color, pos, size, Theme.ButtonRadius, anchor, Edge);
            plate.name = "Btn " + label;
            plate.raycastTarget = true;
            var btn = plate.gameObject.AddComponent<UnityEngine.UI.Button>();
            btn.targetGraphic = plate;
            var colors = btn.colors;
            colors.pressedColor = new Color(0.88f, 0.88f, 0.88f, 1f);
            colors.disabledColor = new Color(1f, 1f, 1f, 0.45f);
            btn.colors = colors;
            plate.gameObject.AddComponent<Squash>();
            if (onClick != null)
                btn.onClick.AddListener(() =>
                {
                    Sfx.Click();
                    onClick();
                });
            if (!string.IsNullOrEmpty(label))
            {
                var ink = textColor ?? (color.Luminance() > 0.66f ? Theme.Dark : Theme.Text);
                var t = Ui.Label(plate.transform, label, fontSize, ink, new Vector2(0f, Edge * 0.5f), new Vector2(size.x - 36f, fontSize * 1.5f),
                    TextAnchor.MiddleCenter, null, true);
                Ui.FitLine(t, Mathf.RoundToInt(fontSize * 0.55f));
            }
            return btn;
        }

        /// <summary>A button with an icon after its label (or before it), the pair centred: "Restore 5 [flame]".</summary>
        public static UnityEngine.UI.Button IconLabelBtn(Transform parent, string label, Icon icon, Color color, Vector2 pos, Vector2 size, Action onClick,
            Vector2? anchor = null, int fontSize = 46, bool iconFirst = false)
        {
            var btn = Btn(parent, null, color, pos, size, onClick, anchor, fontSize);
            btn.name = "Btn " + label;
            var ink = color.Luminance() > 0.66f ? Theme.Dark : Theme.Text;
            var across = fontSize * 1.3f;
            const float gap = 16f;
            var t = Ui.Label(btn.transform, label, fontSize, ink, Vector2.zero, new Vector2(size.x - 48f - across - gap, fontSize * 1.5f), TextAnchor.MiddleCenter, null, true);
            Ui.FitLine(t, Mathf.RoundToInt(fontSize * 0.55f));
            var half = (Ui.WidthOf(t) + gap + across) * 0.5f;
            var side = iconFirst ? 1f : -1f;
            t.SetPos(side * (across + gap) * 0.5f, Edge * 0.5f);
            Draw(btn.transform, icon, new Vector2(-side * (half - across * 0.5f), Edge * 0.5f), across, ink);
            return btn;
        }

        /// <summary>An icon with a number or word after it, on its own: "[diamond] +4". Aligned left it starts at pos.</summary>
        public static RectTransform Tally(Transform parent, Icon icon, string text, Vector2 pos, float size, Color ink,
            TextAnchor align = TextAnchor.MiddleCenter, Vector2? anchor = null)
        {
            var node = Ui.Node(parent, "Tally " + icon, pos, new Vector2(size, size), anchor);
            var t = Ui.Label(node, text, Mathf.RoundToInt(size * 0.74f), ink, Vector2.zero, new Vector2(size, size), bold: true);
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            var words = Ui.WidthOf(t) + 2f;
            var gap = size * 0.16f;
            var width = size + gap + words;
            t.SetSize(words, size);
            t.SetPos((width - words) * 0.5f, 0f);
            node.SetSize(width, size);
            if (align == TextAnchor.MiddleLeft) node.SetPos(pos + new Vector2(width * 0.5f, 0f));
            else if (align == TextAnchor.MiddleRight) node.SetPos(pos - new Vector2(width * 0.5f, 0f));
            Draw(node, icon, new Vector2((size - width) * 0.5f, 0f), size);
            return node;
        }

        /// <summary>Greys a Kit button out and stops it taking taps (used when the player cannot afford something).</summary>
        public static void Disable(UnityEngine.UI.Button button)
        {
            button.interactable = false;
            foreach (var img in button.GetComponentsInChildren<Image>())
                if (img.name == "Shine") img.enabled = false;
                else img.color = Color.Lerp(img.color, Theme.Panel, 0.6f);
            foreach (var t in button.GetComponentsInChildren<UnityEngine.UI.Text>()) t.color = t.color.Alpha(0.6f);
        }

        /// <summary>A flat tappable area over a card or tile (no visual of its own).</summary>
        public static UnityEngine.UI.Button Tap(Transform target, Action onClick)
        {
            // use the target's own picture or text to catch taps; an empty node gets an invisible one
            var graphic = target.GetComponent<Graphic>();
            if (graphic == null)
            {
                var clear = target.gameObject.AddComponent<Image>();
                clear.color = Color.clear;
                graphic = clear;
            }
            graphic.raycastTarget = true;
            var btn = target.gameObject.AddComponent<UnityEngine.UI.Button>();
            btn.targetGraphic = graphic;
            var colors = btn.colors;
            colors.pressedColor = new Color(0.85f, 0.85f, 0.85f, 1f);
            btn.colors = colors;
            // big cards give a little, small targets give more
            var rect = ((RectTransform)target).rect;
            target.gameObject.AddComponent<Squash>().held = Mathf.Max(rect.width, rect.height) > 400f ? 0.97f : 0.92f;
            btn.onClick.AddListener(() =>
            {
                Sfx.Click();
                onClick?.Invoke();
            });
            return btn;
        }

        /// <summary>A filter or option chip: gold when selected, outlined when not.</summary>
        public static UnityEngine.UI.Button Chip(Transform parent, string label, bool selected, Vector2 pos, Vector2 size, Action onClick,
            Vector2? anchor = null, int fontSize = 40, Color? selectedColor = null)
        {
            var colour = selected ? selectedColor ?? Theme.Primary : Theme.Panel;
            var face = Plate(parent, colour, pos, size, size.y * 0.32f, anchor, 6f);
            face.name = "Chip " + label;
            var ink = selected ? (colour.Luminance() > 0.66f ? Theme.Dark : Theme.Text) : Theme.TextDim;
            Ui.FitLine(Ui.Label(face.transform, label, fontSize, ink, new Vector2(0f, 4f), new Vector2(size.x - 24f, fontSize * 1.5f), TextAnchor.MiddleCenter, null, true),
                Mathf.RoundToInt(fontSize * 0.6f));
            return Tap(face.transform, onClick);
        }

        /// <summary>A balance pill: a big icon breaking out of a dark outlined bar, then the number.</summary>
        public static Image Pill(Transform parent, Icon icon, string text, Vector2 pos, Vector2 size, Vector2? anchor = null, Color? textColor = null)
        {
            var bar = size.y * 0.78f;
            var pill = Plate(parent, Theme.Inset, pos, new Vector2(size.x, bar), 999f, anchor, 0f, false);
            Draw(pill.transform, icon, new Vector2(-size.x * 0.5f + bar * 0.5f, 0f), size.y);
            var left = bar * 0.5f + size.y * 0.5f;
            var t = Ui.Label(pill.transform, text, Mathf.RoundToInt(size.y * 0.5f), textColor ?? Theme.Text, new Vector2(left * 0.5f - bar * 0.1f, 1f),
                new Vector2(size.x - left - bar * 0.2f, bar), TextAnchor.MiddleCenter, null, true, false);
            Ui.FitLine(t, Mathf.RoundToInt(size.y * 0.26f));
            return pill;
        }

        /// <summary>A progress bar; fraction is clamped to 0..1.</summary>
        public static void Bar(Transform parent, Vector2 pos, float width, float height, float fraction, Color fill, Vector2? anchor = null, Color? track = null)
        {
            // black rim, dark track, then the fill with a light strip along its top
            const float rim = 4f;
            var back = Shape(parent, Theme.Outline, pos, new Vector2(width + rim, height + rim * 2f), 999f, anchor);
            var inner = new Vector2(width - rim, height);
            Shape(back.transform, track ?? Theme.Inset, Vector2.zero, inner, 999f);
            fraction = Mathf.Clamp01(fraction);
            if (fraction <= 0f) return;
            var w = Mathf.Max(height, inner.x * fraction);
            var bar = Shape(back.transform, fill, new Vector2(-(inner.x - w) * 0.5f, 0f), new Vector2(w, height), 999f);
            if (w > height * 1.5f)
                Shape(bar.transform, new Color(1f, 1f, 1f, 0.38f), new Vector2(0f, height * 0.2f), new Vector2(w - height * 0.8f, height * 0.24f), 999f);
        }

        /// <summary>A square button with only an icon on it (back, info, pause).</summary>
        public static UnityEngine.UI.Button IconBtn(Transform parent, Icon icon, Color color, Vector2 pos, float size, Action onClick, Vector2? anchor = null)
        {
            var btn = Btn(parent, null, color, pos, new Vector2(size, size), onClick, anchor);
            btn.name = "Btn " + icon;
            Draw(btn.transform, icon, new Vector2(0f, Edge * 0.5f), size * 0.58f, Theme.Text);
            return btn;
        }

        /// <summary>The back button, top left.</summary>
        public static UnityEngine.UI.Button Back(Transform parent, Action onClick, Vector2? pos = null) =>
            IconBtn(parent, Icon.Back, Theme.Accent, pos ?? new Vector2(-460f, -100f), 116f, onClick, Ui.Top);

        /// <summary>A player's face in its coloured circle. The name picks the face; without art it shows the initial.</summary>
        public static Image Face(Transform parent, string who, Vector2 pos, float size, Vector2? anchor = null)
        {
            var art = Faces.For(who);
            var disc = Ui.Disc(parent, art != null ? Color.white : Theme.Accent, pos, size, anchor);
            disc.name = "Face";
            if (art != null) disc.sprite = art;
            else
                Ui.Label(disc.transform, string.IsNullOrEmpty(who) ? "P" : who.Substring(0, 1).ToUpperInvariant(), Mathf.RoundToInt(size * 0.48f), Theme.Text,
                    Vector2.zero, new Vector2(size, size), bold: true);
            return disc;
        }

        /// <summary>The hub's background picture with a few slow stars, filling the parent.</summary>
        public static void Backdrop(Transform parent)
        {
            var bg = Ui.Fill(parent, "Background").gameObject.AddComponent<Image>();
            bg.sprite = Plates.Backdrop;
            bg.raycastTarget = false;
            var stars = new[] { new Vector3(-150f, -34f, 20f), new Vector3(470f, -212f, 26f), new Vector3(60f, -196f, 16f) };
            for (var i = 0; i < stars.Length; i++)
            {
                var star = Ui.Box(bg.transform, i % 2 == 0 ? Theme.Coin : Theme.Text, stars[i], new Vector2(stars[i].z, stars[i].z), Ui.Top, false);
                star.sprite = Shapes.Sparkle;
                star.gameObject.AddComponent<Twinkle>().offset = i * 1.7f;
            }
        }

        /// <summary>A small red dot that says "something is waiting here".</summary>
        public static Image Badge(Transform parent, Vector2 pos, float size = 44f)
        {
            return Ui.Disc(parent, Theme.Bad, pos, size);
        }

        // ---------- icons ----------

        /// <summary>
        /// An icon centred on pos and about size units across. Reward and object icons (coin, chest, trophy) are in full
        /// colour and ignore the tint; plain symbols (home, back, tick) are white and take it.
        /// </summary>
        public static RectTransform Draw(Transform parent, Icon icon, Vector2 pos, float size, Color? tint = null)
        {
            var art = Art.Get(ArtName(icon, out var plain));
            if (art != null)
            {
                var img = Ui.Box(parent, plain ? tint ?? PlainTint(icon) : Color.white, pos, new Vector2(size, size), null, false);
                img.name = "Icon " + icon;
                img.sprite = art;
                img.preserveAspect = true;
                return img.rectTransform;
            }
            return DrawShapes(parent, icon, pos, size, tint);
        }

        static Color PlainTint(Icon icon) => icon == Icon.Check ? Theme.Good : icon == Icon.Cross ? Theme.Bad : Theme.Text;

        /// <summary>The art file for an icon. Plain ones are white pictures meant to be tinted.</summary>
        static string ArtName(Icon icon, out bool plain)
        {
            plain = false;
            switch (icon)
            {
                case Icon.Coin: return "ic_coin";
                case Icon.Diamond: return "ic_diamond";
                case Icon.Flame: return "ic_flame";
                case Icon.Gift: return "ic_gift";
                case Icon.Chest: return "ic_chest";
                case Icon.ChestOpen: return "ic_chest_open";
                case Icon.Calendar: return "ic_calendar";
                case Icon.Wheel: return "ic_wheel";
                case Icon.Lock: return "ic_lock";
                case Icon.Trophy: return "ic_trophy";
                case Icon.Star: return "ic_star";
                case Icon.Crown: return "ic_crown";
                case Icon.Globe: return "ic_globe";
                case Icon.Phone: return "ic_phone";
                case Icon.Clipboard: return "ic_missions";
                case Icon.Heart: return "ic_heart";
            }
            plain = true;
            switch (icon)
            {
                case Icon.Home: return "ip_home";
                case Icon.Games: return "ip_games";
                case Icon.Missions: return "ip_missions";
                case Icon.Shop: return "ip_shop";
                case Icon.Redeem: return "ip_redeem";
                case Icon.Back: return "ip_back";
                case Icon.Info: return "ip_info";
                case Icon.Settings: return "ip_settings";
                case Icon.Sound: return "ip_sound";
                case Icon.Music: return "ip_music";
                case Icon.Bell: return "ip_bell";
                case Icon.Vibrate: return "ip_vibrate";
                case Icon.Play: return "ip_play";
                case Icon.Pause: return "ip_pause";
                case Icon.Check: return "ip_check";
                case Icon.Cross: return "ip_cross";
                default: return null;
            }
        }

        /// <summary>The stand-in for an icon whose art file is missing: a few flat shapes, or a plain dot.</summary>
        static RectTransform DrawShapes(Transform parent, Icon icon, Vector2 pos, float size, Color? tint)
        {
            var root = Ui.Node(parent, "Icon " + icon, pos, new Vector2(size, size));
            var s = size;
            switch (icon)
            {
                case Icon.Coin:
                    Dot(root, tint ?? Theme.Coin, Vector2.zero, s);
                    Ring(root, (tint ?? Theme.Coin).Shade(0.72f), Vector2.zero, s * 0.66f);
                    break;
                case Icon.Diamond:
                {
                    var c = tint ?? Theme.Diamond;
                    // a cut gem: a flat crown over a pointed pavilion
                    var gem = Ui.Box(root, c.Shade(0.85f), new Vector2(0f, -s * 0.02f), new Vector2(s * 0.6f, s * 0.6f), null, false);
                    gem.rectTransform.localEulerAngles = new Vector3(0f, 0f, 45f);
                    Shape(root, c, new Vector2(0f, s * 0.2f), new Vector2(s * 0.92f, s * 0.3f), 4f);
                    break;
                }
                case Icon.Flame:
                {
                    var c = tint ?? Theme.Flame;
                    Dot(root, c, new Vector2(0f, -s * 0.12f), s * 0.7f);
                    var tip = Shape(root, c, new Vector2(0f, s * 0.12f), new Vector2(s * 0.46f, s * 0.46f), 6f);
                    tip.rectTransform.localEulerAngles = new Vector3(0f, 0f, 45f);
                    Dot(root, Theme.Coin, new Vector2(0f, -s * 0.18f), s * 0.3f);
                    break;
                }
                case Icon.Home:
                {
                    var c = tint ?? Theme.TextDim;
                    var roof = Shape(root, c, new Vector2(0f, s * 0.12f), new Vector2(s * 0.6f, s * 0.6f), 6f);
                    roof.rectTransform.localEulerAngles = new Vector3(0f, 0f, 45f);
                    Shape(root, c, new Vector2(0f, -s * 0.18f), new Vector2(s * 0.66f, s * 0.5f), 6f);
                    break;
                }
                case Icon.Games:
                {
                    var c = tint ?? Theme.TextDim;
                    Shape(root, c, Vector2.zero, new Vector2(s, s * 0.6f), s * 0.3f);
                    Dot(root, Theme.Dark, new Vector2(-s * 0.24f, 0f), s * 0.16f);
                    Dot(root, Theme.Dark, new Vector2(s * 0.24f, 0f), s * 0.16f);
                    break;
                }
                case Icon.Missions:
                {
                    var c = tint ?? Theme.TextDim;
                    for (var i = 0; i < 3; i++)
                    {
                        Shape(root, c, new Vector2(s * 0.12f, (1 - i) * s * 0.3f), new Vector2(s * 0.62f, s * 0.14f), 999f);
                        Dot(root, c, new Vector2(-s * 0.36f, (1 - i) * s * 0.3f), s * 0.16f);
                    }
                    break;
                }
                case Icon.Shop:
                {
                    var c = tint ?? Theme.TextDim;
                    Ring(root, c, new Vector2(0f, s * 0.24f), s * 0.48f);
                    Shape(root, c, new Vector2(0f, -s * 0.12f), new Vector2(s * 0.8f, s * 0.62f), 10f);
                    break;
                }
                case Icon.Redeem:
                case Icon.Gift:
                {
                    var c = tint ?? (icon == Icon.Gift ? Theme.Coin : Theme.TextDim);
                    Shape(root, c, new Vector2(0f, -s * 0.14f), new Vector2(s * 0.8f, s * 0.6f), 8f);
                    Shape(root, c, new Vector2(0f, s * 0.24f), new Vector2(s * 0.92f, s * 0.22f), 8f);
                    Ui.Box(root, Theme.Dark.Alpha(0.5f), new Vector2(0f, 0f), new Vector2(s * 0.1f, s * 0.86f), null, false);
                    Ring(root, c, new Vector2(-s * 0.16f, s * 0.42f), s * 0.3f);
                    Ring(root, c, new Vector2(s * 0.16f, s * 0.42f), s * 0.3f);
                    break;
                }
                case Icon.Chest:
                case Icon.ChestOpen:
                {
                    var c = tint ?? Theme.Coin;
                    Shape(root, c.Shade(0.85f), new Vector2(0f, -s * 0.12f), new Vector2(s, s * 0.56f), 8f);
                    Shape(root, c, new Vector2(0f, s * 0.24f), new Vector2(s, s * 0.3f), 8f);
                    Shape(root, Theme.Dark, new Vector2(0f, s * 0.04f), new Vector2(s * 0.18f, s * 0.24f), 4f);
                    break;
                }
                case Icon.Lock:
                {
                    var c = tint ?? Theme.Good;
                    Ring(root, c, new Vector2(0f, s * 0.18f), s * 0.56f);
                    Shape(root, c, new Vector2(0f, -s * 0.16f), new Vector2(s * 0.74f, s * 0.54f), 10f);
                    break;
                }
                case Icon.Globe:
                {
                    var c = tint ?? Theme.Diamond;
                    Ring(root, c, Vector2.zero, s);
                    Ui.Box(root, c, Vector2.zero, new Vector2(s * 0.9f, s * 0.08f), null, false);
                    Ui.Box(root, c, Vector2.zero, new Vector2(s * 0.08f, s * 0.9f), null, false);
                    break;
                }
                case Icon.Phone:
                {
                    var c = tint ?? Theme.Flame;
                    Shape(root, c, Vector2.zero, new Vector2(s * 0.56f, s), 10f);
                    Shape(root, Theme.Panel, new Vector2(0f, s * 0.04f), new Vector2(s * 0.4f, s * 0.7f), 4f);
                    break;
                }
                case Icon.Trophy:
                {
                    var c = tint ?? Theme.Coin;
                    Shape(root, c, new Vector2(0f, s * 0.14f), new Vector2(s * 0.62f, s * 0.6f), s * 0.24f);
                    Ring(root, c, new Vector2(-s * 0.32f, s * 0.2f), s * 0.34f);
                    Ring(root, c, new Vector2(s * 0.32f, s * 0.2f), s * 0.34f);
                    Ui.Box(root, c, new Vector2(0f, -s * 0.24f), new Vector2(s * 0.12f, s * 0.24f), null, false);
                    Shape(root, c, new Vector2(0f, -s * 0.42f), new Vector2(s * 0.5f, s * 0.12f), 4f);
                    break;
                }
                case Icon.Play:
                {
                    var c = tint ?? Theme.Text;
                    Shape(root, c, Vector2.zero, new Vector2(s * 0.9f, s * 0.66f), 10f);
                    var tri = Ui.Box(root, Theme.Dark, new Vector2(s * 0.02f, 0f), new Vector2(s * 0.26f, s * 0.26f), null, false);
                    tri.rectTransform.localEulerAngles = new Vector3(0f, 0f, 45f);
                    break;
                }
                case Icon.Check:
                {
                    var c = tint ?? Theme.Good;
                    var a = Ui.Box(root, c, new Vector2(-s * 0.16f, -s * 0.06f), new Vector2(s * 0.36f, s * 0.14f), null, false);
                    a.rectTransform.localEulerAngles = new Vector3(0f, 0f, -45f);
                    var b = Ui.Box(root, c, new Vector2(s * 0.12f, s * 0.06f), new Vector2(s * 0.62f, s * 0.14f), null, false);
                    b.rectTransform.localEulerAngles = new Vector3(0f, 0f, 50f);
                    break;
                }
                case Icon.Back:
                {
                    var c = tint ?? Theme.Text;
                    var a = Shape(root, c, new Vector2(-s * 0.04f, s * 0.15f), new Vector2(s * 0.5f, s * 0.13f), 999f);
                    a.rectTransform.localEulerAngles = new Vector3(0f, 0f, 45f);
                    var b = Shape(root, c, new Vector2(-s * 0.04f, -s * 0.15f), new Vector2(s * 0.5f, s * 0.13f), 999f);
                    b.rectTransform.localEulerAngles = new Vector3(0f, 0f, -45f);
                    break;
                }
                case Icon.Info:
                {
                    var c = tint ?? Theme.Text;
                    Dot(root, c, new Vector2(0f, s * 0.3f), s * 0.16f);
                    Shape(root, c, new Vector2(0f, -s * 0.1f), new Vector2(s * 0.14f, s * 0.5f), 999f);
                    break;
                }
                case Icon.Wheel:
                {
                    var c = tint ?? Theme.Dark;
                    Ring(root, c, Vector2.zero, s);
                    for (var i = 0; i < 3; i++)
                    {
                        var spoke = Ui.Box(root, c, Vector2.zero, new Vector2(s * 0.08f, s * 0.9f), null, false);
                        spoke.rectTransform.localEulerAngles = new Vector3(0f, 0f, i * 60f);
                    }
                    Dot(root, Theme.Bad, Vector2.zero, s * 0.24f);
                    break;
                }
                default:
                    Dot(root, tint ?? Theme.Text, Vector2.zero, s * 0.6f);
                    break;
            }
            return root;
        }

        // ---------- generated sprites ----------

        /// <summary>A disc for things that fill the screen, such as the prize wheel: sharp where the usual one would blur.</summary>
        public static Sprite BigCircle => bigCircle != null ? bigCircle : bigCircle = MakeDisc(768, 0f);
        public static Sprite Circle => circle != null ? circle : circle = MakeDisc(256, 0f);
        /// <summary>A thick ring, its hole 60% of its width (power rings, timer rings).</summary>
        public static Sprite RingSprite => ring != null ? ring : ring = MakeDisc(128, 0.2f);

        static Sprite Rounded(int radius)
        {
            if (rounded.TryGetValue(radius, out var s) && s != null) return s;
            var size = radius * 2 + 4;
            var tex = NewTexture(size);
            var px = new Color32[size * size];
            var half = size * 0.5f;
            for (var y = 0; y < size; y++)
            for (var x = 0; x < size; x++)
            {
                var qx = Mathf.Abs(x + 0.5f - half) - (half - radius);
                var qy = Mathf.Abs(y + 0.5f - half) - (half - radius);
                var outside = new Vector2(Mathf.Max(qx, 0f), Mathf.Max(qy, 0f)).magnitude;
                var sd = outside + Mathf.Min(Mathf.Max(qx, qy), 0f) - radius;
                px[y * size + x] = new Color(1f, 1f, 1f, Mathf.Clamp01(-sd + 0.5f));
            }
            tex.SetPixels32(px);
            tex.Apply();
            var b = radius + 1;
            s = Keep(Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(b, b, b, b)));
            rounded[radius] = s;
            return s;
        }

        /// <summary>A white disc; with hole &gt; 0, a ring whose thickness is that fraction of the radius.</summary>
        static Sprite MakeDisc(int size, float hole)
        {
            var tex = NewTexture(size);
            var px = new Color32[size * size];
            var r = size * 0.5f;
            var inner = hole > 0f ? r * (1f - hole * 2f) : -1f;
            for (var y = 0; y < size; y++)
            for (var x = 0; x < size; x++)
            {
                var d = Mathf.Sqrt((x + 0.5f - r) * (x + 0.5f - r) + (y + 0.5f - r) * (y + 0.5f - r));
                var a = Mathf.Clamp01(r - 0.5f - d);
                if (inner > 0f) a = Mathf.Min(a, Mathf.Clamp01(d - inner + 0.5f));
                px[y * size + x] = new Color(1f, 1f, 1f, a);
            }
            tex.SetPixels32(px);
            tex.Apply();
            return Keep(Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f));
        }

        static Sprite Keep(Sprite sprite)
        {
            sprite.hideFlags = HideFlags.HideAndDontSave;
            return sprite;
        }

        static Texture2D NewTexture(int size) => new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp,
            hideFlags = HideFlags.HideAndDontSave
        };
    }
}
