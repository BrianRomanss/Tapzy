using System;
using Tapzy.UI;
using UnityEngine;
using UnityEngine.UI;

namespace Tapzy.Hub
{
    /// <summary>
    /// Hub effects: rewards that fly to the balance pills, bursts, confetti, turning light rays, a wiggling chest,
    /// pop-ins and the spinning wheel.
    /// </summary>
    public static class HubFx
    {
        // ---------- rewards flying to the balance ----------

        /// <summary>
        /// A reward pops out of a point on the screen and flies to its balance pill, which counts up as it lands.
        /// Only shows what the backend has already paid. Pass held when the purse was told about it earlier.
        /// </summary>
        public static void Fly(HubController hub, Icon icon, int amount, Vector2 screenFrom, float delay = 0f, bool held = false) =>
            Launch(hub, icon, amount, null, screenFrom, delay, held);

        /// <summary>The same, from wherever this object is when the delay is over.</summary>
        public static void Fly(HubController hub, Icon icon, int amount, Component from, float delay) => Launch(hub, icon, amount, from, ScreenPos(from), delay, false);

        /// <summary>Everything one action paid, side by side from one point.</summary>
        public static void FlyAll(HubController hub, Vector2 screenFrom, int coins, int diamonds, int embers)
        {
            var kinds = (coins > 0 ? 1 : 0) + (diamonds > 0 ? 1 : 0) + (embers > 0 ? 1 : 0);
            if (kinds == 0) return;
            const float gap = 210f;
            var layer = hub.FxLayer;
            var at = Local(layer, screenFrom);
            var room = Mathf.Max(0f, Ui.W * 0.5f - 90f - gap * (kinds - 1) * 0.5f); // keep the whole row on the screen
            at.x = Mathf.Clamp(at.x, -room, room);
            var i = 0;
            void One(Icon icon, int amount)
            {
                if (amount <= 0) return;
                var p = at + new Vector2((i - (kinds - 1) * 0.5f) * gap, 0f);
                Fly(hub, icon, amount, RectTransformUtility.WorldToScreenPoint(null, layer.TransformPoint(p)), i * 0.1f);
                i++;
            }
            One(Icon.Diamond, diamonds);
            One(Icon.Coin, coins);
            One(Icon.Flame, embers);
        }

        static void Launch(HubController hub, Icon icon, int amount, Component origin, Vector2 screenFrom, float delay, bool held)
        {
            if (amount <= 0) return;
            if (!held) hub.Purse.Hold(icon, amount);
            var f = Ui.Fill(hub.FxLayer, "Flight " + icon).gameObject.AddComponent<Flight>();
            f.hub = hub;
            f.icon = icon;
            f.left = amount;
            f.origin = origin;
            f.from = Local(hub.FxLayer, screenFrom);
            f.age = -delay;
        }

        static Color Ink(Icon icon) => icon == Icon.Diamond ? Theme.Diamond : icon == Icon.Flame ? Theme.Flame : Theme.Coin;

        static Vector2 Local(RectTransform layer, Vector2 screen)
        {
            RectTransformUtility.ScreenPointToLocalPointInRectangle(layer, screen, null, out var local);
            return local;
        }

        public static Vector2 ScreenPos(Component c) => RectTransformUtility.WorldToScreenPoint(null, c.transform.position);

        class Flight : MonoBehaviour
        {
            const float Burst = 0.3f, Trip = 0.5f, Step = 0.05f;

            public HubController hub;
            public Icon icon;
            public int left; // not landed yet
            public Component origin;
            public Vector2 from;
            public float age;

            RectTransform[] pieces;
            Vector2[] spread;
            int landed;

