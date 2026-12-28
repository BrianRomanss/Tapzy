using System.Collections.Generic;
using Tapzy.Core;
using Tapzy.UI;
using UnityEngine;

namespace Tapzy.Hub
{
    /// <summary>
    /// The Shop tab (GDD v2 screen 8): pick a game, then a part of it, and see each skin as it looks in play. Skins are paid
    /// with coins or diamonds. The month's set from the 28-day chest is shown beside them, and coin packs come last.
    /// </summary>
    public static class ShopPage
    {
        const float CardW = 1000f;
        static string shopGame, shopSlot, shopFocus;

        /// <summary>Which game, part and skin the shop shows the next time it is drawn.</summary>
        public static void Look(string gameId, string slot = null, string skinId = null)
        {
            shopGame = gameId;
            shopSlot = slot;
            shopFocus = skinId;
        }

        public static void Draw(HubController hub, RectTransform root)
        {
            var s = Services.State;
            var games = GameCards.BoardsFirst();
            if (games.Count == 0) return;
            var game = games.Find(g => g.id == shopGame) ?? games[0];
            shopGame = game.id;
            var slots = Skins.SlotsFor(game.id);
            if (!slots.Contains(shopSlot)) shopSlot = slots.Count > 0 ? slots[0] : null;

            GameCards.Strip(root, game.id, new Vector2(0f, -70f), g =>
            {
                shopGame = g.id;
                shopFocus = null;
                hub.Redraw();
            });
            var content = Ui.Scroll(Ui.Fill(root, "Body", 0f, 146f, 0f, 0f));

            // the game's name, and which part of it: Boards, Strikers...
            const float chipW = 176f, gap = 14f;
            var chips = slots.Count > 1 ? slots.Count * (chipW + gap) : 0f;
            var nameW = CardW - chips - 10f;
            Ui.FitLine(Ui.Label(content, GameCards.Name(game), 68, Theme.Text, new Vector2(-CardW * 0.5f + nameW * 0.5f, -52f), new Vector2(nameW, 100f),
                TextAnchor.MiddleLeft, Ui.Top, true), 34);
            for (var i = 0; i < slots.Count && slots.Count > 1; i++)
            {
                var slot = slots[i];
                Kit.Chip(content, Plural(slot), slot == shopSlot, new Vector2(CardW * 0.5f - chips + gap + chipW * 0.5f + i * (chipW + gap), -52f), new Vector2(chipW, 88f), () =>
                {
                    shopSlot = slot;
                    shopFocus = null;
                    hub.Redraw();
                }, Ui.Top, 38);
            }
            var y = -116f;

            // this slot's skins, then this month's set and any month the player has won
            var cells = Skins.ForGame(game.id).FindAll(k => k.slot == shopSlot);
            var focus = cells.Find(k => k.id == shopFocus) ?? cells.Find(k => k.ForSale && !s.Owns(k)) ?? cells.Find(k => k.ForSale);
            var c = s.calendar;
            if (shopSlot != null)
            {
                if (c.month > 0) cells.Add(Skins.MonthSkin(c.year, c.month, game.id, shopSlot));
                foreach (var own in s.ownedSkins)
                {
                    var won = Skins.MonthSkin(own, game.id, shopSlot);
                    if (won != null && !cells.Exists(k => k.id == won.id)) cells.Add(won);
                }
            }
            focus = cells.Find(k => k.id == shopFocus) ?? focus ?? (cells.Count > 0 ? cells[0] : null);

            if (focus != null)
            {
                Featured(hub, content, game, focus, y);
                y -= 440f + 26f;
            }

            for (var i = 0; i < cells.Count; i++)
            {
                var k = cells[i];
                Cell(hub, content, k, k == focus, new Vector2(-340f + i % 3 * 340f, y - 165f - i / 3 * 350f));
            }
            y -= Mathf.CeilToInt(cells.Count / 3f) * 350f + 20f;

            y = CoinPacks(hub, content, y);
            Ui.SetContentHeight(content, -y + 20f);
        }

        // ---------- skins ----------

        static bool Equipped(SkinDef k)
        {
            var on = Services.State.EquippedSkin(k.gameId, k.slot);
            return on == null ? k.tier == SkinTier.Default : on == k.id;
        }

