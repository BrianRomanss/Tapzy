using System;
using System.Collections.Generic;
using Tapzy.Contract;
using Tapzy.Core;
using Tapzy.UI;
using UnityEngine;
using UnityEngine.UI;

namespace Tapzy.Hub
{
    /// <summary>A board game's own page (GDD v2 screen 6): the table, a match against bots, and the other ways to play.</summary>
    public static class ModePage
    {
        const float CardW = 1000f;
        static readonly Dictionary<string, BotLevel> levels = new Dictionary<string, BotLevel>();
        static readonly Dictionary<string, int> seatsPicked = new Dictionary<string, int>();
        static readonly Dictionary<string, int> variantPicked = new Dictionary<string, int>();

        public static void Draw(HubController hub, RectTransform root, GameDefinition game)
        {
            if (game == null)
            {
                hub.Back();
                return;
            }
            var d = Services.State.Game(game.id);
            Kit.Back(root, hub.Back);
            HubPages.Title(root, GameCards.Name(game), null, 480f);
            var left = d?.Left ?? 0;
            Kit.Pill(root, Icon.Diamond, left > 0 ? left + " of " + d.limit + " left today" : "Limit reached", new Vector2(310f, -100f), new Vector2(390f, 92f), Ui.Top);

            var content = Ui.Scroll(Ui.Fill(root, "Body", 0f, 190f, 0f, 0f));
            var y = -10f;
            GameCards.Poster(content, game, new Vector2(0f, y - 195f), new Vector2(CardW, 390f));
            y -= 412f;

            // the table: how many players and which rules, shared by the bots and Pass and Play
            var maxSeats = game.maxBots + 1;
            if (!seatsPicked.TryGetValue(game.id, out var seats)) seats = maxSeats;
            seats = Mathf.Clamp(seats, game.minPlayers, maxSeats);
            if (!variantPicked.TryGetValue(game.id, out var variant)) variant = 0;
            var variants = game.variants ?? new string[0];
            variant = variants.Length > 0 ? Mathf.Clamp(variant, 0, variants.Length - 1) : 0;
            bool pickSeats = maxSeats > game.minPlayers, pickRules = variants.Length > 1;
            if (pickSeats || pickRules)
            {
                var note = pickRules && game.variantNotes != null && variant < game.variantNotes.Length ? game.variantNotes[variant] : null;
                var h = (pickSeats ? 116f : 0f) + (pickRules ? 116f : 0f) + (note != null ? 46f : 0f) + 34f;
                var table = Kit.Card(content, new Vector2(0f, y - h * 0.5f), new Vector2(CardW, h), Theme.Inset, Ui.Top).transform;
                var line = h * 0.5f - 74f;
                if (pickSeats)
                {
                    var options = new List<string>();
                    for (var n = game.minPlayers; n <= maxSeats; n++) options.Add(n.ToString());
                    Choices(hub, table, "Players", options.ToArray(), seats - game.minPlayers, line, i => seatsPicked[game.id] = game.minPlayers + i);
                    line -= 116f;
                }
                if (pickRules) Choices(hub, table, "Rules", variants, variant, line, i => variantPicked[game.id] = i);
                if (note != null) Ui.FitLine(Kit.Strong(table, note, 32, Theme.TextDim, new Vector2(0f, line - 76f), new Vector2(CardW - 70f, 44f), TextAnchor.MiddleCenter), 24);
                y -= h + 22f;
            }

            // against bots
            if (!levels.TryGetValue(game.id, out var level) || !game.botLevels) level = BotLevel.Medium;
            var botH = game.botLevels ? 400f : 284f;
            var bot = Kit.Card(content, new Vector2(0f, y - botH * 0.5f), new Vector2(CardW, botH), null, Ui.Top).transform;
            var top = botH * 0.5f - 66f;
            Ui.Label(bot, game.botLevels ? "Play vs Bot" : "Play vs Bots", 62, Theme.Text, new Vector2(-230f, top), new Vector2(500f, 90f), TextAnchor.MiddleLeft, bold: true);
            var pays = level == BotLevel.Easy ? 0 : level == BotLevel.Hard ? game.winHard : game.winMedium;
            if (pays > 0)
            {
                var prize = Kit.Tally(bot, Icon.Diamond, "+" + pays, new Vector2(460f, top), 66f, Theme.Diamond, TextAnchor.MiddleRight);
                Kit.Strong(bot, "Win", 40, Theme.TextDim, new Vector2(460f - prize.sizeDelta.x - 76f, top), new Vector2(110f, 60f), TextAnchor.MiddleRight);
            }
            else Kit.Strong(bot, "Coins only", 40, Theme.TextDim, new Vector2(340f, top), new Vector2(240f, 60f), TextAnchor.MiddleRight);
            if (game.botLevels)
            {
                var names = new[] { "Easy", "Medium", "Hard" };
                for (var i = 0; i < 3; i++)
                {
                    var l = (BotLevel)i;
                    Kit.Chip(bot, names[i], l == level, new Vector2(-315f + i * 315f, top - 116f), new Vector2(298f, 100f), () =>
                    {
                        levels[game.id] = l;
                        hub.Redraw();
                    }, null, 44);
                }
            }
            Kit.Btn(bot, "Play", Theme.Good, new Vector2(0f, -botH * 0.5f + 88f), new Vector2(928f, 130f),
                () => hub.StartGame(game, RoundMode.VsBot(level, seats - 1, variant)), null, 66).gameObject.AddComponent<Pulse>().amount = 0.015f;
            y -= botH + 22f;

            // the other ways to play
            Way(content, Icon.Globe, "Quick Match", game.online ? "Online: +" + game.winOnline + (game.winOnline == 1 ? " diamond" : " diamonds") : "Coming soon", new Vector2(-255f, y - 95f),
                () => GoOnline(hub, game, () => HubPopups.Searching(hub, game)));
            Way(content, Icon.Lock, "Private Room", game.online ? "Invite with a code" : "Coming soon", new Vector2(255f, y - 95f),
                () => GoOnline(hub, game, () => HubPopups.Room(hub, game)));
            y -= 210f;
            Way(content, Icon.Phone, "Pass and Play", game.passAndPlay ? "One phone, coins only" : "Coming soon", new Vector2(-255f, y - 95f), () =>
            {
                if (game.passAndPlay) hub.StartGame(game, RoundMode.SamePhone(seats, variant));
                else hub.Toast("Pass and Play is coming for " + game.title + ".");
            });
            var rank = Way(content, Icon.Trophy, "Leaderboard", "This week's ranks", new Vector2(255f, y - 95f), () => hub.Open(HubController.Page.Leaderboard, game));
            Services.Backend.GetLeaderboard(game.id, board =>
            {
                if (rank != null && board.player != null) rank.text = "You're #" + board.player.rank + " this week";
            });
            y -= 210f;
            Kit.Label(content, "No entry fee. Every match pays coins. Diamonds come from winning against " + (game.botLevels ? "a Medium or Hard bot" : "bots") +
                    (game.online ? " or online." : "."),
                30, Theme.TextDim, new Vector2(0f, y - 44f), new Vector2(CardW - 40f, 86f), TextAnchor.MiddleCenter, anchor: Ui.Top);
            y -= 100f;
            Ui.SetContentHeight(content, -y + 20f);
        }

