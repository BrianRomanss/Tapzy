using Tapzy.UI;
using UnityEngine;
using UnityEngine.UI;

namespace Tapzy.Games.BlockFit
{
    /// <summary>
    /// The combo, always in sight between the board and the tray: a step lights up for every piece in a row that cleared
    /// a line, and the badge says what the next clear pays. While a piece hangs over the board it tells what dropping it
    /// there would do: the points it brings, or that it ends the combo. It only shows the combo; the game keeps the score.
    /// </summary>
    sealed class ComboMeter
    {
        public const float Height = 112f;
        const int Steps = 6; // more than anyone needs: nine clears in ten come at the first or second
        const float StepsLeft = -386f, StepsRight = 318f, StepGap = 10f, StepH = 28f, StepY = -26f;

        static readonly Color Empty = Theme.Hex("2B3873"), Asleep = Theme.Hex("5C689E");

        readonly RectTransform root, flame;
        readonly Vector2 home;
        readonly Image flameArt, badge;
        readonly Image[] steps = new Image[Steps];
        readonly Text line, times;
        float level;                  // how many steps are lit, on its way to the real number
        float punch, shake, overLeft, clock;
        int last;

        public ComboMeter(Transform parent, Vector2 pos, float width, Color colour)
        {
            home = pos;
            root = Kit.Plate(parent, colour, pos, new Vector2(width, Height), 32f, null, 0f, false).rectTransform;
            root.name = "Combo";
            var w = (StepsRight - StepsLeft - StepGap * (Steps - 1)) / Steps;
            for (var i = 0; i < Steps; i++)
            {
                var at = new Vector2(StepsLeft + w * 0.5f + i * (w + StepGap), StepY);
                Kit.Shape(root, Empty, at, new Vector2(w, StepH), 12f);
                steps[i] = Kit.Shape(root, ColourOf(i + 1), at, new Vector2(w, StepH), 12f);
                Kit.Shape(steps[i].transform, Color.white.Alpha(0.35f), new Vector2(0f, 6f), new Vector2(w - 22f, 6f), 3f);
                steps[i].SetScale(0f);
            }
            flame = Kit.Draw(root, Icon.Flame, new Vector2(-448f, 6f), 118f);
            flameArt = flame.GetComponent<Image>();
            line = Ui.Label(root, "", 44, Theme.Text, new Vector2((StepsLeft + StepsRight) * 0.5f, 20f), new Vector2(StepsRight - StepsLeft, 60f), bold: true);
            badge = Kit.Plate(root, Asleep, new Vector2(416f, 0f), new Vector2(160f, 86f), 26f, null, 0f, false);
            times = Ui.Label(badge.transform, "", 60, Theme.Text, new Vector2(0f, 3f), new Vector2(160f, 80f), bold: true);
        }

        /// <summary>Yellow for the first step, through orange to red for the last.</summary>
        static Color ColourOf(int combo)
        {
            var k = Mathf.Clamp01((combo - 1f) / (Steps - 1f)) * 2f;
            return k < 1f ? Color.Lerp(Theme.Coin, Theme.Flame, k) : Color.Lerp(Theme.Flame, Theme.Bad, k - 1f);
        }

        /// <summary>The middle of the newest step, for a burst of sparks.</summary>
        public Vector2 Newest => home + steps[Mathf.Clamp(last - 1, 0, Steps - 1)].GetPos();
        public Color Colour => ColourOf(last);

        /// <summary>
        /// Every frame. combo: clears in a row so far. drop: what letting go of the piece now would pay for its lines,
        /// 0 if it would clear none, less than 0 while no piece hangs over a place it fits.
        /// </summary>
        public void Tick(float dt, int combo, int drop)
        {
            clock += dt;
            if (combo > last) punch = 1f;
            else if (combo < last && last >= 2) // one clear on its own ends without a word
            {
                overLeft = 1.1f;
                shake = 1f;
            }
            last = combo;
            punch = Mathf.Max(0f, punch - dt * 3f);
            shake = Mathf.Max(0f, shake - dt * 2.5f);
            overLeft = combo > 0 ? 0f : Mathf.Max(0f, overLeft - dt);
            level = Mathf.MoveTowards(level, Mathf.Min(combo, Steps), dt * (combo > level ? 7f : 16f));

            var ends = drop == 0 && combo > 0;
            var beat = 0.5f + 0.5f * Mathf.Sin(clock * 11f);
            for (var i = 0; i < Steps; i++)
            {
                var on = Mathf.Clamp01(level - i);
                var alpha = ends ? 0.25f + 0.35f * beat : 1f;
                if (drop > 0 && i == combo) // the step this drop would light
                {
                    on = 1f;
                    alpha = 0.25f + 0.45f * beat;
                }
                steps[i].SetScale(on * (i == combo - 1 ? 1f + 0.22f * punch : 1f));
                steps[i].color = ColourOf(i + 1).Alpha(alpha);
            }

            string words;
            Color ink;
            if (drop > 0) (words, ink) = ("Drop it for +" + drop.ToString("N0"), Theme.Coin);
            else if (ends) (words, ink) = ("This ends the combo", Theme.Hex("FFB3C0"));
            else if (overLeft > 0f) (words, ink) = ("Combo over", Theme.TextDim);
            else if (combo > 0) (words, ink) = ("Clear again to keep it!", Theme.Text);
            else (words, ink) = ("Clear a line to start a combo", Theme.TextDim);
            if (line.text != words) line.text = words;
            line.color = ink;

            var next = "x" + (combo + 1);
            if (times.text != next) times.text = next;
            badge.color = combo > 0 ? ColourOf(combo + 1) : Asleep;
            badge.SetScale(1f + 0.3f * punch + (drop > 0 ? 0.06f * beat : 0f));

            // the flame wakes up with the first clear and grows with every other
            var heat = Mathf.Clamp01(level / 4f);
            flameArt.color = combo > 0 ? Color.white : new Color(0.5f, 0.54f, 0.75f, 0.75f);
            flame.SetScale(combo > 0 ? 1f + 0.22f * heat + 0.25f * punch + 0.04f * Mathf.Sin(clock * 9f) : 0.86f);
            root.SetPos(home + new Vector2(Mathf.Sin(clock * 60f) * 9f * shake, 0f));
        }
    }
}