        /// <summary>The skin being looked at: large, on the game's own colours, with what it costs or a button to put it on.</summary>
        static void Featured(HubController hub, Transform content, GameDefinition game, SkinDef k, float y)
        {
            var s = Services.State;
            var size = new Vector2(CardW, 440f);
            var spot = new Vector2(-255f, 4f);
            var card = GameCards.Stage(content, game, new Vector2(0f, y - 220f), size, spot).transform;
            card.name = "Featured";
            SkinArt.Draw(card, k, spot, 350f).gameObject.AddComponent<Bob>();

            const float x = 225f, w = 500f;
            Tier(card, k, new Vector2(x, 150f), new Vector2(190f, 58f), 34);
            Ui.FitLine(Ui.Label(card, k.name, 76, Theme.Text, new Vector2(x, 72f), new Vector2(w, 110f), bold: true), 40);

            var at = new Vector2(x, -104f);
            var wide = new Vector2(400f, 126f);
            if (s.Owns(k))
            {
                if (Equipped(k))
                {
                    var on = Kit.Plate(card, Theme.Inset, at, wide, 999f, null, 0f, false);
                    Kit.Draw(on.transform, Icon.Check, new Vector2(-126f, 0f), 60f, Theme.Good);
                    Ui.Label(on.transform, "Equipped", 48, Theme.Text, new Vector2(34f, 0f), new Vector2(270f, 76f), bold: true);
                }
                else
                    Kit.Btn(card, "Equip", Theme.Good, at, wide, () => Services.Shop.Equip(k.id, r => hub.Toast(r.message)), null, 60);
                Line(card, k.tier == SkinTier.Exclusive ? "Works in every game" : "You own this skin", x, w);
                return;
            }
            if (k.tier == SkinTier.Exclusive)
            {
                // this month's set: how far the chest is, and the way there
                var last = Economy.ChestAt[Economy.ChestAt.Length - 1];
                Line(card, "From the " + last + "-day chest, for every game", x, w);
                Kit.Bar(card, new Vector2(x, -46f), 400f, 34f, s.calendar.checkIns / (float)last, Theme.Good);
                Outlined(Kit.Strong(card, Mathf.Min(s.calendar.checkIns, last) + "/" + last, 28, Theme.Text, new Vector2(x, -46f), new Vector2(200f, 40f), TextAnchor.MiddleCenter));
                Kit.IconLabelBtn(card, "Calendar", Icon.Calendar, Theme.Accent, new Vector2(x, -134f), new Vector2(400f, 112f), () => hub.Open(HubController.Page.Calendar), null, 48, true);
                return;
            }

            bool coins = s.coins >= k.CoinPrice, diamonds = s.diamonds >= k.DiamondPrice;
            Line(card, coins || diamonds ? "Pay with coins or diamonds" : (k.CoinPrice - s.coins).ToString("N0") + " more coins to go", x, w);
            Price(hub, card, k, false, coins, new Vector2(x - 122f, -104f));
            Price(hub, card, k, true, diamonds, new Vector2(x + 122f, -104f));
        }

        static void Line(Transform card, string text, float x, float w) =>
            Outlined(Ui.FitLine(Kit.Strong(card, text, 36, Theme.Text, new Vector2(x, 4f), new Vector2(w, 50f), TextAnchor.MiddleCenter), 24));

        static void Outlined(UnityEngine.UI.Text t)
        {
            var rim = t.gameObject.AddComponent<Rim>();
            rim.effectColor = Theme.Outline;
            rim.effectDistance = new Vector2(3f, -3f);
        }

        static void Price(HubController hub, Transform card, SkinDef k, bool withDiamonds, bool enough, Vector2 at)
        {
            var price = withDiamonds ? k.DiamondPrice : k.CoinPrice;
            var btn = Kit.IconLabelBtn(card, price.ToString("N0"), withDiamonds ? Icon.Diamond : Icon.Coin, Color.white, at, new Vector2(232f, 126f),
                () => Services.Shop.Buy(k.id, withDiamonds, r =>
                {
                    if (!r.ok) hub.Toast(r.message);
                    else RewardPopup.Show(hub, new Prize { title = "New skin!", note = "You're wearing it now", skin = k, button = "Great!" });
                }), null, 48, true);
            btn.name = withDiamonds ? "Btn Buy diamonds" : "Btn Buy coins";
            if (!enough) Kit.Disable(btn);
        }

