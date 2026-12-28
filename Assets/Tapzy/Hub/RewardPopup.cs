using System;
using System.Collections;
using System.Collections.Generic;
using Tapzy.Core;
using Tapzy.UI;
using UnityEngine;
using UnityEngine.UI;

namespace Tapzy.Hub
{
    /// <summary>What a reward popup shows. The backend has already paid it.</summary>
    public class Prize
    {
        public string title, note;
        public int coins, diamonds, embers;
        /// <summary>A skin that comes with it, or on its own when one was bought.</summary>
        public SkinDef skin;
        /// <summary>The button's word when nothing flies to a balance.</summary>
        public string button = "Collect";
        /// <summary>It comes out of a chest, which shakes and bursts open first.</summary>
        public bool chest;
        /// <summary>Confetti and a fanfare: the jackpot, the month's last chest.</summary>
        public bool big;
    }

    /// <summary>
    /// The full-screen reward moment: a chest shakes and bursts open (or a win is simply shown), the rewards rise out of
    /// it, and Collect sends them flying to the balance.
    /// </summary>
    public class RewardPopup : MonoBehaviour
    {
        HubController hub;
        Prize prize;
        Action closed;
        RectTransform root, stage;
        readonly List<(Icon icon, int amount, RectTransform at)> items = new List<(Icon, int, RectTransform)>();
        bool collected;

        public static void Show(HubController hub, Prize prize, Action closed = null)
        {
            var root = Ui.Fill(hub.PopupLayer, "Reward");
            var show = root.gameObject.AddComponent<RewardPopup>();
            show.hub = hub;
            show.prize = prize;
            show.closed = closed;
            show.root = root;
            Ui.Dim(root, 0.96f);
            show.stage = Ui.Column(root, "Stage");
            // until it is collected the balance behind shows what the player had
            hub.Purse.Hold(Icon.Coin, prize.coins);
            hub.Purse.Hold(Icon.Diamond, prize.diamonds);
            hub.Purse.Hold(Icon.Flame, prize.embers);
            show.StartCoroutine(show.Play());
        }

        void OnDestroy()
        {
            if (collected || hub == null) return;
            hub.Purse.Land(Icon.Coin, prize.coins, false);
            hub.Purse.Land(Icon.Diamond, prize.diamonds, false);
            hub.Purse.Land(Icon.Flame, prize.embers, false);
        }

        IEnumerator Play()
        {
            var rays = HubFx.Rays(stage, new Vector2(0f, prize.chest ? 0f : 110f), 1500f, Theme.Coin.Alpha(prize.chest ? 0f : 0.4f));
            var title = Ui.Label(stage, prize.title, 108, prize.big ? Theme.Coin : Theme.Text, new Vector2(0f, 640f), new Vector2(1000f, 150f), bold: true);
            Ui.FitLine(title, 60);
            title.gameObject.AddComponent<PopIn>().from = 0.6f;
            if (!string.IsNullOrEmpty(prize.note))
                Ui.Fit(Kit.Strong(stage, prize.note, 42, Theme.TextDim, new Vector2(0f, 540f), new Vector2(940f, 60f), TextAnchor.MiddleCenter), 28);

            var rise = new Vector2(0f, 110f);
            if (prize.chest)
            {
                rise = new Vector2(0f, 300f);
                var spot = new Vector2(0f, -260f);
                var chest = Kit.Draw(stage, Icon.Chest, spot, 460f);
                chest.gameObject.AddComponent<PopIn>().from = 0.5f;
                yield return new WaitForSecondsRealtime(0.4f);

                // it shakes harder and harder...
                const float shake = 0.85f;
                var knocks = 0;
                for (var t = 0f; t < shake; t += Mathf.Min(Time.unscaledDeltaTime, 0.05f))
                {
                    var k = t / shake;
                    chest.localEulerAngles = new Vector3(0f, 0f, Mathf.Sin(t * 46f) * Mathf.Lerp(2f, 9f, k));
                    chest.SetScale(1f + 0.12f * k);
                    chest.SetPos(spot + new Vector2(0f, Mathf.Abs(Mathf.Sin(t * 23f)) * 16f * k));
                    rays.color = Theme.Coin.Alpha(0.35f * k);
                    if (k * 6f > knocks)
                    {
                        Sfx.Play(Cue.Clack, 0.45f + 0.3f * k, 0.9f + 0.4f * k, false);
                        Haptics.Ramp(knocks);
                        knocks++;
                    }
                    yield return null;
                }

                // ...and bursts open
                Destroy(chest.gameObject);
                chest = Kit.Draw(stage, Icon.ChestOpen, spot, 500f);
                chest.gameObject.AddComponent<PopIn>().from = 1.3f;
                rays.color = Theme.Coin.Alpha(0.5f);
                var flash = Ui.Box(stage, Color.white, spot + new Vector2(0f, 60f), new Vector2(1300f, 1300f), null, false);
                flash.sprite = Plates.Glow;
                StartCoroutine(Fade(flash));
                HubFx.Burst(stage, prize.diamonds > 0 ? Icon.Diamond : Icon.Coin, spot + new Vector2(0f, 80f), 16);
                HubFx.Burst(stage, Icon.Star, spot + new Vector2(0f, 80f), 6);
                Sfx.Play(Cue.PowerUp, 0.8f);
                Sfx.Play(Cue.Glass, 0.7f);
                Haptics.Strong();
                Items(spot + new Vector2(0f, 60f), rise);
            }
            else
            {
                Sfx.Play(Cue.Jingle, 0.8f);
                Haptics.Medium();
                Items(rise, rise);
            }
            if (prize.big)
            {
                HubFx.Confetti(root, 90);
                Sfx.Play(Cue.Win, 0.9f);
                Haptics.Celebrate();
            }

            yield return new WaitForSecondsRealtime(0.75f);
            var collect = Kit.Btn(stage, prize.button, Theme.Good, new Vector2(0f, -650f), new Vector2(640f, 150f), Collect, null, 64);
            collect.gameObject.AddComponent<PopIn>().from = 0.4f;
        }

