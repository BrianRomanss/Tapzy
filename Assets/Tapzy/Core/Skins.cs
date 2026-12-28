using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;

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
        /// <summary>Main colour, RRGGBB. For the month's set, the month's gem colour.</summary>
        public string colour;

        /// <summary>The key the game and the shop preview draw it by (see Looks): "red_lacquer", or "month_gold" for any month's set.</summary>
        public string Look => tier == SkinTier.Exclusive ? Skins.MonthLook : id.Substring(gameId.Length + 1);

        /// <summary>What the player has to own to use it. One month's set is owned once and works in every game.</summary>
        public string OwnId => tier == SkinTier.Exclusive ? id.Substring(0, id.IndexOf('/')) : id;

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
    /// (40 for sale in all), plus the month's set from the calendar's 28-check-in chest: "December Gold" is owned once
    /// and can then be equipped in every slot of every game.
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
                ("Snake", "Classic Snakes", SkinTier.Default, "3DDC84"),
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

        /// <summary>The look of every month's set. The same word as Looks.Month, which the games draw by.</summary>
        public const string MonthLook = "month_gold";

        /// <summary>Each month's gem colour, January first, so that no two months' sets look the same.</summary>
        static readonly string[] MonthGems =
        {
            "E0405A", "A45BE8", "3FD9C4", "BFD9F2", "2FBF6B", "B9A7FF", "FF5A4D", "A6D93A", "3B6BF5", "FF6FB5", "FF8A3C", "4CC9F0"
        };

        static readonly Regex MonthId = new Regex(@"^exclusive\.(\d{4})_(0[1-9]|1[0-2])/([a-z_]+)/([A-Za-z]+)$");

        /// <summary>A month's set as the skin of one slot: "exclusive.2026_12/carrom/Board" is December Gold on the Carrom board.</summary>
        public static SkinDef MonthSkin(int year, int month, string gameId, string slot) => new SkinDef
        {
            id = MonthlyExclusiveId(year, month) + "/" + gameId + "/" + slot, gameId = gameId, slot = slot, tier = SkinTier.Exclusive,
            name = CultureInfo.InvariantCulture.DateTimeFormat.GetMonthName(month) + " Gold", colour = MonthGems[month - 1]
        };

        /// <summary>The same for a month's id as the player owns it ("exclusive.2026_12"); null for anything else.</summary>
        public static SkinDef MonthSkin(string ownId, string gameId, string slot) => Find(ownId + "/" + gameId + "/" + slot);

        public static SkinDef Find(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            var m = MonthId.Match(id);
            if (m.Success)
            {
                string game = m.Groups[3].Value, slot = m.Groups[4].Value;
                return SlotsFor(game).Contains(slot) ? MonthSkin(int.Parse(m.Groups[1].Value), int.Parse(m.Groups[2].Value), game, slot) : null;
            }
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
