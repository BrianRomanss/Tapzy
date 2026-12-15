using System.Collections.Generic;

namespace Tapzy.Core
{
    public enum SkinTier { Default, Common, Rare, Epic, Exclusive }

    /// <summary>A cosmetic skin. Skins change looks and sounds only, never physics, aim lines, dice, speed or score.</summary>
    public class SkinDef
    {
        public string id;
        public string gameId;
        /// <summary>What it replaces in its game: "Board", "Striker", "Cue", "Dice"...</summary>
        public string slot;
        public string name;
        public SkinTier tier;
        /// <summary>Main colour for the shop preview, RRGGBB, until skin art exists.</summary>
        public string colour;

        public bool ForSale => tier == SkinTier.Common || tier == SkinTier.Rare || tier == SkinTier.Epic;

        public int CoinPrice => tier == SkinTier.Common ? Economy.CommonCoins
            : tier == SkinTier.Rare ? Economy.RareCoins
            : tier == SkinTier.Epic ? Economy.EpicCoins : 0;

        public int DiamondPrice => tier == SkinTier.Common ? Economy.CommonDiamonds
            : tier == SkinTier.Rare ? Economy.RareDiamonds
            : tier == SkinTier.Epic ? Economy.EpicDiamonds : 0;
    }

    /// <summary>
    /// The launch skins: per game one free default for each slot, then 2 common, 2 rare and 1 epic
    /// (40 for sale in all), plus the monthly exclusive from the calendar's 28-check-in chest.
    /// </summary>
    public static class Skins
    {
        public static readonly List<SkinDef> All = new List<SkinDef>();

        static Skins()
        {
            Game("carrom",
                ("Board", "Classic Wood", SkinTier.Default, "F2D3A0"),
                ("Board", "Red Lacquer", SkinTier.Common, "C0392B"),
                ("Board", "Ice Rink", SkinTier.Common, "D8F1FA"),
                ("Board", "Neon Night", SkinTier.Rare, "16123A"),
                ("Board", "Galaxy Swirl", SkinTier.Epic, "3A1D6E"),
                ("Striker", "Classic Striker", SkinTier.Default, "FFC233"),
                ("Striker", "Gold Striker", SkinTier.Rare, "FFD966"));
            Game("pool",
                ("Table", "Classic Green", SkinTier.Default, "1E9E6A"),
                ("Table", "Royal Blue", SkinTier.Common, "2F5BD3"),
                ("Table", "Crimson Felt", SkinTier.Rare, "B0283E"),
                ("Cue", "Classic Cue", SkinTier.Default, "C8873A"),
                ("Cue", "Blue Cue", SkinTier.Common, "3F7CF5"),
                ("Cue", "Carbon Cue", SkinTier.Rare, "2B2B33"),
                ("Cue", "Fire Trail Cue", SkinTier.Epic, "FF7A2F"));
            Game("ludo",
                ("Board", "Classic Board", SkinTier.Default, "FFFFFF"),
                ("Board", "Marble Board", SkinTier.Rare, "E6E1D8"),
                ("Board", "Night Garden", SkinTier.Epic, "1F3B2C"),
                ("Dice", "White Dice", SkinTier.Default, "FFFFFF"),
                ("Dice", "Candy Dice", SkinTier.Common, "FF6FB5"),
                ("Dice", "Mint Dice", SkinTier.Common, "3DDC84"),
                ("Dice", "Gold Dice", SkinTier.Rare, "FFC233"));
            Game("snakes_ladders",
                ("Board", "Jungle Board", SkinTier.Default, "3DDC84"),
                ("Board", "Desert Board", SkinTier.Common, "E3B26B"),
                ("Board", "Space Board", SkinTier.Rare, "1B1640"),
                ("Snake", "Green Snakes", SkinTier.Default, "3DDC84"),
                ("Snake", "Coral Snakes", SkinTier.Common, "FF7F6E"),
                ("Snake", "Neon Snakes", SkinTier.Epic, "3FE0F5"),
                ("Dice", "White Dice", SkinTier.Default, "FFFFFF"),
                ("Dice", "Lava Dice", SkinTier.Rare, "FF4D6D"));
            Game("block_fit",
                ("Blocks", "Candy Blocks", SkinTier.Default, "4A6CF7"),
                ("Blocks", "Pastel Blocks", SkinTier.Common, "B8C7FF"),
                ("Blocks", "Wooden Blocks", SkinTier.Common, "B07A47"),
                ("Blocks", "Jelly Blocks", SkinTier.Rare, "FF6FB5"),
                ("Blocks", "Neon Blocks", SkinTier.Rare, "3FE0F5"),
                ("Blocks", "Galaxy Blocks", SkinTier.Epic, "6E3BD8"));
            Game("bubble_burst",
                ("Bubbles", "Classic Bubbles", SkinTier.Default, "B04AE0"),
                ("Bubbles", "Fruit Bubbles", SkinTier.Common, "FF9F43"),
                ("Bubbles", "Glass Bubbles", SkinTier.Common, "D8F1FA"),
                ("Bubbles", "Planet Bubbles", SkinTier.Rare, "4A6CF7"),
                ("Bubbles", "Candy Bubbles", SkinTier.Rare, "FF6FB5"),
                ("Bubbles", "Rainbow Bubbles", SkinTier.Epic, "FFC233"));
            Game("blade_spin",
                ("Blade", "Steel Blade", SkinTier.Default, "C9D1D9"),
                ("Blade", "Ruby Blade", SkinTier.Common, "FF4D6D"),
                ("Blade", "Jade Blade", SkinTier.Common, "3DDC84"),
                ("Log", "Oak Log", SkinTier.Default, "8B5A2B"),
                ("Log", "Birch Log", SkinTier.Rare, "E8DCC2"),
                ("Log", "Stone Log", SkinTier.Rare, "8A8F99"),
                ("Blade", "Galaxy Blade", SkinTier.Epic, "6E3BD8"));
            Game("juice_slash",
                ("Trail", "White Trail", SkinTier.Default, "FFFFFF"),
                ("Trail", "Lime Trail", SkinTier.Common, "A6F04A"),
                ("Trail", "Ocean Trail", SkinTier.Common, "3FE0F5"),
                ("Trail", "Sunset Trail", SkinTier.Rare, "FF7A2F"),
                ("Trail", "Gold Trail", SkinTier.Rare, "FFC233"),
                ("Trail", "Fire Trail", SkinTier.Epic, "FF4D6D"));
        }

        static void Game(string gameId, params (string slot, string name, SkinTier tier, string colour)[] skins)
        {
            foreach (var s in skins)
                All.Add(new SkinDef
                {
                    id = gameId + "." + s.name.ToLowerInvariant().Replace(" ", "_"),
                    gameId = gameId, slot = s.slot, name = s.name, tier = s.tier, colour = s.colour
                });
        }

        public static SkinDef Find(string id)
        {
            foreach (var s in All)
                if (s.id == id)
                    return s;
            return null;
        }

        public static List<SkinDef> ForGame(string gameId) => All.FindAll(s => s.gameId == gameId);

        public static List<string> SlotsFor(string gameId)
        {
            var slots = new List<string>();
            foreach (var s in All)
                if (s.gameId == gameId && !slots.Contains(s.slot))
                    slots.Add(s.slot);
            return slots;
        }

        /// <summary>The month's exclusive from the 28-check-in chest, e.g. "exclusive.2026_12". Not for sale.</summary>
        public static string MonthlyExclusiveId(int year, int month) => "exclusive." + year + "_" + month.ToString("00");
    }
}
