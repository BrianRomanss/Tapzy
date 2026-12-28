using Tapzy.Core;
using Tapzy.UI;
using UnityEngine;
using UnityEngine.UI;

namespace Tapzy.Hub
{
    /// <summary>The daily spin (GDD v2 screen 4): a prize wheel that pays coins only. The server picks the wedge before it moves.</summary>
    public static class SpinPage
    {
        const float CardW = 1000f;
        static readonly string[] WedgeColours = { "8C5CFF", "1E94D6", "19B8B0", "57BE4E", "FF8F2B", "F24CB8", "F2505C", "FFC51F" };

        static float restAngle; // the wheel stays where it stopped when the page is redrawn

        public static void Draw(HubController hub, RectTransform root)
        {
            var sp = Services.State.spin;
            var middle = new Vector2(0.5f, 0.62f); // on a tall phone the wheel and buttons keep their share of the page
            HubFx.Rays(root, Vector2.zero, 1500f, new Color(1f, 1f, 1f, 0.16f), middle, 6f);
            Kit.Back(root, hub.Back);
            HubPages.Title(root, "Daily spin", "One free spin every day", 400f);
            hub.Purse.Pill(root, Icon.Coin, new Vector2(240f, -100f), new Vector2(250f, 86f), Ui.Top);
            Kit.IconBtn(root, Icon.Info, Theme.Accent, new Vector2(460f, -100f), 116f, () => HubPopups.Message(hub, "Spin odds", OddsText()), Ui.Top);

            var wheel = Wheel(root, middle, out var lamps, out var middleDisc);

            // one button with the best thing to do now, and what is left today under it
            var low = new Vector2(0.5f, 0.27f);
            var turning = false;
            Button main = null;
            void Go(bool afterAd)
            {
                if (turning) return;
                turning = true;
                hub.Frozen = true;
                if (main != null)
                {
                    main.interactable = false;
                    var pulse = main.GetComponent<Pulse>();
                    if (pulse != null) pulse.enabled = false;
                }
                Services.Daily.SpinWheel(afterAd, reply =>
                {
                    if (!reply.ok)
                    {
                        turning = false;
                        hub.Frozen = false;
                        hub.Toast(reply.message);
                        hub.Redraw();
                        return;
                    }
                    wheel.Spin(reply.wedge, () =>
                    {
                        lamps.party = 1.2f;
                        restAngle = wheel.transform.localEulerAngles.z;
                        hub.StartCoroutine(Won(hub, reply));
                    });
                });
            }

            var canSpin = sp.freeReady || sp.adReady;
            if (canSpin)
            {
                var free = sp.freeReady;
                main = free
                    ? Kit.Btn(root, "Spin free", Theme.Coin, Vector2.zero, new Vector2(CardW, 160f), () => Go(false), low, 70)
                    : Kit.IconLabelBtn(root, "Watch ad, spin again", Icon.Play, Theme.Good, Vector2.zero, new Vector2(CardW, 160f), () => Go(true), low, 58, true);
                main.gameObject.AddComponent<Pulse>().amount = 0.025f;
                Kit.Tap(middleDisc.transform, () => Go(!free));
            }
            else
            {
                var used = Kit.Plate(root, Theme.Inset, Vector2.zero, new Vector2(CardW, 140f), Theme.ButtonRadius, low, 0f, false);
                Kit.Strong(used.transform, "All spins used. New ones at midnight!", 44, Theme.TextDim, Vector2.zero, new Vector2(920f, 60f), TextAnchor.MiddleCenter);
            }
            Chance(root, low, -255f, "Free spin", sp.freeReady);
            Chance(root, low, 255f, "Ad spin", sp.adReady || sp.freeReady);

            var foot = Kit.Card(root, new Vector2(0f, -320f), new Vector2(CardW, 160f), null, low);
            Kit.Draw(foot.transform, Icon.Coin, new Vector2(-405f, 2f), 110f);
            var last = sp.lastCoins > 0 ? (sp.lastWasToday ? "Today you won " : "Last time you won ") + sp.lastCoins + " coins" : "Win up to " + Economy.SpinCoins[Economy.SpinCoins.Length - 1] + " coins";
            Kit.Strong(foot.transform, last, 44, Theme.Text, new Vector2(65f, 28f), new Vector2(780f, 60f));
            Kit.Label(foot.transform, "The wheel pays coins only. Spins reset at midnight.", 32, Theme.TextDim, new Vector2(65f, -28f), new Vector2(780f, 46f));
        }

        static System.Collections.IEnumerator Won(HubController hub, SpinReply reply)
        {
            yield return new WaitForSecondsRealtime(0.7f); // a moment to see where it stopped
            hub.Frozen = false;
            // the new balance goes in first: the popup holds the winnings back until they are collected
            Services.Apply(reply.state);
            var jackpot = reply.wedge == Economy.SpinCoins.Length - 1;
            RewardPopup.Show(hub, new Prize { title = jackpot ? "Jackpot!" : "Nice spin!", coins = reply.coins, big = jackpot });
        }

        /// <summary>One of today's two spins: ready or used.</summary>
        static void Chance(Transform root, Vector2 anchor, float x, string name, bool left)
        {
            var chip = Kit.Plate(root, Theme.Inset, new Vector2(x, -155f), new Vector2(490f, 84f), 999f, anchor, 0f, false);
            Kit.Draw(chip.transform, left ? Icon.Star : Icon.Check, new Vector2(-190f, 1f), 50f, left ? (Color?)null : Theme.TextDim);
            Kit.Strong(chip.transform, name + (left ? ": 1 left" : ": used"), 36, left ? Theme.Text : Theme.TextDim, new Vector2(32f, 1f), new Vector2(370f, 60f), TextAnchor.MiddleCenter);
        }