            void Update()
            {
                age += Mathf.Min(Time.unscaledDeltaTime, 0.05f);
                var layer = (RectTransform)transform;
                if (age < 0f)
                {
                    if (origin != null) from = Local(layer, ScreenPos(origin));
                    return;
                }
                if (pieces == null) Pop();

                var target = hub.Purse.Target(icon, out var screen) ? Local(layer, screen) : new Vector2(0f, layer.rect.height * 0.5f + 80f);
                for (var i = landed; i < pieces.Length; i++)
                {
                    var rt = pieces[i];
                    var rest = from + spread[i];
                    var leave = Burst + 0.12f + i * Step;
                    if (age < leave)
                    {
                        var b = Mathf.Clamp01(age / Burst);
                        b = 1f - (1f - b) * (1f - b);
                        rt.anchoredPosition = from + spread[i] * b;
                        rt.SetScale(Mathf.Lerp(0.3f, 1f, b));
                        continue;
                    }
                    var k = Mathf.Clamp01((age - leave) / Trip);
                    var e = k * k * (3f - 2f * k);
                    // a bow to the side, so a group arrives as a stream instead of a line
                    var bow = Vector2.Perpendicular(target - rest).normalized * (spread[i].x * 0.9f);
                    rt.anchoredPosition = Vector2.Lerp(rest, target, e) + bow * Mathf.Sin(e * Mathf.PI);
                    rt.SetScale(Mathf.Lerp(1f, 0.7f, e));
                }
                // they land in order, so the first still flying is always the next to arrive
                while (landed < pieces.Length && age >= Burst + 0.12f + landed * Step + Trip)
                {
                    Destroy(pieces[landed].gameObject);
                    landed++;
                    var share = landed == pieces.Length ? left : Mathf.Max(1, left / (pieces.Length - landed + 1));
                    share = Mathf.Min(share, left);
                    left -= share;
                    hub.Purse.Land(icon, share);
                    Sfx.Play(icon == Icon.Coin ? Cue.Coin : Cue.Tick, 0.5f, 0.95f + 0.5f * landed / pieces.Length, false);
                    Haptics.Tick();
                }
                if (landed >= pieces.Length) Destroy(gameObject);
            }

            void Pop()
            {
                var n = icon == Icon.Coin ? Mathf.Clamp(4 + left / 12, 5, 14) : Mathf.Clamp(left, 1, 10);
                pieces = new RectTransform[n];
                spread = new Vector2[n];
                for (var i = 0; i < n; i++)
                {
                    var a = (i + UnityEngine.Random.Range(0.1f, 0.9f)) / n * Mathf.PI * 2f;
                    spread[i] = n == 1 ? Vector2.zero : new Vector2(Mathf.Cos(a), Mathf.Sin(a) * 0.8f) * UnityEngine.Random.Range(60f, 130f);
                    pieces[i] = Kit.Draw(transform, icon, from, UnityEngine.Random.Range(64f, 80f));
                }
                var label = Ui.Label(transform, "+" + left.ToString("N0"), 92, Ink(icon), from + new Vector2(0f, 120f), new Vector2(400f, 120f), bold: true);
                label.transform.SetParent(transform.parent, true); // the number outlives the last coin
                label.gameObject.AddComponent<RiseAndFade>();
                Sfx.Play(icon == Icon.Diamond ? Cue.Glass : Cue.Coin, 0.8f);
                Haptics.Light();
            }

            void OnDestroy()
            {
                if (left > 0 && hub != null) hub.Purse.Land(icon, left, false);
            }
        }

        /// <summary>A number that floats up and disappears: "+50".</summary>
        class RiseAndFade : MonoBehaviour
        {
            float age;
            Vector2 home;
            CanvasGroup group;

            void Start()
            {
                home = this.GetPos();
                group = gameObject.AddComponent<CanvasGroup>();
                group.blocksRaycasts = false;
            }

            void Update()
            {
                age += Mathf.Min(Time.unscaledDeltaTime, 0.05f);
                this.SetPos(home + new Vector2(0f, 70f * Mathf.Sqrt(Mathf.Clamp01(age / 1.1f))));
                this.SetScale(Mathf.Min(1f, 0.5f + age * 4f));
                group.alpha = Mathf.Clamp01((1.1f - age) / 0.35f);
                if (age >= 1.1f) Destroy(gameObject);
            }
        }

        // ---------- bursts and confetti ----------

        /// <summary>Icons burst out of a point, tumble and fade: what sprays from an opening chest.</summary>
        public static void Burst(RectTransform layer, Icon icon, Vector2 local, int count)
        {
            for (var i = 0; i < count; i++)
            {
                var p = Kit.Draw(layer, icon, local, UnityEngine.Random.Range(44f, 76f)).gameObject.AddComponent<Particle>();
                var a = UnityEngine.Random.Range(0f, Mathf.PI * 2f);
                p.velocity = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * UnityEngine.Random.Range(500f, 1300f) + new Vector2(0f, 600f);
                p.gravity = 1800f;
                p.spin = UnityEngine.Random.Range(-420f, 420f);
                p.life = UnityEngine.Random.Range(0.8f, 1.3f);
            }
        }

