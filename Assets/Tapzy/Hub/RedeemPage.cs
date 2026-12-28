using System.Collections.Generic;
using Tapzy.Core;
using Tapzy.UI;
using UnityEngine;

namespace Tapzy.Hub
{
    /// <summary>The Redeem tab: how far the next gift card is, every card by brand, how it works, and the player's requests.</summary>
    public static class RedeemPage
    {
        const float CardW = 1000f;
        static readonly Color[] CardColours = { Theme.Hex("2F9BEF"), Theme.Hex("9B51E0"), Theme.Hex("F2782E"), Theme.Hex("E0405A") };

        public static void Draw(HubController hub, RectTransform root)
        {
            var content = Ui.Scroll(root);
            var diamonds = Services.Wallet.Diamonds;
            Services.Backend.GetGiftCards(cards =>
            {
                if (content == null) return; // rebuilt before the reply arrived
                var y = -14f;
                var sizes = new List<int>();
                foreach (var card in cards)
                    if (!sizes.Contains(card.rupees)) sizes.Add(card.rupees);
                sizes.Sort();
                Color ColourOf(GiftCard card) => CardColours[Mathf.Min(sizes.IndexOf(card.rupees), CardColours.Length - 1)];

                if (cards.Count > 0) y = Goal(content, cards, diamonds, ColourOf, y);

                // the cards, a row of three for each brand
                var brands = new List<string>();
                foreach (var card in cards)
                    if (!brands.Contains(card.brand)) brands.Add(card.brand);
                foreach (var brand in brands)
                {
                    Ui.FitLine(Ui.Label(content, brand, 56, Theme.Text, new Vector2(0f, y - 40f), new Vector2(CardW, 84f), TextAnchor.MiddleLeft, Ui.Top, true), 36);
                    y -= 90f;
                    var row = cards.FindAll(c => c.brand == brand);
                    for (var i = 0; i < row.Count; i++)
                        Tile(hub, content, row[i], ColourOf(row[i]), diamonds, new Vector2(-340f + i % 3 * 340f, y - 160f - i / 3 * 340f));
                    y -= Mathf.CeilToInt(row.Count / 3f) * 340f + 4f;
                }
                y = HowItWorks(content, y);
                y = Requests(hub, content, y);
                Ui.SetContentHeight(content, -y + 30f);
            });
        }

        /// <summary>The next card within reach, with a bar towards it.</summary>
        static float Goal(Transform content, List<GiftCard> cards, int diamonds, System.Func<GiftCard, Color> colourOf, float y)
        {
            // the dearest card they can already pay for, or else the cheapest one still ahead
            GiftCard ready = null, ahead = null;
            foreach (var card in cards)
                if (card.price > diamonds) ahead = ahead == null || card.price < ahead.price ? card : ahead;
                else if (ready == null || card.price > ready.price) ready = card;
            var next = ready ?? ahead;
            var box = Kit.Card(content, new Vector2(0f, y - 130f), new Vector2(CardW, 260f), Theme.Accent, Ui.Top).transform;
            Art(box, next, colourOf(next), new Vector2(-335f, 6f), new Vector2(270f, 170f)).SetRot(4f);
            var title = ready != null ? "You can get a gift card!" : "Your next gift card";
            Ui.FitLine(Ui.Label(box, title, 58, Theme.Text, new Vector2(150f, 74f), new Vector2(640f, 90f), TextAnchor.MiddleLeft, bold: true), 36);
            Kit.Bar(box, new Vector2(150f, 6f), 630f, 44f, (float)diamonds / next.price, Theme.Diamond);
            var count = Ui.Label(box, Ui.Coins(Mathf.Min(diamonds, next.price)) + " / " + Ui.Coins(next.price), 34, Theme.Text, new Vector2(150f, 7f), new Vector2(600f, 54f), bold: true);
            Ui.FitLine(count, 22);
            Kit.Tally(box, Icon.Diamond, Economy.DiamondsPerRupee + " = ₹1", new Vector2(-165f, -66f), 50f, Theme.Text, TextAnchor.MiddleLeft);
            if (diamonds < next.price)
                Ui.FitLine(Kit.Strong(box, Ui.Coins(next.price - diamonds) + " to go", 36, Theme.Text, new Vector2(330f, -66f), new Vector2(270f, 50f), TextAnchor.MiddleRight), 24);
            return y - 280f;
        }

        /// <summary>One card in the grid: its picture, then its price, or a button once the player can pay it.</summary>
        static void Tile(HubController hub, Transform content, GiftCard c, Color colour, int diamonds, Vector2 pos)
        {
            var enough = diamonds >= c.price;
            var size = new Vector2(320f, 320f);
            var tile = (enough ? Kit.OutlinedCard(content, pos, size, Theme.Good, null, 6f, Ui.Top) : Kit.Card(content, pos, size, null, Ui.Top)).transform;
            Art(tile, c, colour, new Vector2(0f, 54f), new Vector2(262f, 166f));
            if (enough)
            {
                var get = Kit.IconLabelBtn(tile, Ui.Coins(c.price), Icon.Diamond, Theme.Good, new Vector2(0f, -94f), new Vector2(270f, 100f), () => Request(hub, c), null, 42, true);
                get.name = "Btn Get " + c.id;
                return;
            }
            Kit.Tally(tile, Icon.Diamond, Ui.Coins(c.price), new Vector2(0f, -68f), 46f, Theme.Text);
            Kit.Bar(tile, new Vector2(0f, -120f), 250f, 22f, (float)diamonds / c.price, Theme.Diamond);
        }

