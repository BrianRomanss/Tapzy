using System.Collections.Generic;
using Tapzy.Contract;
using UnityEngine;

namespace Tapzy.GameKit
{
    /// <summary>
    /// What a bot level means, the same for every board game. Each game reads only the knobs that
    /// apply to it: move games (Ludo) use <see cref="RandomMoveChance"/>, shot games (Carrom, Pool)
    /// use <see cref="AimNoiseDegrees"/>, <see cref="SlipChance"/> and <see cref="BanksShots"/>.
    /// Fixed numbers, not a random roll, so a level plays the same every match.
    /// </summary>
    public readonly struct BotPreset
    {
        public readonly BotLevel Level;

        /// <summary>0 = bottom of a game's skill range, 1 = top. The game maps it onto its own range.</summary>
        public readonly float Skill;

        /// <summary>Move games: chance to play any legal move instead of the best one. Easy picks at random (GDD, Ludo).</summary>
        public readonly float RandomMoveChance;

        /// <summary>Shot games: chance of a careless shot played at a fraction of the bot's skill.</summary>
        public readonly float SlipChance;

        /// <summary>Shot games: random spread added to the chosen aim angle, either side. Easy is large, Hard almost none.</summary>
        public readonly float AimNoiseDegrees;

        /// <summary>Shot games: the bot may also try shots off a cushion or wall. Hard only.</summary>
        public readonly bool BanksShots;

        /// <summary>Seconds the bot "thinks" before acting.</summary>
        public readonly float ThinkMin, ThinkMax;

        BotPreset(BotLevel level, float skill, float randomMove, float slip, float aimNoise, bool banks, float thinkMin, float thinkMax)
        {
            Level = level;
            Skill = skill;
            RandomMoveChance = randomMove;
            SlipChance = slip;
            AimNoiseDegrees = aimNoise;
            BanksShots = banks;
            ThinkMin = thinkMin;
            ThinkMax = thinkMax;
        }

        // think times run from an obvious move to a hard choice: Easy acts on impulse, Hard takes its time
        public static readonly BotPreset Easy = new BotPreset(BotLevel.Easy, 0f, 1f, 0.4f, 10f, false, 0.45f, 1.2f);
        public static readonly BotPreset Medium = new BotPreset(BotLevel.Medium, 0.5f, 0.25f, 0.2f, 4f, false, 0.5f, 1.6f);
        public static readonly BotPreset Hard = new BotPreset(BotLevel.Hard, 1f, 0.05f, 0.05f, 1f, true, 0.55f, 2.0f);

        public static BotPreset For(BotLevel level) =>
            level == BotLevel.Easy ? Easy : level == BotLevel.Hard ? Hard : Medium;
    }

    /// <summary>
    /// A computer opponent for games that need more than one player. The bot runs on the device,
    /// so versus games work offline. Each game supplies its own move logic and asks the bot only
    /// how good it is and how long it "thinks".
    /// </summary>
    public sealed class Bot
    {
        public string Name { get; }
        public BotPreset Preset { get; }

        /// <summary>The preset's skill mapped onto the game's own range (see <see cref="Bots.ForLevel"/>).</summary>
        public float Skill { get; }

        public Bot(string name, BotPreset preset, float minSkill = 0f, float maxSkill = 1f)
        {
            Name = name;
            Preset = preset;
            Skill = Mathf.Clamp01(Mathf.Lerp(minSkill, maxSkill, preset.Skill));
        }

        public BotLevel Level => Preset.Level;

        /// <summary>Shown wherever the bot is named, so a bot is never passed off as a real player.</summary>
        public string Label => Name + " (CPU)";

        /// <summary>Move games: true when the bot should play a random legal move this time. Uses the round's seeded generator.</summary>
        public bool PicksRandom(System.Random rng) => rng.NextDouble() < Preset.RandomMoveChance;

        /// <summary>Shot games: true when the bot should play a careless shot this time. Uses the round's seeded generator.</summary>
        public bool Blunders(System.Random rng) => rng.NextDouble() < Preset.SlipChance;

        /// <summary>Shot games: an aim error in degrees, within the preset's spread. Uses the round's seeded generator.</summary>
        public float AimError(System.Random rng) => ((float)rng.NextDouble() * 2f - 1f) * Preset.AimNoiseDegrees;

        /// <summary>Seconds to wait before acting. Cosmetic, so it leaves the seeded generator untouched.</summary>
        public float ThinkTime() => ThinkTime(0.5f);

        /// <summary>
        /// Seconds to wait before acting, like a person: obvious moves come quickly, real choices take
        /// longer (<paramref name="weight"/>: 0 = nothing to decide, 1 = a hard choice), the time is never
        /// the same twice, and now and then the bot stops to think properly.
        /// Cosmetic, so it leaves the seeded generator untouched.
        /// </summary>
        public float ThinkTime(float weight)
        {
            weight = Mathf.Clamp01(weight);
            var t = Mathf.Lerp(Preset.ThinkMin, Preset.ThinkMax, weight);
            t *= Mathf.Exp(Random.Range(-0.3f, 0.3f));                      // never the same twice
            if (weight > 0.3f && Random.value < 0.12f) t += Random.Range(0.8f, 1.8f); // "hmm..."
            return t;
        }
    }

    public static class Bots
    {
        static readonly string[] Names =
        {
            "Bolt", "Pixel", "Nova", "Dash", "Echo", "Turbo", "Ziggy", "Mango", "Rocket", "Pepper", "Comet", "Biscuit"
        };

        /// <summary>
        /// Opponents for the bot level chosen on the mode screen, all with that level's preset and
        /// different names. <paramref name="minSkill"/>..<paramref name="maxSkill"/> is the game's own
        /// skill range: Easy plays at the bottom, Hard at the top, Medium in the middle.
        /// </summary>
        public static Bot[] ForLevel(System.Random rng, int count, BotLevel level, float minSkill = 0.2f, float maxSkill = 0.9f)
        {
            var preset = BotPreset.For(level);
            var pool = new List<string>(Names);
            var bots = new Bot[count];
            for (var i = 0; i < count; i++)
            {
                var n = rng.Next(pool.Count);
                bots[i] = new Bot(pool[n], preset, minSkill, maxSkill);
                pool.RemoveAt(n);
                if (pool.Count == 0) pool.AddRange(Names);
            }
            return bots;
        }
    }
}