        /// <summary>The wheel: wedges clockwise from the top, 20 first, the 500 jackpot last; lamps on the rim, a pointer above.</summary>
        static SpinWheel Wheel(Transform root, Vector2 anchor, out Lamps lamps, out Image middle)
        {
            const float size = 800f; // of the coloured wedges
            Big(root, Theme.Outline, size + 116f, anchor);
            Big(root, Theme.Hex("C98A00"), size + 100f, anchor);
            Big(root, Theme.Coin, size + 92f, anchor).SetPos(0f, 5f);
            Big(root, Theme.Outline, size + 14f, anchor);
            var wheel = Ui.Node(root, "Wheel", Vector2.zero, new Vector2(size, size), anchor);
            var n = Economy.SpinCoins.Length;
            for (var i = 0; i < n; i++)
            {
                var wedge = Big(wheel, Theme.Hex(WedgeColours[i % WedgeColours.Length]), size, null);
                wedge.type = Image.Type.Filled;
                wedge.fillMethod = Image.FillMethod.Radial360;
                wedge.fillOrigin = (int)Image.Origin360.Top;
                wedge.fillClockwise = true;
                wedge.fillAmount = 1f / n;
                wedge.SetRot(-i * 360f / n);
            }
            for (var i = 0; i < n; i++)
            {
                // a black line between wedges with a peg at its end
                var turn = -i * 360f / n;
                var line = Ui.Node(wheel, "Line", Vector2.zero, new Vector2(10f, 10f));
                line.SetRot(turn);
                Ui.Box(line, Theme.Outline, new Vector2(0f, size * 0.25f), new Vector2(8f, size * 0.5f), null, false);
                Kit.Dot(line, Theme.Outline, new Vector2(0f, size * 0.5f - 16f), 34f);
                Kit.Dot(line, Color.white, new Vector2(0f, size * 0.5f - 16f), 22f);

                // the prize reads upright when its wedge is under the pointer
                var prize = Ui.Node(wheel, "Prize " + Economy.SpinCoins[i], Vector2.zero, new Vector2(10f, 10f));
                prize.SetRot(turn - 180f / n);
                var jackpot = i == n - 1;
                Ui.Label(prize, Economy.SpinCoins[i].ToString(), jackpot ? 84 : 72, Theme.Text, new Vector2(0f, size * 0.365f), new Vector2(220f, 100f), bold: true);
                Kit.Draw(prize, jackpot ? Icon.Crown : Icon.Coin, new Vector2(0f, size * 0.24f), jackpot ? 104f : 60f + i * 4f);
            }
            wheel.SetRot(restAngle);

            var bulbs = new Image[16];
            for (var i = 0; i < bulbs.Length; i++)
            {
                var a = (i + 0.5f) * Mathf.PI * 2f / bulbs.Length;
                var at = new Vector2(Mathf.Sin(a), Mathf.Cos(a)) * (size * 0.5f + 27f) + new Vector2(0f, 4f);
                Kit.Dot(root, Theme.Outline, at, 32f, anchor);
                bulbs[i] = Kit.Dot(root, Color.white, at, 22f, anchor);
            }

            middle = Kit.Dot(root, Theme.Outline, Vector2.zero, 214f, anchor);
            Kit.Dot(middle.transform, Theme.Coin, Vector2.zero, 198f);
            Kit.Dot(middle.transform, Theme.Accent, Vector2.zero, 160f);
            Ui.Label(middle.transform, "SPIN", 56, Theme.Text, new Vector2(0f, 2f), new Vector2(170f, 80f), bold: true);

            // the pointer hangs over the rim and swings about its top
            var pointer = Ui.Node(root, "Pointer", new Vector2(0f, size * 0.5f + 84f), new Vector2(104f, 130f), anchor);
            pointer.pivot = new Vector2(0.5f, 0.85f);
            var rim = Ui.Box(pointer, Theme.Outline, Vector2.zero, new Vector2(104f, 130f), null, false);
            var face = Ui.Box(pointer, Theme.Bad, new Vector2(0f, 5f), new Vector2(82f, 103f), null, false);
            rim.sprite = face.sprite = Shapes.Pointer;
            Kit.Dot(pointer, Theme.Outline, new Vector2(0f, 28f), 38f);
            Kit.Dot(pointer, Color.white, new Vector2(0f, 28f), 24f);

            var spinner = wheel.gameObject.AddComponent<SpinWheel>();
            spinner.pointer = pointer;
            lamps = wheel.gameObject.AddComponent<Lamps>();
            lamps.lamps = bulbs;
            lamps.wheel = spinner;
            return spinner;
        }

        static Image Big(Transform parent, Color colour, float diameter, Vector2? anchor)
        {
            var disc = Ui.Box(parent, colour, Vector2.zero, new Vector2(diameter, diameter), anchor, false);
            disc.sprite = Kit.BigCircle;
            return disc;
        }

        static string OddsText()
        {
            var t = "The server picks the result before the wheel moves.\n\n";
            for (var i = 0; i < Economy.SpinCoins.Length; i++)
                t += Economy.SpinCoins[i] + " coins: " + Economy.SpinChance[i] + "%\n";
            return t + "\nThe wheel never pays diamonds.";
        }
    }
}