        /// <summary>The rewards side by side: a big icon, how many, and what they are.</summary>
        void Items(Vector2 from, Vector2 to)
        {
            var list = new List<(Icon icon, int amount, string noun, Color ink)>();
            if (prize.diamonds > 0) list.Add((Icon.Diamond, prize.diamonds, prize.diamonds == 1 ? "diamond" : "diamonds", Theme.Diamond));
            if (prize.coins > 0) list.Add((Icon.Coin, prize.coins, "coins", Theme.Coin));
            if (prize.embers > 0) list.Add((Icon.Flame, prize.embers, prize.embers == 1 ? "Ember" : "Embers", Theme.Flame));
            if (prize.skin != null) list.Add((Icon.Star, 0, prize.skin.name, Theme.Text));
            var alone = list.Count == 1;
            for (var i = 0; i < list.Count; i++)
            {
                var (icon, amount, noun, ink) = list[i];
                var node = Ui.Node(stage, "Reward " + icon, from, new Vector2(320f, 400f));
                var pic = amount > 0 ? Kit.Draw(node, icon, new Vector2(0f, 70f), alone ? 280f : 210f)
                    : SkinArt.Draw(node, prize.skin, new Vector2(0f, alone ? 110f : 70f), alone ? 420f : 230f);
                if (amount > 0)
                {
                    var number = Ui.Label(node, "+" + amount, alone ? 140 : 104, ink, new Vector2(0f, alone ? -150f : -100f), new Vector2(560f, 170f), bold: true);
                    CountUp.Run(number, 0, amount, 0.6f, "+", ticks: true);
                }
                Ui.FitLine(Kit.Strong(node, noun, amount == 0 && alone ? 64 : 44, Theme.Text, new Vector2(0f, amount == 0 ? alone ? -190f : -100f : alone ? -245f : -185f), new Vector2(alone ? 700f : 310f, amount == 0 && alone ? 90f : 60f), TextAnchor.MiddleCenter), 28);
                StartCoroutine(Rise(node, from, to + new Vector2((i - (list.Count - 1) * 0.5f) * 330f, 0f), i * 0.09f));
                if (amount > 0) items.Add((icon, amount, pic));
            }
        }

        static IEnumerator Rise(RectTransform node, Vector2 from, Vector2 to, float delay)
        {
            node.SetScale(0f);
            yield return new WaitForSecondsRealtime(delay);
            for (var t = 0f; t < 0.45f; t += Mathf.Min(Time.unscaledDeltaTime, 0.05f))
            {
                var k = t / 0.45f;
                var e = 1f + 2.2f * Mathf.Pow(k - 1f, 3f) + 1.2f * Mathf.Pow(k - 1f, 2f); // a little past the mark, then back
                node.SetPos(Vector2.LerpUnclamped(from, to, e));
                node.SetScale(Mathf.LerpUnclamped(0.2f, 1f, e));
                yield return null;
            }
            node.SetPos(to);
            node.SetScale(1f);
        }

        static IEnumerator Fade(Image flash)
        {
            for (var t = 0f; t < 0.3f; t += Mathf.Min(Time.unscaledDeltaTime, 0.05f))
            {
                flash.color = Color.white.Alpha(1f - t / 0.3f);
                flash.SetScale(1f + t * 1.5f);
                yield return null;
            }
            Destroy(flash.gameObject);
        }

        void Collect()
        {
            if (collected) return;
            collected = true;
            var from = items.ConvertAll(i => HubFx.ScreenPos(i.at));
            Destroy(root.gameObject);
            closed?.Invoke();
            for (var i = 0; i < items.Count; i++) HubFx.Fly(hub, items[i].icon, items[i].amount, from[i], i * 0.1f, true);
        }
    }
}