        /// <summary>A gift card as an object: its colour, a ribbon with a bow, and the amount. The brand is a plain word, never a logo.</summary>
        static Transform Art(Transform parent, GiftCard c, Color colour, Vector2 pos, Vector2 size)
        {
            var card = Kit.Plate(parent, colour, pos, size, 26f, null, 6f).transform;
            var ribbon = Kit.Shape(card, Color.white.Alpha(0.9f), new Vector2(size.x * 0.33f, 2f), new Vector2(26f, size.y - 18f), 4f);
            Kit.Draw(ribbon.transform, Icon.Gift, new Vector2(0f, 0f), size.y * 0.5f);
            Ui.FitLine(Ui.Label(card, "₹" + c.rupees, 88, Theme.Text, new Vector2(-size.x * 0.14f, 20f), new Vector2(size.x * 0.66f, 124f), bold: true), 44);
            Ui.FitLine(Kit.Strong(card, c.brand, 28, Theme.Text, new Vector2(-size.x * 0.14f, -size.y * 0.5f + 40f), new Vector2(size.x * 0.64f, 40f), TextAnchor.MiddleCenter), 12);
            return card;
        }

        static float HowItWorks(Transform content, float y)
        {
            Ui.Label(content, "How it works", 56, Theme.Text, new Vector2(0f, y - 40f), new Vector2(CardW, 84f), TextAnchor.MiddleLeft, Ui.Top, true);
            y -= 90f;
            var steps = new[]
            {
                ("Sign in", "With Google or your phone number"),
                ("Pick a card", "You must be 18 or older, with an account at least " + Economy.RedeemMinAccountAgeDays + " days old"),
                ("Get your code", "We review each request. Codes arrive within 3 days")
            };
            var card = Kit.Card(content, new Vector2(0f, y - 175f), new Vector2(CardW, 350f), Theme.Inset, Ui.Top).transform;
            for (var i = 0; i < steps.Length; i++)
            {
                var x = -325f + i * 325f;
                Kit.Dot(card, Theme.Accent, new Vector2(x, 108f), 84f);
                Ui.Label(card, (i + 1).ToString(), 54, Theme.Text, new Vector2(x, 110f), new Vector2(84f, 84f), bold: true);
                Ui.FitLine(Kit.Strong(card, steps[i].Item1, 38, Theme.Text, new Vector2(x, 34f), new Vector2(300f, 54f), TextAnchor.MiddleCenter), 28);
                Kit.Label(card, steps[i].Item2, 29, Theme.TextDim, new Vector2(x, -76f), new Vector2(286f, 160f), TextAnchor.UpperCenter);
            }
            y -= 366f;
            Kit.Label(content, "Diamonds come only from wins, missions and calendar chests. They can never be bought.", 30, Theme.TextDim, new Vector2(0f, y - 44f),
                new Vector2(CardW - 20f, 86f), TextAnchor.MiddleCenter, anchor: Ui.Top);
            return y - 100f;
        }

        static float Requests(HubController hub, Transform content, float y)
        {
            var requests = Services.State.redemptions;
            if (requests == null || requests.Count == 0) return y;
            Ui.Label(content, "Your requests", 56, Theme.Text, new Vector2(0f, y - 40f), new Vector2(CardW, 84f), TextAnchor.MiddleLeft, Ui.Top, true);
            y -= 90f;
            foreach (var r in requests)
            {
                bool sent = r.status == "sent", rejected = r.status == "rejected";
                var row = Kit.Card(content, new Vector2(0f, y - 80f), new Vector2(CardW, 160f), null, Ui.Top).transform;
                Ui.FitLine(Kit.Strong(row, "₹" + r.rupees + "  " + r.brand, 42, Theme.Text, new Vector2(-140f, 34f), new Vector2(660f, 58f)), 28);
                var detail = sent ? "Code: " + r.code
                    : rejected ? "Not approved" + (string.IsNullOrEmpty(r.note) ? "" : ": " + r.note) + ". Diamonds returned."
                    : "Requested " + r.day + ". Waiting for review.";
                Ui.Fit(Kit.Label(row, detail, 30, sent ? Theme.Coin : Theme.TextDim, new Vector2(sent ? -75f : 0f, -34f), new Vector2(sent ? 780f : 930f, 46f)), 20);
                var tag = Kit.Plate(row, sent ? Theme.Good : rejected ? Theme.Bad : Theme.Inset, new Vector2(370f, 36f), new Vector2(210f, 60f), 999f, null, 0f, false);
                Kit.Strong(tag.transform, sent ? "Sent" : rejected ? "Refunded" : "Pending", 32, Theme.Text, Vector2.zero, new Vector2(200f, 50f), TextAnchor.MiddleCenter);
                if (sent)
                {
                    var code = r.code;
                    Kit.Btn(row, "Copy", Theme.Accent, new Vector2(380f, -32f), new Vector2(190f, 72f), () =>
                    {
                        GUIUtility.systemCopyBuffer = code;
                        hub.Toast("Code copied");
                    }, null, 34);
                }
                y -= 180f;
            }
            return y;
        }

        /// <summary>
        /// Guests sign in first (the server requires it). Then the player confirms the card, the price and
        /// that they are 18 or older (GDD: redemption is 18+), and only then is the request sent.
        /// </summary>
        static void Request(HubController hub, GiftCard card)
        {
            void Confirm() => HubPopups.Redeem(hub, card, Services.Wallet.Diamonds, () =>
                Services.Backend.RequestRedemption(card.id, true, reply =>
                {
                    Services.Apply(reply.state);
                    if (reply.ok) HubPopups.Message(hub, "Request sent", reply.message);
                    else hub.Toast(reply.message);
                }));

            if (Services.Backend.Online && Services.Auth.IsGuest)
                HubPopups.SignIn(hub, "Sign in to redeem gift cards. It keeps your diamonds safe and tells us where to send your code.", Confirm);
            else Confirm();
        }
    }
}
