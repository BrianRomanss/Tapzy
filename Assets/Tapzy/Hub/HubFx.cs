using System;
using Tapzy.UI;
using UnityEngine;
using UnityEngine.UI;

namespace Tapzy.Hub
{
    /// <summary>Small hub effects from the GDD's feedback notes: coin bursts, a shaking chest, pop-ins, the spinning wheel.</summary>
    public static class HubFx
    {
        /// <summary>Gold coins burst out of a point and drift up (check-in stamp, jackpot shower).</summary>
        public static void CoinBurst(RectTransform layer, Vector2 screenPoint, int count = 16, Color? colour = null)
        {
            RectTransformUtility.ScreenPointToLocalPointInRectangle(layer, screenPoint, null, out var local);
            for (var i = 0; i < count; i++)
            {
                var coin = Kit.Draw(layer, colour.HasValue ? Icon.Diamond : Icon.Coin, local, UnityEngine.Random.Range(44f, 70f), colour);
                var p = coin.gameObject.AddComponent<Particle>();
                var a = UnityEngine.Random.Range(0f, Mathf.PI * 2f);
                var speed = UnityEngine.Random.Range(500f, 1200f);
                p.velocity = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * speed + new Vector2(0f, 500f);
                p.life = UnityEngine.Random.Range(0.7f, 1.1f);
            }
            if (colour.HasValue)
            {
                // diamonds ring like glass over a rising sweep
                Sfx.Play(Cue.Glass, 0.8f);
                Sfx.Play(Cue.PowerUp, 0.6f);
            }
            else Sfx.Coin();
            if (count >= 30) Sfx.Play(Cue.Win, 0.9f); // a jackpot gets the fanfare
        }

        public static Vector2 ScreenPos(Component c) => RectTransformUtility.WorldToScreenPoint(null, c.transform.position);

        class Particle : MonoBehaviour
        {
            public Vector2 velocity;
            public float life;
            float age;
            Graphic[] graphics;

            void Start() => graphics = GetComponentsInChildren<Graphic>();

            void Update()
            {
                var dt = Time.unscaledDeltaTime;
                age += dt;
                velocity += new Vector2(0f, -1800f) * dt;
                var rt = (RectTransform)transform;
                rt.anchoredPosition += velocity * dt;
                rt.localEulerAngles += new Vector3(0f, 0f, 360f * dt);
                var a = 1f - Mathf.Clamp01((age - life * 0.5f) / (life * 0.5f));
                foreach (var g in graphics) g.color = g.color.Alpha(a);
                if (age >= life) Destroy(gameObject);
            }
        }
    }

    /// <summary>A gentle side-to-side wiggle every couple of seconds: "this chest is one check-in away".</summary>
    public class Wiggle : MonoBehaviour
    {
        void Update()
        {
            var t = Time.unscaledTime % 1.8f;
            var angle = t < 0.5f ? Mathf.Sin(t * Mathf.PI * 8f) * 9f * (1f - t / 0.5f) : 0f;
            transform.localEulerAngles = new Vector3(0f, 0f, angle);
        }
    }

    /// <summary>Scales in from big to normal once: a restored day "glued back", a stamped check-in.</summary>
    public class PopIn : MonoBehaviour
    {
        public float from = 1.5f;
        float age;

        void Update()
        {
            age += Time.unscaledDeltaTime;
            var k = Mathf.Clamp01(age / 0.35f);
            var s = Mathf.Lerp(from, 1f, 1f - (1f - k) * (1f - k));
            transform.localScale = new Vector3(s, s, 1f);
            if (k >= 1f) Destroy(this);
        }
    }

    /// <summary>
    /// Turns the daily-spin wheel to a wedge the server already picked. It accelerates, ticks past
    /// each peg with a click that slows with the wheel, bends the pointer on every peg, and the last
    /// two seconds slow right down.
    /// </summary>
    public class SpinWheel : MonoBehaviour
    {
        public RectTransform pointer;
        float from, to, age, duration, lastPeg, bend;
        Action done;
        bool running;

        public const float WedgeAngle = 45f;

        /// <summary>Spins so the centre of <paramref name="wedge"/> (clockwise from the top) ends under the pointer.</summary>
        public void Spin(int wedge, Action finished)
        {
            from = transform.localEulerAngles.z;
            var jitter = UnityEngine.Random.Range(-WedgeAngle * 0.3f, WedgeAngle * 0.3f);
            var target = wedge * WedgeAngle + WedgeAngle * 0.5f + jitter;
            to = from + 360f * 5f + Mathf.Repeat(target - from, 360f);
            age = 0f;
            duration = 5f;
            lastPeg = Mathf.Floor(from / WedgeAngle);
            done = finished;
            running = true;
        }

        void Update()
        {
            if (bend > 0f)
            {
                bend = Mathf.Max(0f, bend - Time.unscaledDeltaTime * 90f);
                if (pointer != null) pointer.localEulerAngles = new Vector3(0f, 0f, 45f + bend);
            }
            if (!running) return;
            age += Time.unscaledDeltaTime;
            var k = Mathf.Clamp01(age / duration);
            // a short wind-up, then a long ease-out whose tail crawls
            var eased = k < 0.08f ? 0.5f * (k / 0.08f) * (k / 0.08f) * 0.08f : 0.04f + 0.96f * (1f - Mathf.Pow(1f - (k - 0.08f) / 0.92f, 4f));
            var z = Mathf.Lerp(from, to, eased);
            transform.localEulerAngles = new Vector3(0f, 0f, z);

            var peg = Mathf.Floor(z / WedgeAngle);
            if (peg != lastPeg)
            {
                lastPeg = peg;
                bend = 14f;
                Sfx.Play(Cue.Tick, 0.45f, 1.35f - 0.45f * k, false); // each peg clicks, lower as the wheel slows
            }
            if (k < 1f) return;
            running = false;
            done?.Invoke();
        }
    }
}
