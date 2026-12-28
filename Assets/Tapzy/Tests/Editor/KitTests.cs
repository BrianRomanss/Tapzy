using System;
using NUnit.Framework;
using Tapzy.Core;
using Tapzy.Hub;
using Tapzy.UI;
using UnityEngine;
using UnityEngine.UI;

namespace Tapzy.Tests
{
    /// <summary>The shared look: every icon and face has its picture, both fonts load, and faces never change for a name.</summary>
    public class KitTests
    {
        GameObject root;

        [SetUp]
        public void MakeRoot() => root = new GameObject("Root", typeof(RectTransform));

        [TearDown]
        public void RemoveRoot() => UnityEngine.Object.DestroyImmediate(root);

        [Test]
        public void EveryIconHasItsPicture()
        {
            foreach (Icon icon in Enum.GetValues(typeof(Icon)))
            {
                var drawn = Kit.Draw(root.transform, icon, Vector2.zero, 100f).GetComponent<Image>();
                Assert.IsTrue(drawn != null && drawn.sprite != null, icon + " is still drawn from shapes: its art file is missing");
            }
        }

        [Test]
        public void EveryFaceHasItsPicture()
        {
            for (var i = 0; i < Faces.Count; i++) Assert.IsNotNull(Faces.Get(i), "face " + (i + 1));
            Assert.AreSame(Faces.Get(0), Faces.Get(Faces.Count), "numbers past the end wrap round");
            Assert.AreSame(Faces.Get(Faces.Count - 1), Faces.Get(-1));
        }

        [Test]
        public void EveryGameHasItsBigPictureAndItsOwnColour()
        {
            var games = Resources.Load<GameCatalogue>(GameCatalogue.ResourcePath).games;
            Assert.Greater(games.Count, 0);
            foreach (var g in games)
            {
                Assert.IsNotNull(GameCards.HeroArt(g), "hero_" + g.id + ".png is missing");
                foreach (var other in games)
                {
                    if (other == g) continue;
                    var d = (Vector4)(g.tileColour - other.tileColour);
                    Assert.Greater(((Vector3)d).magnitude, 0.2f, g.id + " and " + other.id + " look alike on Home");
                }
            }
        }

        [Test]
        public void ANameKeepsItsFaceAndNamesSpreadOverAllOfThem()
        {
            Assert.AreEqual(Faces.IndexFor("Player2017"), Faces.IndexFor("Player2017"));
            Assert.That(Faces.IndexFor(null), Is.InRange(0, Faces.Count - 1));
            var used = new int[Faces.Count];
            for (var i = 0; i < 1200; i++) used[Faces.IndexFor("Player" + i)]++;
            foreach (var n in used) Assert.That(n, Is.InRange(50, 170), "about 100 of 1,200 names each");
        }

        [Test]
        public void TextUsesTheBundledFonts()
        {
            var builtIn = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            foreach (var font in new[] { Ui.Font, Ui.BodyFont, Ui.StrongFont })
            {
                Assert.AreNotSame(builtIn, font);
                Assert.IsTrue(font.HasCharacter('₹') && font.HasCharacter('·'), font.name + " can write prices");
            }
        }

        [Test]
        public void ADisabledButtonTakesNoTapsAndKeepsItsLabel()
        {
            var button = Kit.Btn(root.transform, "Get", Theme.Good, Vector2.zero, new Vector2(180f, 110f), null);
            Kit.Disable(button);
            Assert.IsFalse(button.interactable);
            Assert.AreEqual("Get", button.GetComponentInChildren<Text>().text);
        }
    }
}
