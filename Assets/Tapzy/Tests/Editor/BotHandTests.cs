using NUnit.Framework;
using Tapzy.Contract;
using Tapzy.GameKit;
using UnityEngine;

namespace Tapzy.Tests.Editor
{
    /// <summary>The bot's lining-up animation must always finish exactly on the shot it planned.</summary>
    public class BotHandTests
    {
        [Test]
        public void EndsExactlyOnThePlannedShot()
        {
            foreach (var level in new[] { BotLevel.Easy, BotLevel.Medium, BotLevel.Hard })
                for (var i = 0; i < 200; i++)
                {
                    var hand = new BotHand(level, Random.Range(-180f, 180f), 37f, 0.62f, 0.5f, -1.2f, 0.9f, 35f);
                    Assert.Greater(hand.Duration, 0.5f, "takes a moment, like a person");
                    Assert.LessOrEqual(hand.SlideEnd, hand.Duration);
                    var (angle, power, slide) = hand.Sample(hand.Duration);
                    Assert.AreEqual(0f, Mathf.DeltaAngle(angle, 37f), 0.001f, "aims where it planned");
                    Assert.AreEqual(0.62f, power, 0.001f, "with the planned power");
                    Assert.AreEqual(-1.2f, slide, 0.001f, "from the planned spot");
                    var (late, _, _) = hand.Sample(hand.Duration + 5f);
                    Assert.AreEqual(0f, Mathf.DeltaAngle(late, 37f), 0.001f, "and stays there");
                }
        }

        [Test]
        public void StartsWhereTheCuePoints()
        {
            var hand = new BotHand(BotLevel.Medium, 120f, 10f, 0.5f);
            var (angle, power, _) = hand.Sample(0f);
            Assert.AreEqual(120f, angle, 0.001f);
            Assert.AreEqual(0f, power, 0.001f, "the cue is not drawn back yet");
        }

        [Test]
        public void HardBotsTakeLongerThanEasyOnes()
        {
            float easy = 0f, hard = 0f;
            for (var i = 0; i < 300; i++)
            {
                easy += new BotHand(BotLevel.Easy, 0f, 30f, 0.5f).Duration;
                hard += new BotHand(BotLevel.Hard, 0f, 30f, 0.5f).Duration;
            }
            Assert.Greater(hard, easy * 1.2f);
        }

        [Test]
        public void ObviousMovesComeFasterThanHardChoices()
        {
            var bot = new Bot("Test", BotPreset.Medium);
            float quick = 0f, slow = 0f;
            for (var i = 0; i < 300; i++)
            {
                quick += bot.ThinkTime(0f);
                slow += bot.ThinkTime(1f);
            }
            Assert.Greater(slow, quick * 1.5f);
        }
    }
}
