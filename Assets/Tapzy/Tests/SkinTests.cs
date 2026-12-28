using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using Tapzy.Contract;
using Tapzy.GameKit;
using Tapzy.UI;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Tapzy.Tests
{
    /// <summary>Equipped skins reach the games through the round and change how they look.</summary>
    public class SkinTests
    {
        const BindingFlags Any = BindingFlags.NonPublic | BindingFlags.Instance;

        [Test]
        public void TheRoundCarriesTheEquippedSkinsAndForgetsThemNextRound()
        {
            Round.Begin("carrom", 1, RoundMode.VsBot(BotLevel.Easy), r => { }, () => { }, 0,
                new Dictionary<string, SkinChoice> { { "Board", new SkinChoice { id = "neon_night", colour = "16123A" } } });
            Assert.AreEqual("neon_night", Round.Skin("Board")?.id);
            Assert.IsNull(Round.Skin("Striker"), "no striker skin: the default look");
            Round.Begin("carrom", 2, RoundMode.VsBot(BotLevel.Easy), r => { }, () => { });
            Assert.IsNull(Round.Skin("Board"), "a new round starts from the defaults");
            Round.Abandon();
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator CarromBoardSkinSwapsTheBoardTexture()
        {
            yield return Load("carrom", "Game_Carrom", RoundMode.VsBot(BotLevel.Easy), ("Board", "red_lacquer", "C0392B"));
            Assert.AreEqual("carrom_surface_red_lacquer", TextureOn("Board_Surface"));
            Assert.AreEqual("carrom_frame_red_lacquer", TextureOn("Board_Frame"));
            Round.Abandon();
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator PoolTableAndCueSkinsSwapTheirTextures()
        {
            yield return Load("pool", "Game_Pool", RoundMode.VsBot(BotLevel.Easy),
                ("Table", "royal_blue", "2F5BD3"), ("Cue", "fire_trail_cue", "FF7A2F"));
            Assert.AreEqual("pool_felt_royal_blue", TextureOn("Table_Bed"));
            Assert.AreEqual("pool_cue_fire_trail", TextureOn("Cue"));
            Round.Abandon();
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator BubbleSkinsKeepSixDistinctColours()
        {
            yield return Load("bubble_burst", "Game_BubbleBurst", RoundMode.Solo, ("Bubbles", "fruit_bubbles", "FF9F43"));
            var game = Object.FindFirstObjectByType<MiniGameBase>();
            var palette = (Color[])game.GetType().GetField("palette", Any).GetValue(game);
            Assert.AreEqual(Theme.Palette.Length, palette.Length, "as many colours as the game's colour rules use");
            Assert.AreNotEqual(Theme.Palette[0], palette[0], "the skin's palette is in use");
            for (var i = 0; i < palette.Length; i++)
            for (var j = i + 1; j < palette.Length; j++)
                Assert.AreNotEqual(palette[i], palette[j], "every bubble colour stays distinct");
            Round.Abandon();
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator DiceSkinTintsTheDie()
        {
            yield return Load("ludo", "Game_Ludo", RoundMode.VsBot(BotLevel.Easy), ("Dice", "gold_dice", "FFC233"));
            var game = Object.FindFirstObjectByType<MiniGameBase>();
            var box = (UnityEngine.UI.Image)game.GetType().GetField("diceBox", Any).GetValue(game);
            Assert.AreEqual(Theme.Hex("FFC233"), box.color);
            Round.Abandon();
        }

        [UnityTest, Timeout(120000)]
        public IEnumerator TheMonthsSetWorksInEveryGame()
        {
            var catalogue = Resources.Load<Tapzy.Core.GameCatalogue>(Tapzy.Core.GameCatalogue.ResourcePath);
            foreach (var g in catalogue.games)
            {
                var set = Tapzy.Core.Skins.SlotsFor(g.id).ConvertAll(slot => Tapzy.Core.Skins.MonthSkin(2026, 12, g.id, slot));
                yield return Load(g.id, g.sceneName, g.IsBoard ? RoundMode.VsBot(BotLevel.Easy) : RoundMode.Solo, set.ConvertAll(k => (k.slot, k.Look, k.colour)).ToArray());
                var game = Object.FindFirstObjectByType<MiniGameBase>();
                object Field(string name) => game.GetType().GetField(name, Any).GetValue(game);
                var gem = Theme.Hex(set[0].colour);
                switch (g.id)
                {
                    case "carrom":
                        Assert.AreEqual("carrom_surface_month_gold", TextureOn("Board_Surface"));
                        Assert.AreEqual("carrom_frame_month_gold", TextureOn("Board_Frame"));
                        break;
                    case "pool":
                        Assert.AreEqual("pool_felt_month_gold", TextureOn("Table_Bed"));
                        Assert.AreEqual("pool_cue_month_gold", TextureOn("Cue"));
                        break;
                    case "ludo": Assert.AreEqual(Looks.Dice(Looks.Month, gem), ((UnityEngine.UI.Image)Field("diceBox")).color); break;
                    case "snakes_ladders": Assert.AreEqual(Looks.SnakesLook(Looks.Month, gem).cellA, ((Looks.SnakesBoard)Field("look")).cellA); break;
                    case "block_fit": CollectionAssert.AreEqual(Looks.Blocks(Looks.Month, gem), (Color[])Field("palette")); break;
                    case "bubble_burst": Assert.AreEqual(Looks.Month, Field("bubbleLook")); break;
                    case "juice_slash": Assert.AreEqual(true, Field("goldTrail")); break;
                }
                yield return new WaitForSecondsRealtime(0.5f); // any error while it plays fails the test
                Round.Abandon();
            }
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator NightGardenChangesTheLudoBoard()
        {
            yield return Load("ludo", "Game_Ludo", RoundMode.VsBot(BotLevel.Easy), ("Board", "night_garden", "1E3A2A"));
            Looks.LudoBoard("night_garden", Theme.Diamond, out var cell, out _);
            Looks.LudoBoard(null, Theme.Diamond, out var plain, out _);
            Assert.AreNotEqual(plain, cell);
            Assert.IsTrue(System.Linq.Enumerable.Any(Object.FindObjectsByType<UnityEngine.UI.Image>(FindObjectsSortMode.None), i => i.color == cell), "the board uses its dark squares");
            Round.Abandon();
        }

        static IEnumerator Load(string gameId, string scene, RoundMode mode, params (string slot, string id, string colour)[] skins)
        {
            var picks = new Dictionary<string, SkinChoice>();
            foreach (var s in skins) picks[s.slot] = new SkinChoice { id = s.id, colour = s.colour };
            Round.Begin(gameId, 99, mode, r => { }, () => { }, 0, picks);
            SceneManager.LoadScene(scene);
            yield return null;
            yield return null;
            var game = Object.FindFirstObjectByType<MiniGameBase>();
            Assert.IsNotNull(game, scene + " has its game");
            typeof(MiniGameBase).GetMethod("Build", Any).Invoke(game, new object[] { 0 }); // solo games wait for a variant
            yield return null;
        }

        static string TextureOn(string objectName)
        {
            foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
                if (r.gameObject.name == objectName)
                    return r.sharedMaterial.GetTexture("_BaseMap")?.name;
            Assert.Fail("no " + objectName + " in the scene");
            return null;
        }
    }
}
