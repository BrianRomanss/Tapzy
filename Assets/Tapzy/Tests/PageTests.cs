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
    /// <summary>The Shop, Leaderboard and Profile pages. Only the screen's copy of the state changes: the save file is untouched.</summary>
    public class PageTests
    {
        HubController hub;
        PlayerState original;

        IEnumerator OpenHub()
        {
            SceneManager.LoadScene(Services.BootScene);
            yield return null; // the scene changes on the next frame
            for (var t = 0f; SceneManager.GetActiveScene().name != Services.HubScene; t += Time.unscaledDeltaTime)
            {
                Assert.Less(t, 20f, "hub loads");
                yield return null;
            }
            yield return null;
            yield return null;
            hub = Object.FindFirstObjectByType<HubController>();
            original = Services.State;
            hub.ClosePopups();
        }

        void PutBack()
        {
            ShopPage.Look(null);
            hub.ClosePopups();
            Services.Apply(original);
            hub.Show(HubController.Tab.Home);
        }

        static PlayerState Copy(PlayerState s) => JsonUtility.FromJson<PlayerState>(JsonUtility.ToJson(s));

        static bool Shows(string text) => Object.FindObjectsByType<Text>(FindObjectsSortMode.None).Any(t => t.text == text);

        [UnityTest, Timeout(120000)]
        public IEnumerator TheShopShowsEverySkinAndTheMonthsSetInEveryPart()
        {
            yield return OpenHub();
            try
            {
                var c = original.calendar;
                foreach (var g in Services.Games)
                foreach (var slot in Skins.SlotsFor(g.id))
                {
                    var set = Skins.MonthSkin(c.year, c.month, g.id, slot);
                    var where = g.id + "/" + slot;

                    // not won yet: shown, with the way to its chest and no price
                    var s = Copy(original);
                    s.coins = 100_000;
                    s.diamonds = 0;
                    s.ownedSkins.Clear();
                    s.equipped.Clear();
                    Services.Apply(s);
                    ShopPage.Look(g.id, slot, set.id);
                    hub.Show(HubController.Tab.Shop);
                    yield return null;
                    foreach (var k in Skins.ForGame(g.id).Where(k => k.slot == slot))
                        Assert.IsNotNull(GameObject.Find("Cell " + k.id), k.id + " is in the shop");
                    Assert.IsNotNull(GameObject.Find("Cell " + set.id), where + ": the month's set is shown");
                    Assert.IsNotNull(GameObject.Find("Btn Calendar"), where + ": it leads to the calendar");
                    Assert.IsNull(GameObject.Find("Btn Buy coins"), where + ": it has no price");

                    // won: can be equipped, then says so
                    s = Copy(s);
                    s.ownedSkins.Add(Skins.MonthlyExclusiveId(c.year, c.month));
                    Services.Apply(s);
                    yield return null;
                    Assert.IsNotNull(GameObject.Find("Btn Equip"), where + ": can be equipped");
                    s = Copy(s);
                    s.equipped.Add(new EquippedSkin { key = where, skinId = set.id });
                    Services.Apply(s);
                    yield return null;
                    Assert.IsNull(GameObject.Find("Btn Equip"));
                    Assert.IsTrue(Shows("Equipped"), where + ": says it is on");

                    // one for sale: only the money the player has can be used
                    var sale = Skins.ForGame(g.id).First(k => k.slot == slot && k.ForSale);
                    ShopPage.Look(g.id, slot, sale.id);
                    hub.Redraw();
                    yield return null;
                    Assert.IsTrue(GameObject.Find("Btn Buy coins").GetComponent<Button>().interactable, sale.id);
                    Assert.IsFalse(GameObject.Find("Btn Buy diamonds").GetComponent<Button>().interactable, sale.id);
                }
            }
            finally { PutBack(); }
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator ThePodiumDrawsAnyNumberOfPlayers()
        {
            yield return OpenHub();
            try
            {
                var page = Ui.Node(hub.PopupLayer, "Test page", Vector2.zero, new Vector2(1080f, 1920f));
                for (var n = 0; n <= 4; n++) // an online board starts the week empty, then has one player
                {
                    var board = new Leaderboard();
                    for (var i = 0; i < n; i++) board.top.Add(new LeaderboardEntry { rank = i + 1, name = "Player" + i, score = 100 - i, isPlayer = i == 0 });
                    LeaderboardPage.Podium(page, Services.Games[0], board);
                    var podium = page.GetChild(page.childCount - 1);
                    var names = podium.GetComponentsInChildren<Text>().Select(t => t.text).ToList();
                    Assert.AreEqual(n == 0, names.Contains("Be the first!"));
                    Assert.AreEqual(n > 0, names.Contains("You"));
                    Assert.AreEqual(n > 1, names.Contains("Player1"));
                    Assert.AreEqual(n > 2, names.Contains("Player2"));
                    yield return null;
                }
                Object.Destroy(page.gameObject);

                // the row of games changes whose board it is, and Back leaves in one step
                hub.Open(HubController.Page.Leaderboard, Services.Games.Find(g => g.id == "pool"));
                yield return null;
                Assert.IsNull(GameObject.Find("Pick pool").GetComponent<Button>(), "the picked game is not a button");
                GameObject.Find("Pick ludo").GetComponent<Button>().onClick.Invoke();
                yield return null;
                yield return null;
                Assert.IsNull(GameObject.Find("Pick ludo").GetComponent<Button>());
                Assert.IsNotNull(GameObject.Find("Pick pool").GetComponent<Button>());
                hub.Back();
                Assert.AreEqual(HubController.Page.None, hub.CurrentPage);
            }
            finally { PutBack(); }
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator TheSettingsSwitchesSwitch()
        {
            yield return OpenHub();
            bool sound = Services.SoundOn, music = Music.Enabled, haptics = Haptics.Enabled;
            try
            {
                hub.Open(HubController.Page.Profile);
                yield return null;
                foreach (var (label, value) in new (string, System.Func<bool>)[] { ("Sound", () => Services.SoundOn), ("Music", () => Music.Enabled), ("Vibration", () => Haptics.Enabled) })
                {
                    var row = GameObject.Find("Switch " + label);
                    var before = value();
                    Assert.AreEqual(before, row.GetComponentInChildren<Switch>().On, label + " shows the setting");
                    row.GetComponent<Button>().onClick.Invoke();
                    Assert.AreEqual(!before, value(), label + " changes");
                    Assert.AreEqual(!before, row.GetComponentInChildren<Switch>().On);
                    row.GetComponent<Button>().onClick.Invoke();
                    Assert.AreEqual(before, value(), label + " changes back");
                }
            }
            finally
            {
                Services.SoundOn = sound;
                Music.Enabled = music;
                Haptics.Enabled = haptics;
                PutBack();
            }
        }
    }
}
