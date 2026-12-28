using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Tapzy.UI
{
    /// <summary>A button that gives under the finger: it shrinks while held and springs back when let go.</summary>
    public class Squash : MonoBehaviour, IPointerDownHandler, IPointerUpHandler
    {
        /// <summary>Size while held. Big cards use a value closer to 1.</summary>
        public float held = 0.93f;

        Vector3 rest;
        Pulse pulse;
        Selectable control;
        float age = -1f; // seconds since release; negative while idle or held
        bool down;

        public void OnPointerDown(PointerEventData e)
        {
            if (control == null) control = GetComponent<Selectable>();
            if (control != null && !control.IsInteractable()) return;
            if (!down && age < 0f)
            {
                pulse = GetComponent<Pulse>();
                rest = pulse != null ? Vector3.one : transform.localScale;
                if (pulse != null) pulse.enabled = false;
            }
            down = true;
            age = -1f;
            transform.localScale = new Vector3(rest.x * held, rest.y * held, 1f);
        }

        public void OnPointerUp(PointerEventData e)
        {
            if (!down) return;
            down = false;
            age = 0f;
        }

        void Update()
        {
            if (down || age < 0f) return;
            age += Time.unscaledDeltaTime;
            var k = Mathf.Clamp01(age / 0.28f);
            // back past full size once, then settle
            var s = 1f + (held - 1f) * Mathf.Cos(k * Mathf.PI * 1.5f) * (1f - k);
            transform.localScale = new Vector3(rest.x * s, rest.y * s, 1f);
            if (k >= 1f) Settle();
        }

        void OnDisable()
        {
            if (down || age >= 0f) Settle();
        }

        void Settle()
        {
            down = false;
            age = -1f;
            transform.localScale = rest;
            if (pulse != null) pulse.enabled = true;
        }
    }

    /// <summary>Slides a screen in from one side while it fades up. Call <see cref="Play"/>; it cleans up after itself.</summary>
    public class SlideIn : MonoBehaviour
    {
        const float Seconds = 0.22f;
        RectTransform rt;
        CanvasGroup group;
        float from, age;

        /// <summary>Starts from this many units to the right (negative: left) of where the screen belongs.</summary>
        public static void Play(RectTransform target, float from)
        {
            var s = target.GetComponent<SlideIn>();
            if (s == null) s = target.gameObject.AddComponent<SlideIn>();
            s.rt = target;
            s.group = target.GetComponent<CanvasGroup>();
            if (s.group == null) s.group = target.gameObject.AddComponent<CanvasGroup>();
            s.from = from;
            s.age = 0f;
            s.enabled = true;
            s.Place(0f);
        }

        void Update()
        {
            // a slow first frame (a screen being built) must not eat the whole slide
            age += Mathf.Min(Time.unscaledDeltaTime, 0.034f);
            var k = Mathf.Clamp01(age / Seconds);
            Place(k);
            if (k >= 1f) enabled = false;
        }

        void Place(float k)
        {
            var left = (1f - k) * (1f - k) * (1f - k);
            rt.anchoredPosition = new Vector2(from * left, rt.anchoredPosition.y);
            group.alpha = Mathf.Clamp01(k * 1.6f);
        }
    }

    /// <summary>Floats a picture gently up and down with a slight sway, so the main card feels alive.</summary>
    public class Bob : MonoBehaviour
    {
        public float height = 7f, sway = 1.4f;
        RectTransform rt;
        Vector2 home;

        void Awake()
        {
            rt = (RectTransform)transform;
            home = rt.anchoredPosition;
        }

        void Update()
        {
            var t = Time.unscaledTime;
            rt.anchoredPosition = home + new Vector2(0f, Mathf.Sin(t * 1.9f) * height);
            rt.localEulerAngles = new Vector3(0f, 0f, Mathf.Sin(t * 1.3f) * sway);
        }
    }

    /// <summary>A small star that brightens and dims slowly, for backgrounds.</summary>
    public class Twinkle : MonoBehaviour
    {
        public float offset;
        Graphic graphic;

        void Awake() => graphic = GetComponent<Graphic>();

        void Update()
        {
            var k = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 1.6f + offset);
            graphic.color = graphic.color.Alpha(0.35f + 0.65f * k);
            transform.localScale = Vector3.one * (0.8f + 0.2f * k);
        }
    }
}