        /// <summary>One skin in the grid: its picture, its name, and its price or that it is owned.</summary>
        static void Cell(HubController hub, Transform content, SkinDef k, bool selected, Vector2 pos)
        {
            var s = Services.State;
            var size = new Vector2(320f, 330f);
            var cell = (selected ? Kit.OutlinedCard(content, pos, size, Theme.Coin, null, 6f, Ui.Top) : Kit.Card(content, pos, size, null, Ui.Top)).transform;
            cell.name = "Cell " + k.id;
            SkinArt.Draw(cell, k, new Vector2(0f, 44f), 186f);
            Ui.FitLine(Kit.Strong(cell, k.name, 34, Theme.Text, new Vector2(0f, -76f), new Vector2(290f, 48f), TextAnchor.MiddleCenter), 24);

            var owned = s.Owns(k);
            if (Equipped(k))
            {
                Kit.Dot(cell, Theme.Outline, new Vector2(118f, 124f), 62f);
                Kit.Dot(cell, Theme.Good, new Vector2(118f, 124f), 52f);
                Kit.Draw(cell, Icon.Check, new Vector2(118f, 124f), 36f, Color.white);
            }
            else if (!owned && k.tier == SkinTier.Exclusive) Kit.Draw(cell, Icon.Lock, new Vector2(118f, 120f), 58f);
            if (k.tier == SkinTier.Rare || k.tier == SkinTier.Epic) Tier(cell, k, new Vector2(-92f, 134f), new Vector2(104f, 40f), 24);

            if (owned || k.tier == SkinTier.Exclusive)
                Kit.Strong(cell, Equipped(k) ? "Equipped" : owned ? "Owned" : "28-day chest", 30, Equipped(k) ? Theme.Good : Theme.TextDim, new Vector2(0f, -122f),
                    new Vector2(290f, 44f), TextAnchor.MiddleCenter);
            else
            {
                Kit.Tally(cell, Icon.Coin, k.CoinPrice.ToString("N0"), new Vector2(-62f, -122f), 38f, Theme.Text);
                Kit.Tally(cell, Icon.Diamond, k.DiamondPrice.ToString("N0"), new Vector2(82f, -122f), 38f, Theme.Text);
            }
            Kit.Tap(cell, () =>
            {
                shopFocus = k.id;
                hub.Redraw();
            });
        }

        static void Tier(Transform parent, SkinDef k, Vector2 pos, Vector2 size, int font)
        {
            var colour = k.tier == SkinTier.Epic ? Theme.Hex("B04AE0") : k.tier == SkinTier.Rare ? Theme.Hex("3E6BF7") : k.tier == SkinTier.Exclusive ? Looks.Gold : Theme.Inset;
            var tag = Kit.Plate(parent, colour, pos, size, 999f, null, 0f, false);
            var word = k.tier == SkinTier.Exclusive ? "Monthly" : k.tier == SkinTier.Default ? "Free" : k.tier.ToString();
            Kit.Strong(tag.transform, word, font, k.tier == SkinTier.Exclusive ? Theme.Dark : Theme.Text, new Vector2(0f, 1f), size, TextAnchor.MiddleCenter);
        }

        static string Plural(string slot) => slot.EndsWith("s") || slot == "Dice" ? slot : slot + "s";

        // ---------- coin packs ----------

        /// <summary>Coin packs through Google Play billing, each with the store's own local price. Returns the y below them.</summary>
        static float CoinPacks(HubController hub, Transform content, float y)
        {
            Ui.Label(content, "Coin packs", 60, Theme.Coin, new Vector2(-250f, y - 40f), new Vector2(500f, 90f), TextAnchor.MiddleLeft, Ui.Top, true);
            y -= 96f;
            var packs = Economy.CoinPacks;
            for (var i = 0; i < packs.Length; i++)
            {
                var p = packs[i];
                var card = Kit.Card(content, new Vector2(i % 2 == 0 ? -255f : 255f, y - 105f - i / 2 * 230f), new Vector2(490f, 210f), null, Ui.Top).transform;
                // a pile that grows with the pack
                for (var n = 0; n <= i; n++)
                    Kit.Draw(card, Icon.Coin, new Vector2(-150f + (n % 2 == 0 ? -1f : 1f) * (i == 0 ? 0f : 24f), 4f + (n - i * 0.5f) * 26f), 92f);
                Ui.FitLine(Ui.Label(card, p.coins.ToString("N0"), 54, Theme.Text, new Vector2(78f, 48f), new Vector2(280f, 80f), bold: true), 34);
                var id = p.id;
                UnityEngine.UI.Button btn = null;
                btn = Kit.Btn(card, Services.CoinStore.PriceOf(p), Theme.Good, new Vector2(78f, -38f), new Vector2(270f, 96f), () =>
                {
                    var from = HubFx.ScreenPos(btn);
                    Services.CoinStore.Buy(id, r =>
                    {
                        hub.Toast(r.message);
                        if (!r.ok || r.coins <= 0) return;
                        HubFx.Fly(hub, Icon.Coin, r.coins, from);
                        hub.Redraw();
                    });
                }, null, 46);
                btn.name = "Btn Pack " + p.id;
            }
            y -= Mathf.CeilToInt(packs.Length / 2f) * 230f + 6f;
            Kit.Label(content, "Coins buy skins only. They never become diamonds or gift cards.", 30, Theme.TextDim,
                new Vector2(0f, y - 26f), new Vector2(CardW, 50f), TextAnchor.MiddleCenter, anchor: Ui.Top);
            return y - 70f;
        }
    }
}