        /// <summary>Paper confetti raining over the whole screen: a win, a new best, the jackpot.</summary>
        public static void Confetti(RectTransform layer, int count = 70)
        {
            float w = Mathf.Max(Ui.W, layer.rect.width), h = Mathf.Max(Ui.H, layer.rect.height);
            for (var i = 0; i < count; i++)
            {
                var pos = new Vector2(UnityEngine.Random.Range(-w, w) * 0.5f, h * 0.5f + UnityEngine.Random.Range(20f, 700f));
                var size = new Vector2(UnityEngine.Random.Range(16f, 26f), UnityEngine.Random.Range(28f, 42f));
                var box = Ui.Box(layer, Theme.Palette[i % Theme.Palette.Length], pos, size, null, false);
                box.SetRot(UnityEngine.Random.Range(0f, 360f));
                var p = box.gameObject.AddComponent<Particle>();
                p.velocity = new Vector2(UnityEngine.Random.Range(-160f, 160f), UnityEngine.Random.Range(-560f, -240f));
                p.gravity = 380f;
                p.spin = UnityEngine.Random.Range(-560f, 560f);
                p.life = UnityEngine.Random.Range(2.4f, 3.2f);
            }
        }

        class Particle : MonoBehaviour
        {
            public Vector2 velocity;
            public float life, gravity, spin;
            float age;
            Graphic[] graphics;

            void Start() => graphics = GetComponentsInChildren<Graphic>();

            void Update()
            {
                var dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
                age += dt;
                velocity += new Vector2(0f, -gravity) * dt;
                this.SetPos(this.GetPos() + velocity * dt);
                transform.localEulerAngles += new Vector3(0f, 0f, spin * dt);
                var a = 1f - Mathf.Clamp01((age - life * 0.6f) / (life * 0.4f));
                foreach (var g in graphics) g.color = g.color.Alpha(a);
                if (age >= life) Destroy(gameObject);
            }
        }

        // ---------- light ----------

        /// <summary>Slowly turning light rays, for behind something worth celebrating.</summary>
        public static Image Rays(Transform parent, Vector2 pos, float size, Color colour, Vector2? anchor = null, float speed = 14f)
        {
            var rays = Ui.Box(parent, colour, pos, new Vector2(size, size), anchor, false);
            rays.name = "Turning rays";
            rays.sprite = Plates.Burst;
            rays.gameObject.AddComponent<Turn>().speed = speed;
            return rays;
        }
    }

    /// <summary>Turns forever at a steady speed (degrees a second).</summary>
    public class Turn : MonoBehaviour
    {
        public float speed = 14f;

        void Update() => transform.localEulerAngles += new Vector3(0f, 0f, -speed * Time.unscaledDeltaTime);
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

    /// <summary>Settles from a bigger (or smaller) size to normal once: a stamped day, a landed coin, a popup.</summary>
    public class PopIn : MonoBehaviour
    {
        public float from = 1.5f;
        /// <summary>Seconds to wait first; the object stays invisible until then.</summary>
        public float delay;
        float age;

        public void Restart(float size)
        {
            from = size;
            age = 0f;
        }

        void Start()
        {
            if (delay > 0f) transform.localScale = Vector3.zero;
        }

        void Update()
        {
            if (delay > 0f)
            {
                delay -= Mathf.Min(Time.unscaledDeltaTime, 0.05f);
                return;
            }
            age += Mathf.Min(Time.unscaledDeltaTime, 0.05f);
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
        public RectTransform pointer; // turns about its top
        float from, to, age, duration, lastPeg, bend;
        Action done;

        public const float WedgeAngle = 45f;

        public bool Turning { get; private set; }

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
            Turning = true;
        }

        void Update()
        {
            if (bend > 0f)
            {
                bend = Mathf.Max(0f, bend - Time.unscaledDeltaTime * 110f);
                if (pointer != null) pointer.localEulerAngles = new Vector3(0f, 0f, -bend); // pushed along by the peg
            }
            if (!Turning) return;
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
                bend = 20f;
                Sfx.Play(Cue.Tick, 0.45f, 1.35f - 0.45f * k, false); // each peg clicks, lower as the wheel slows
                Haptics.Tick();
            }
            if (k < 1f) return;
            Turning = false;
            done?.Invoke();
        }
    }

    /// <summary>The lamps round the wheel: they take turns while it rests, race while it turns and flash together on a win.</summary>
    public class Lamps : MonoBehaviour
    {
        public Image[] lamps;
        public SpinWheel wheel;
        /// <summary>Seconds of flashing left.</summary>
        public float party;

        void Update()
        {
            if (lamps == null) return;
            party = Mathf.Max(0f, party - Time.unscaledDeltaTime);
            var step = Mathf.FloorToInt(Time.unscaledTime * (party > 0f ? 9f : wheel != null && wheel.Turning ? 12f : 1.6f));
            for (var i = 0; i < lamps.Length; i++)
            {
                var on = party > 0f ? step % 2 == 0 : (i + step) % 2 == 0;
                lamps[i].color = on ? Color.white : Theme.Flame;
            }
        }
    }
}
