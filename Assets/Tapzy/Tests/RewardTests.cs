using System.Collections;
using System.Linq;
using NUnit.Framework;
using Tapzy.Contract;
using Tapzy.Core;
using Tapzy.Hub;
using Tapzy.UI;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Tapzy.Tests
{
    /// <summary>
    /// Rewards on their way to the balance pills. Whatever happens on the way (a redraw, a popup closed early, another
    /// reward behind it) the pill must end on the backend's number. Only the screen's copy of the state changes.
    /// </summary>
    public class RewardTests
    {
        HubController hub;

        [UnityTest, Timeout(90000)]
        public IEnumerator RewardsEndOnTheRealBalance()
        {
            SceneManager.LoadScene(Services.BootScene);
            yield return null; // the scene changes on the next frame; until then a hub left by another test is still there
            for (var t = 0f; SceneManager.GetActiveScene().name != Services.HubScene; t += Time.unscaledDeltaTime)
            {
                Assert.Less(t, 20f, "hub loads");
                yield return null;
            }
            yield return null;
            yield return null;
            hub = Object.FindFirstObjectByType<HubController>();
            var original = Services.State;
            var s = JsonUtility.FromJson<PlayerState>(JsonUtility.ToJson(original));
            s.coins = 1000;
            s.diamonds = 100;
            s.embers = 7;
            Services.Apply(s);
            try
            {
                // a claim: all three balances wait for their reward, also when the page is redrawn half-way
                hub.ClosePopups();
                hub.Show(HubController.Tab.Missions);
                yield return null;
                HubFx.FlyAll(hub, new Vector2(Screen.width * 0.5f, Screen.height * 0.5f), 50, 4, 1);
                Expect(950, 96, 6, "just after a claim");
                yield return new WaitForSecondsRealtime(0.6f);
                hub.Redraw();
                Assert.Less(hub.Purse.Shown(Icon.Coin), 1000, "coins are still in the air");
                yield return Landed();
                Expect(1000, 100, 7, "after the claim landed");
                Assert.IsTrue(Object.FindObjectsByType<Text>(FindObjectsSortMode.None).Any(t => t.text == "1,000"), "the pill says 1,000");

                // on a screen without that balance nothing gets stuck
                hub.Show(HubController.Tab.Redeem);
                HubFx.Fly(hub, Icon.Coin, 30, Vector2.zero);
                yield return Landed();
                Expect(1000, 100, 7, "after landing on a screen without a coin pill");

                // a chest: held back until it is collected
                RewardPopup.Show(hub, new Prize { title = "Chest", diamonds = 10, embers = 1, chest = true });
                Expect(1000, 90, 6, "while the chest is open");
                Button collect = null;
                for (var t = 0f; collect == null; t += Time.unscaledDeltaTime)
                {
                    Assert.Less(t, 8f, "the chest offers Collect");
                    collect = GameObject.Find("Btn Collect")?.GetComponent<Button>();
                    yield return null;
                }
                Expect(1000, 90, 6, "before Collect");
                collect.onClick.Invoke();
                collect.onClick.Invoke(); // a double tap collects once
                yield return Landed();
                Expect(1000, 100, 7, "after Collect");

                // a popup that goes away without Collect gives the balance back at once
                RewardPopup.Show(hub, new Prize { title = "Spin", coins = 500 });
                Expect(500, 100, 7, "while the prize shows");
                hub.ClosePopups();
                yield return null;
                yield return null;
                Expect(1000, 100, 7, "after the popup was closed");

                // the result pays once, however often it is drawn again
                var game = Services.Games.Find(g => !g.IsBoard);
                hub.Open(HubController.Page.Result, game, new RoundReply { accepted = true, gameId = game.id, score = 10, coinsEarned = 30, diamondsEarned = 2 });
                Expect(970, 98, 7, "when the result opens");
                Assert.AreEqual(2, Flights(), "coins and diamonds");
                hub.Redraw();
                hub.Redraw();
                Assert.AreEqual(2, Flights(), "a redraw adds none");
                Expect(970, 98, 7, "after redrawing the result");
                yield return Landed();
                Expect(1000, 100, 7, "after the result");
            }
            finally
            {
                hub.ClosePopups();
                Services.Apply(original);
                hub.Show(HubController.Tab.Home);
            }
        }

        void Expect(int coins, int diamonds, int embers, string when)
        {
            Assert.AreEqual(coins, hub.Purse.Shown(Icon.Coin), "coins " + when);
            Assert.AreEqual(diamonds, hub.Purse.Shown(Icon.Diamond), "diamonds " + when);
            Assert.AreEqual(embers, hub.Purse.Shown(Icon.Flame), "Embers " + when);
        }

        int Flights()
        {
            var n = 0;
            foreach (Transform t in hub.FxLayer) if (t.name.StartsWith("Flight ")) n++;
            return n;
        }

        IEnumerator Landed()
        {
            yield return null;
            for (var t = 0f; Flights() > 0; t += Time.unscaledDeltaTime)
            {
                Assert.Less(t, 6f, "every reward lands");
                yield return null;
            }
        }
    }
}
