using System;
using UnityEngine;
using UnityEngine.UI;

namespace Tapzy.UI
{
    /// <summary>An on/off switch: a knob that slides across a track, green when on.</summary>
    public class Switch : MonoBehaviour
    {
        const float Width = 156f, Height = 84f, Travel = 36f;
        static readonly Color OffColour = Theme.Hex("6A6F9C");

        public bool On { get; private set; }
        Image track, knob;
        float at; // 0 off, 1 on

        /// <summary>
        /// A row with an icon, a name and a switch at its right end. The whole row takes the tap.
        /// <paramref name="flip"/> gets the switch after it has moved.
        /// </summary>
        public static Switch Row(Transform parent, Icon icon, string label, bool on, Vector2 pos, Vector2 size, Action<Switch> flip)
        {
            var row = Ui.Node(parent, "Switch " + label, pos, size);
            Kit.Draw(row, icon, new Vector2(-size.x * 0.5f + 70f, 0f), 66f, Theme.Text);
            Ui.FitLine(Kit.Strong(row, label, 44, Theme.Text, new Vector2(-30f, 0f), new Vector2(size.x - 340f, 60f)), 30);
            var s = Ui.Node(row, "Track", new Vector2(size.x * 0.5f - Width * 0.5f - 30f, 0f), new Vector2(Width, Height)).gameObject.AddComponent<Switch>();
            s.track = Kit.Plate(s.transform, OffColour, Vector2.zero, new Vector2(Width, Height), 999f, null, 0f, false);
            Kit.Dot(s.transform, Theme.Outline, Vector2.zero, 74f).transform.SetParent(s.track.transform, false);
            s.knob = s.track.transform.GetChild(0).GetComponent<Image>();
            Kit.Dot(s.knob.transform, Color.white, Vector2.zero, 62f);
            s.On = on;
            s.at = on ? 1f : 0f;
            s.Show();
            Kit.Tap(row, () =>
            {
                s.Set(!s.On);
                flip?.Invoke(s);
            });
            return s;
        }

        /// <summary>Slides to the given side. Does not call the row's action.</summary>
        public void Set(bool on) => On = on;

        void Update()
        {
            var to = On ? 1f : 0f;
            if (Mathf.Approximately(at, to)) return;
            at = Mathf.MoveTowards(at, to, Time.unscaledDeltaTime * 7f);
            Show();
        }

        void Show()
        {
            var k = Mathf.SmoothStep(0f, 1f, at);
            track.color = Color.Lerp(OffColour, Theme.Good, k);
            knob.SetPos(Mathf.Lerp(-Travel, Travel, k), 0f);
        }
    }
}
