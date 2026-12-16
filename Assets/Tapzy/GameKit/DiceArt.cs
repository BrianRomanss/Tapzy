using Tapzy.UI;
using UnityEngine;
using UnityEngine.UI;

namespace Tapzy.GameKit
{
    /// <summary>
    /// The rendered die shared by Ludo and Snakes &amp; Ladders (Tools/Blender/dice_tokens.py):
    /// dice_1..dice_6 at rest and dice_roll_00..11, a tumble loop. Each call returns false while the
    /// art is missing, and the game then draws its code-made die with pips instead.
    /// </summary>
    public static class DiceArt
    {
        public const int RollFrames = 12;

        /// <summary>True when the rendered faces are in the project.</summary>
        public static bool Ready => Art.Has("dice_1");

        /// <param name="tint">The equipped dice skin's colour (white for the default dice).</param>
        public static bool ShowFace(Image box, int value, Color? tint = null) =>
            Use(box, Art.Get("dice_" + Mathf.Clamp(value, 1, 6)), tint ?? Color.white);

        /// <summary>Shows tumble frame <paramref name="frame"/> (any number; it wraps).</summary>
        public static bool ShowTumble(Image box, int frame, Color? tint = null) =>
            Use(box, Art.Get("dice_roll_" + (((frame % RollFrames) + RollFrames) % RollFrames).ToString("00")), tint ?? Color.white);

        static bool Use(Image box, Sprite sprite, Color tint)
        {
            if (sprite == null) return false;
            box.sprite = sprite;
            box.type = Image.Type.Simple;
            box.preserveAspect = true;
            box.color = tint;
            return true;
        }
    }
}
