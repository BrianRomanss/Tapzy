using UnityEngine;

namespace Tapzy.UI
{
    /// <summary>
    /// The single visual style every screen and every mini-game shares (GDD v2): deep indigo
    /// backgrounds, saturated candy colours for rewards, chunky rounded buttons with a darker
    /// bottom edge so they look pressable.
    /// </summary>
    public static class Theme
    {
        /// <summary>Hub background, top of the gradient (#1B1640 to #2A1F5C).</summary>
        public static readonly Color Bg = Hex("1B1640");
        public static readonly Color BgBottom = Hex("2A1F5C");
        /// <summary>Background behind gameplay.</summary>
        public static readonly Color GameBg = Hex("1B1640");
        /// <summary>Surface: cards, tiles, popups.</summary>
        public static readonly Color Panel = Hex("352A73");
        /// <summary>Raised or inset surface: tracks, unselected chips, input fields.</summary>
        public static readonly Color PanelLight = Hex("4A3D99");
        /// <summary>Darker inset: progress-bar tracks, badges, the tab bar.</summary>
        public static readonly Color Inset = Hex("231A52");
        /// <summary>Main call-to-action colour: coin gold.</summary>
        public static readonly Color Primary = Hex("FFC233");
        public static readonly Color Coin = Hex("FFC233");
        public static readonly Color Diamond = Hex("3FE0F5");
        public static readonly Color Flame = Hex("FF7A2F");
        /// <summary>Secondary buttons ("Go"), selected outlines.</summary>
        public static readonly Color Accent = Hex("7B61FF");
        public static readonly Color Good = Hex("3DDC84");
        public static readonly Color Bad = Hex("FF4D6D");
        public static readonly Color Text = Color.white;
        public static readonly Color TextDim = Hex("B9B0E8");
        public static readonly Color Dark = Hex("1B1640");
        public static readonly Color Outline = Color.black;

        /// <summary>Corner radii in 1080-wide units (the GDD's 16 px and 24 px at 360 wide, times 3).</summary>
        public const float CardRadius = 48f, ButtonRadius = 72f;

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
