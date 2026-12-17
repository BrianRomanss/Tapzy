using System.Collections.Generic;
using Tapzy.Contract;
using UnityEngine;

namespace Tapzy.GameKit
{
    /// <summary>
    /// How a bot's hand moves while it lines up a shot (Carrom, Pool), so it plays like a person and not
    /// a machine: it settles the striker or looks the table over, glances at another shot or two, swings
    /// past its line and corrects, nudges it, then draws back, sometimes eases off and draws again, and
    /// holds a moment before letting go. Easy bots are quick and casual; Hard bots take their time.
    ///
    /// Purely cosmetic: the shot itself is decided before the script starts, and the script uses
    /// UnityEngine.Random, never the round's seeded generator, so matches replay the same.
    /// </summary>
    public sealed class BotHand
    {
        struct Key
        {
            public float t, angle, power, slide;
        }

        readonly List<Key> keys = new List<Key>();

        /// <summary>Seconds from the start of the turn to the shot. Hand it to the bot as its think time.</summary>
        public float Duration { get; }

        /// <summary>Seconds spent sliding the striker or placing the ball before any aiming shows.</summary>
        public float SlideEnd { get; }

        /// <param name="fromAngle">Where the cue or aim points now, in degrees.</param>
        /// <param name="toAngle">The planned shot's angle, in degrees.</param>
        /// <param name="toPower">The planned shot's power, 0..1.</param>
        /// <param name="fromSlide">Striker position now (Carrom); pass the same value as toSlide when nothing slides.</param>
        /// <param name="toSlide">Planned striker position.</param>
        /// <param name="slideRange">How far either side the striker may wander while the bot makes up its mind.</param>
        /// <param name="glanceLimit">Largest angle the bot may glance away from its line (keeps Carrom aims forward).</param>
        public BotHand(BotLevel level, float fromAngle, float toAngle, float toPower,
            float fromSlide = 0f, float toSlide = 0f, float slideRange = 0f, float glanceLimit = 45f)
        {
            // Easy plays on impulse; Hard studies the table
            var care = level == BotLevel.Easy ? 0.65f : level == BotLevel.Hard ? 1.35f : 1f;
            var t = 0f;
            var angle = fromAngle;
            var slide = fromSlide;
            Add(t, angle, 0f, slide);

            // 1. settle the striker: a try or two along the line before the spot it wants
            if (slideRange > 0f && Mathf.Abs(toSlide - fromSlide) + slideRange > 0.01f)
            {
                var tries = Random.value < 0.5f * care ? 2 : 1;
                for (var i = 0; i < tries; i++)
                {
                    slide = toSlide + Random.Range(-1f, 1f) * slideRange; // the game keeps it on the line
                    t += Random.Range(0.35f, 0.6f);
                    Add(t, angle, 0f, slide);
                    t += Random.Range(0.1f, 0.3f) * care; // a look at where that leaves it
                    Add(t, angle, 0f, slide);
                }
                slide = toSlide;
                t += Random.Range(0.3f, 0.5f);
                Add(t, angle, 0f, slide);
            }
            SlideEnd = t;

            // 2. look the table over, then glance at other shots
            t += Random.Range(0.25f, 0.55f) * care;
            Add(t, angle, 0f, slide);
            var glances = level == BotLevel.Easy ? (Random.value < 0.5f ? 1 : 0) : level == BotLevel.Hard ? Random.Range(1, 3) : 1;
            for (var i = 0; i < glances; i++)
            {
                var away = Random.Range(12f, glanceLimit) * (Random.value < 0.5f ? -1f : 1f);
                angle = toAngle + away;
                t += Random.Range(0.35f, 0.6f);
                Add(t, angle, 0f, slide);
                t += Random.Range(0.25f, 0.6f) * care; // weighs it up
                Add(t, angle, 0f, slide);
            }

            // 3. swing onto the line, a little past it, and come back
            var overshoot = Random.Range(2f, 6f) * (Random.value < 0.5f ? -1f : 1f) / care;
            t += Random.Range(0.35f, 0.55f);
            Add(t, toAngle + overshoot, 0f, slide);
            t += Random.Range(0.25f, 0.4f);
            Add(t, toAngle, 0f, slide);
            if (Random.value < 0.6f * care)
            {
                // fine-tunes it
                t += Random.Range(0.2f, 0.35f);
                Add(t, toAngle + Random.Range(-1.2f, 1.2f), 0f, slide);
                t += Random.Range(0.2f, 0.35f);
                Add(t, toAngle, 0f, slide);
            }

            // 4. draw back; now and then ease off and draw again, as if unsure of the weight
            if (Random.value < 0.3f * care)
            {
                var first = Mathf.Clamp01(toPower * Random.Range(1.15f, 1.4f) + 0.05f);
                t += Random.Range(0.4f, 0.6f);
                Add(t, toAngle, first, slide);
                t += Random.Range(0.3f, 0.45f);
                Add(t, toAngle, toPower * 0.35f, slide);
            }
            t += Random.Range(0.45f, 0.7f);
            Add(t, toAngle, toPower, slide);

            // 5. a breath before the shot
            t += Random.Range(0.15f, 0.35f) * care;
            Add(t, toAngle, toPower, slide);
            Duration = t;
        }

        void Add(float t, float angle, float power, float slide) =>
            keys.Add(new Key { t = t, angle = angle, power = power, slide = slide });

        /// <summary>The hand's pose <paramref name="time"/> seconds into the turn, eased between poses.</summary>
        public (float angle, float power, float slide) Sample(float time)
        {
            if (time <= keys[0].t) return (keys[0].angle, keys[0].power, keys[0].slide);
            for (var i = 1; i < keys.Count; i++)
            {
                if (time > keys[i].t) continue;
                var a = keys[i - 1];
                var b = keys[i];
                var k = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(a.t, b.t, time));
                return (Mathf.LerpAngle(a.angle, b.angle, k), Mathf.Lerp(a.power, b.power, k), Mathf.Lerp(a.slide, b.slide, k));
            }
            var last = keys[keys.Count - 1];
            return (last.angle, last.power, last.slide);
        }
    }
}