        /// <summary>A named row of options with one picked.</summary>
        static void Choices(HubController hub, Transform card, string label, string[] options, int picked, float y, Action<int> pick)
        {
            Kit.Strong(card, label, 42, Theme.Text, new Vector2(-355f, y), new Vector2(220f, 60f));
            const float left = -250f, right = 470f;
            var w = (right - left) / options.Length;
            for (var i = 0; i < options.Length; i++)
            {
                var index = i;
                Kit.Chip(card, options[i], i == picked, new Vector2(left + w * (i + 0.5f), y), new Vector2(w - 16f, 98f), () =>
                {
                    pick(index);
                    hub.Redraw();
                }, null, 42);
            }
        }

        static Text Way(Transform parent, Icon icon, string title, string sub, Vector2 pos, Action onClick)
        {
            var card = Kit.Card(parent, pos, new Vector2(490f, 190f), null, Ui.Top).transform;
            card.name = "Way " + title;
            Kit.Draw(card, icon, new Vector2(-172f, 4f), 108f);
            Ui.FitLine(Ui.Label(card, title, 46, Theme.Text, new Vector2(62f, 28f), new Vector2(340f, 70f), TextAnchor.MiddleLeft, bold: true), 30);
            var t = Ui.FitLine(Kit.Strong(card, sub, 31, Theme.TextDim, new Vector2(62f, -30f), new Vector2(340f, 46f)), 22);
            Kit.Tap(card, onClick);
            return t;
        }

        /// <summary>Online needs the server, a game that plays online, and a signed-in account (GDD: guests cannot play online).</summary>
        static void GoOnline(HubController hub, GameDefinition game, Action open)
        {
            if (!game.online) hub.Toast("Online play is coming for " + game.title + ".");
            else if (!Services.Backend.Online) hub.Toast("Online play needs the Tapzy server.");
            else if (Services.Auth.IsGuest) HubPopups.SignIn(hub, "Sign in to play online. Your opponent sees your name, never your number or email.", open);
            else open();
        }
    }
}
