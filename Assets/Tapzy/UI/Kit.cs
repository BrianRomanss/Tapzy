using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Tapzy.UI
{
    public enum Icon { Coin, Diamond, Flame, Home, Games, Missions, Shop, Redeem, Gift, Chest, Lock, Globe, Phone, Trophy, Play, Check, Back, Info, Wheel }

    /// <summary>
    /// The GDD v2 component set for the hub (the Figma components): cards, buttons with a darker
    /// bottom edge, chips, balance pills, progress bars and simple flat icons. No black outlines.
    /// Everything is drawn in code, so the hub needs no art files.
    /// </summary>
    public static class Kit
    {
        /// <summary>Thickness of a button's darker bottom edge (the GDD's 4 px at 360 wide).</summary>
        public const float Edge = 12f;

        static readonly Dictionary<int, Sprite> rounded = new Dictionary<int, Sprite>();
        static Sprite circle, ring;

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

        public static Image Card(Transform parent, Vector2 pos, Vector2 size, Color? color = null, Vector2? anchor = null) =>
            Shape(parent, color ?? Theme.Panel, pos, size, Theme.CardRadius, anchor);

        /// <summary>A card with a coloured outline (selected tiles, the Continue card, the restore warning).</summary>
        public static Image OutlinedCard(Transform parent, Vector2 pos, Vector2 size, Color outline, Color? fill = null, float width = 8f, Vector2? anchor = null)
        {
            var border = Shape(parent, outline, pos, size, Theme.CardRadius, anchor);
            Shape(border.transform, fill ?? Theme.Panel, Vector2.zero, size - new Vector2(width * 2f, width * 2f), Theme.CardRadius - width);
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
            if (bold) t.fontStyle = t.font == Ui.BodyFont ? FontStyle.Bold : FontStyle.Normal;
            return t;
        }

        /// <summary>Bold body text: readable mixed-case lettering for names and numbers.</summary>
        public static Text Strong(Transform parent, string text, int size, Color color, Vector2 pos, Vector2 box,
            TextAnchor align = TextAnchor.MiddleLeft, Vector2? anchor = null)
        {
            var t = Ui.Label(parent, text, size, color, pos, box, align, anchor, false, false);
            t.fontStyle = FontStyle.Bold;
            return t;
        }

        // ---------- controls ----------

        /// <summary>A chunky button: rounded, with a darker bottom edge. Light colours get dark text.</summary>
        public static UnityEngine.UI.Button Btn(Transform parent, string label, Color color, Vector2 pos, Vector2 size, Action onClick,
            Vector2? anchor = null, int fontSize = 46, Color? textColor = null)
        {
            var root = Ui.Node(parent, "Btn " + label, pos, size, anchor);
            Shape(root, color.Shade(0.72f), new Vector2(0f, -Edge * 0.5f), size, Theme.ButtonRadius);
            var face = Shape(root, color, new Vector2(0f, Edge * 0.5f), new Vector2(size.x, size.y - Edge), Theme.ButtonRadius);
            face.raycastTarget = true;
            var btn = face.gameObject.AddComponent<UnityEngine.UI.Button>();
            btn.targetGraphic = face;
            var colors = btn.colors;
            colors.pressedColor = new Color(0.85f, 0.85f, 0.85f, 1f);
            colors.disabledColor = new Color(1f, 1f, 1f, 0.45f);
            btn.colors = colors;
            if (onClick != null)
                btn.onClick.AddListener(() =>
                {
                    Sfx.Click();
                    onClick();
                });
            if (!string.IsNullOrEmpty(label))
            {
                var ink = textColor ?? (color.Luminance() > 0.55f ? Theme.Dark : Theme.Text);
                Ui.Label(face.transform, label, fontSize, ink, Vector2.zero, size, TextAnchor.MiddleCenter, null, true, false);
            }
            return btn;
        }

        /// <summary>Greys a Kit button out and stops it taking taps (used when the player cannot afford something).</summary>
        public static void Disable(UnityEngine.UI.Button button)
        {
            button.interactable = false;
            var root = button.transform.parent;
            foreach (var img in root.GetComponentsInChildren<Image>()) img.color = img.color.Shade(0.55f).Alpha(0.9f);
            foreach (var t in root.GetComponentsInChildren<UnityEngine.UI.Text>()) t.color = t.color.Alpha(0.6f);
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
            Image face;
            if (selected) face = Shape(parent, selectedColor ?? Theme.Primary, pos, size, 999f, anchor);
            else
            {
                face = Shape(parent, Theme.PanelLight, pos, size, 999f, anchor);
                Shape(face.transform, Theme.Dark, Vector2.zero, size - new Vector2(12f, 12f), 999f);
            }
            var ink = selected ? ((selectedColor ?? Theme.Primary).Luminance() > 0.55f ? Theme.Dark : Theme.Text) : Theme.TextDim;
            Ui.Label(face.transform, label, fontSize, ink, Vector2.zero, size, TextAnchor.MiddleCenter, null, true, false);
            return Tap(face.transform, onClick);
        }

        /// <summary>A balance pill: icon and number on a dark rounded background.</summary>
        public static Image Pill(Transform parent, Icon icon, string text, Vector2 pos, Vector2 size, Vector2? anchor = null, Color? textColor = null)
        {
            var pill = Shape(parent, Theme.Panel, pos, size, 999f, anchor);
            var h = size.y;
            Draw(pill.transform, icon, new Vector2(-size.x * 0.5f + h * 0.55f, 0f), h * 0.56f);
            Strong(pill.transform, text, Mathf.RoundToInt(h * 0.42f), textColor ?? Theme.Text, new Vector2(h * 0.4f, 0f),
                new Vector2(size.x - h * 0.9f, h), TextAnchor.MiddleCenter);
            return pill;
        }

        /// <summary>A progress bar; fraction is clamped to 0..1.</summary>
        public static void Bar(Transform parent, Vector2 pos, float width, float height, float fraction, Color fill, Vector2? anchor = null, Color? track = null)
        {
            var back = Shape(parent, track ?? Theme.Inset, pos, new Vector2(width, height), 999f, anchor);
            fraction = Mathf.Clamp01(fraction);
            if (fraction <= 0f) return;
            var w = Mathf.Max(height, width * fraction);
            Shape(back.transform, fill, new Vector2(-(width - w) * 0.5f, 0f), new Vector2(w, height), 999f);
        }

        /// <summary>A round back button, top left.</summary>
        public static UnityEngine.UI.Button Back(Transform parent, Action onClick, Vector2? pos = null)
        {
            var disc = Dot(parent, Theme.Panel, pos ?? new Vector2(-460f, -100f), 120f, Ui.Top);
            Draw(disc.transform, Icon.Back, Vector2.zero, 56f, Theme.Text);
            return Tap(disc.transform, onClick);
        }

        /// <summary>A small red dot that says "something is waiting here".</summary>
        public static Image Badge(Transform parent, Vector2 pos, float size = 44f)
        {
            var ring = Dot(parent, Theme.Text, pos, size);
            Dot(ring.transform, Theme.Bad, Vector2.zero, size * 0.72f);
            return ring;
        }

        // ---------- icons ----------

        /// <summary>A flat icon built from shapes, centred on pos and about size units across.</summary>
        public static RectTransform Draw(Transform parent, Icon icon, Vector2 pos, float size, Color? tint = null)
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
            }
            return root;
        }

        // ---------- generated sprites ----------

        public static Sprite Circle => circle != null ? circle : circle = MakeDisc(128, 0f);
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
