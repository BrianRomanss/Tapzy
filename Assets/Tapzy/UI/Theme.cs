using UnityEngine;

namespace Tapzy.UI
{
    /// <summary>
    /// The single visual style every screen and every mini-game shares (new look, Dec 2026): night-purple
    /// backgrounds, indigo cards, saturated candy colours, and bold black outlines on everything you can touch.
    /// </summary>
    public static class Theme
    {
        /// <summary>Hub background, top of the gradient.</summary>
        public static readonly Color Bg = Hex("1D1A55");
        public static readonly Color BgBottom = Hex("2C1F66");
        /// <summary>The soft light rays behind the hub.</summary>
        public static readonly Color Ray = Hex("5B4AA0");
        /// <summary>Background behind gameplay.</summary>
        public static readonly Color GameBg = Hex("1D1A55");
        /// <summary>Surface: cards, tiles, popups.</summary>
        public static readonly Color Panel = Hex("3D448E");
        /// <summary>Raised or inset surface: tracks, unselected chips, input fields.</summary>
        public static readonly Color PanelLight = Hex("5A63BC");
        /// <summary>Darker inset: progress-bar tracks, badges, the tab bar.</summary>
        public static readonly Color Inset = Hex("1A2250");
        /// <summary>Main call-to-action colour: coin gold.</summary>
        public static readonly Color Primary = Hex("FFCB1F");
        public static readonly Color Coin = Hex("FFCB1F");
        public static readonly Color Diamond = Hex("3FE0F5");
        public static readonly Color Flame = Hex("FF7A2F");
        /// <summary>Secondary buttons ("Go"), selected outlines.</summary>
        public static readonly Color Accent = Hex("7B61FF");
        public static readonly Color Good = Hex("45D163");
        public static readonly Color Bad = Hex("FF4D6D");
        public static readonly Color Text = Color.white;
        public static readonly Color TextDim = Hex("CBC8F6");
        public static readonly Color Dark = Hex("17153F");
        public static readonly Color Outline = Color.black;

        /// <summary>Corner radii in 1080-wide units.</summary>
        public const float CardRadius = 36f, ButtonRadius = 34f;

        /// <summary>Gameplay colours: pink, blue, green, yellow, purple, orange.</summary>
        public static readonly Color[] Palette =
        {
            Hex("FF3D7F"), Hex("3DE0FF"), Hex("7CFF4D"), Hex("FFD400"), Hex("B07CFF"), Hex("FF9A1F")
        };

        public static readonly string[] PaletteNames = { "PINK", "BLUE", "GREEN", "YELLOW", "PURPLE", "ORANGE" };

        public static Color Hex(string hex)
        {
            return ColorUtility.TryParseHtmlString("#" + hex, out var c) ? c : Color.magenta;
        }

        public static Color Alpha(this Color c, float a)
        {
            c.a = a;
            return c;
        }

        public static Color Shade(this Color c, float mul)
        {
            return new Color(c.r * mul, c.g * mul, c.b * mul, c.a);
        }

        public static float Luminance(this Color c) => c.r * 0.3f + c.g * 0.59f + c.b * 0.11f;
    }
}
