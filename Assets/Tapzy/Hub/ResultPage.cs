using Tapzy.Contract;
using Tapzy.Core;
using Tapzy.UI;
using UnityEngine;
using UnityEngine.UI;

namespace Tapzy.Hub
{
    /// <summary>
    /// The end of a round (GDD v2 screen 7): the score or the outcome, what it paid (which then flies to the balance), today's
    /// diamond limits, missions it finished, and the next game that still pays. It shows exactly what the backend replied.
    /// </summary>
    public static class ResultPage
    {
        const float CardW = 1000f;
        static RoundReply celebrated; // the counting, sounds and flying coins play once, not on every redraw

        public static void Draw(HubController hub, RectTransform root, RoundReply reply, GameDefinition game)
        {
            if (reply == null)
            {
                hub.Back();
                return;
            }
            var first = celebrated != reply;
            celebrated = reply;

            if (game != null) HubScreens.GameIcon(root, game, new Vector2(-444f, -100f), 112f, Ui.Top);
            Ui.FitLine(Ui.Label(root, game != null ? GameCards.ShortName(game) : "Result", 60, Theme.Text, new Vector2(-180f, -100f), new Vector2(376f, 90f), TextAnchor.MiddleLeft, Ui.Top, true), 36);
            HubPages.Balances(hub, root);

            var glow = Ui.Node(root, "Glow", Vector2.zero, Vector2.zero, Ui.Top); // behind the scrolling part, whose edge would cut it off
            var content = Ui.Scroll(Ui.Fill(root, "Body", 0f, 180f, 0f, 200f));
            var y = 0f;
            Headline(hub, content, glow, reply, game, first, ref y);
            if (!reply.accepted)
            {
                var bad = Kit.OutlinedCard(content, new Vector2(0f, y - 95f), new Vector2(CardW, 190f), Theme.Bad, null, 6f, Ui.Top);
                Kit.Strong(bad.transform, reply.rejectReason, 38, Theme.Text, Vector2.zero, new Vector2(900f, 140f), TextAnchor.MiddleCenter);
                y -= 215f;
            }
            else
            {
                Earned(hub, content, reply, first, ref y);
                Today(content, reply, game, ref y);
                Double(hub, content, reply, ref y);
                foreach (var m in reply.missionsDone) MissionDone(hub, content, m, ref y);
            }

            var next = NextGame(game);
            if (next != null)
            {
                var left = Services.State.DiamondsLeft(next.id);
                GameCards.Next(hub, content, next, "Still pays " + (left == 1 ? "1 diamond" : left + " diamonds") + " today", new Vector2(0f, y - 105f), new Vector2(CardW, 210f));
                y -= 235f;
            }
            Ui.SetContentHeight(content, -y + 20f);

            Kit.IconBtn(root, Icon.Home, Theme.Accent, new Vector2(-420f, 100f), 160f, () => hub.Show(HubController.Tab.Home), Ui.Bottom).SetSize(160f, 150f);
            Kit.Btn(root, "Play again", Theme.Coin, new Vector2(90f, 100f), new Vector2(820f, 150f), () =>
            {
                if (game == null) hub.Back();
                else if (game.IsBoard) hub.StartGame(game, Services.SceneLoader.LastMode);
                else hub.StartGame(game, RoundMode.Solo);
            }, Ui.Bottom, 68);
        }

        // ---------- the score, or who won ----------

        static void Headline(HubController hub, RectTransform content, RectTransform glow, RoundReply reply, GameDefinition game, bool first, ref float y)
        {
            var board = game != null && game.IsBoard;
            // on one phone the result belongs to everyone at the table, so it names no winner here
            var together = board && Services.SceneLoader.LastMode.play == GameMode.PassAndPlay;
            var won = board && reply.accepted && reply.won && !together;
            var best = !board && reply.accepted && reply.newBest;
            var glad = won || best;
            HubFx.Rays(glow, new Vector2(0f, -180f - (won ? 190f : board ? 190f : 235f)), glad ? 1000f : 800f, glad ? Theme.Coin.Alpha(0.5f) : new Color(1f, 1f, 1f, 0.16f), null, glad ? 16f : 5f);

            if (board)
            {
                if (won) Pop(Kit.Draw(Ui.Node(content, "Trophy", new Vector2(0f, y - 160f), new Vector2(10f, 10f), Ui.Top), Icon.Trophy, Vector2.zero, 270f), first);
                var words = !reply.accepted || together ? "Match over" : won ? "You won!" : "You lost";
                Pop(Ui.Label(content, words, 150, won ? Theme.Coin : Theme.Text, new Vector2(0f, y - (won ? 365f : 190f)), new Vector2(1000f, 190f), anchor: Ui.Top, bold: true), first);
                y -= won ? 470f : 330f;
            }
            else
            {
                if (best)
                {
                    var ribbon = Kit.Plate(content, Theme.Flame, new Vector2(0f, y - 62f), new Vector2(430f, 96f), 30f, Ui.Top, 8f);
                    Kit.Draw(ribbon.transform, Icon.Crown, new Vector2(-150f, 14f), 104f);
                    Ui.Label(ribbon.transform, "New best!", 56, Theme.Text, new Vector2(44f, 5f), new Vector2(300f, 80f), bold: true);
                    Pop(ribbon, first);
                }
                else Kit.Strong(content, "Your score", 44, Theme.TextDim, new Vector2(0f, y - 62f), new Vector2(600f, 60f), TextAnchor.MiddleCenter, Ui.Top);
                var score = Ui.Label(content, reply.score.ToString("N0"), 230, Theme.Text, new Vector2(0f, y - 235f), new Vector2(1000f, 250f), anchor: Ui.Top, bold: true);
                Ui.FitLine(score, 120);
                if (first && reply.score > 0) CountUp.Run(score, 0, reply.score, 0.8f, ticks: true);
                Kit.Strong(content, reply.newBest && reply.previousBest > 0 ? "Previous best " + reply.previousBest.ToString("N0") : "Best " + reply.personalBest.ToString("N0"),
                    40, Theme.TextDim, new Vector2(0f, y - 375f), new Vector2(900f, 56f), TextAnchor.MiddleCenter, Ui.Top);
                y -= 425f;
            }
            if (!first || !glad) return;
            HubFx.Confetti(hub.FxLayer, 80);
            Sfx.Play(won ? Cue.Win : Cue.Best, 0.9f);
            Haptics.Celebrate();
        }

        static void Pop(Component c, bool first)
        {
            if (first) c.gameObject.AddComponent<PopIn>().from = 0.4f;
        }

        // ---------- what it paid ----------

        static void Earned(HubController hub, Transform content, RoundReply reply, bool first, ref float y)
        {
            var both = reply.diamondsEarned > 0;
            var size = new Vector2(both ? (CardW - 20f) * 0.5f : CardW, 190f);
            if (both) Tile(Icon.Diamond, reply.diamondsEarned, Theme.Diamond, (CardW - size.x) * 0.5f, 1.15f, y);
            Tile(Icon.Coin, reply.coinsEarned, Theme.Coin, both ? (size.x - CardW) * 0.5f : 0f, 1f, y);
            y -= 214f;

            void Tile(Icon icon, int amount, Color ink, float x, float delay, float top)
            {
                var card = Kit.Card(content, new Vector2(x, top - size.y * 0.5f), size, null, Ui.Top);
                card.name = "Earned " + icon;
                Kit.Strong(card.transform, icon == Icon.Coin ? "Coins earned" : amount == 1 ? "Diamond earned" : "Diamonds earned", 34, Theme.TextDim,
                    new Vector2(0f, 62f), new Vector2(size.x - 40f, 48f), TextAnchor.MiddleCenter);
                var row = Kit.Tally(card.transform, icon, "+" + amount.ToString("N0"), new Vector2(0f, -22f), 124f, ink);
                if (!first || amount <= 0) return;
                CountUp.Run(row.GetComponentInChildren<Text>(), 0, amount, 0.7f, "+", ticks: icon == Icon.Coin);
                HubFx.Fly(hub, icon, amount, row.GetChild(row.childCount - 1), delay); // from the icon, once the count is done
            }
        }

        /// <summary>Why it paid diamonds or not, and how much of today's limits is used.</summary>
        static void Today(Transform content, RoundReply reply, GameDefinition game, ref float y)
        {
            var card = Kit.Card(content, new Vector2(0f, y - 125f), new Vector2(CardW, 250f), null, Ui.Top);
            Kit.Draw(card.transform, Icon.Diamond, new Vector2(-430f, 78f), 62f);
            Ui.Fit(Kit.Strong(card.transform, reply.diamondNote, 38, Theme.Text, new Vector2(40f, 78f), new Vector2(850f, 56f)), 22);
            Limit(game != null ? GameCards.ShortName(game) + " today" : "This game today", reply.gameDiamondsToday, reply.gameDiamondLimit, 2f);
            Limit("All games today", reply.diamondsToday, reply.diamondsDailyMax, -68f);
            y -= 275f;

            void Limit(string label, int used, int limit, float at)
            {
                Ui.FitLine(Kit.Strong(card.transform, label, 34, Theme.TextDim, new Vector2(-280f, at), new Vector2(370f, 50f)), 24);
                Kit.Bar(card.transform, new Vector2(185f, at), 560f, 36f, (float)used / Mathf.Max(1, limit), Theme.Diamond);
                Ui.Label(card.transform, used + " / " + limit, 34, Theme.Text, new Vector2(185f, at + 1f), new Vector2(400f, 46f), bold: true);
            }
        }

        /// <summary>The rewarded ad: double this round's coins, once.</summary>
        static void Double(HubController hub, Transform content, RoundReply reply, ref float y)
        {
            if (reply.doubleCoins <= 0) return;
            var extra = reply.doubleCoins;
            Button twice = null;
            twice = Kit.IconLabelBtn(content, "Watch ad: double coins  +" + extra.ToString("N0"), Icon.Play, Theme.Good, new Vector2(0f, y - 65f), new Vector2(CardW, 130f), () =>
            {
                twice.interactable = false;
                var origin = HubFx.ScreenPos(twice);
                Services.Wallet.DoubleLastRound(r =>
                {
                    if (r.ok)
                    {
                        reply.doubleCoins = 0;
                        HubFx.Fly(hub, Icon.Coin, r.coins > 0 ? r.coins : extra, origin);
                        hub.Redraw(); // the offer is gone
                    }
                    else
                    {
                        hub.Toast(r.message);
                        if (twice != null) twice.interactable = true;
                    }
                });
            }, Ui.Top, 50, true);
            y -= 155f;
        }

        /// <summary>A mission this round finished, claimed right here.</summary>
        static void MissionDone(HubController hub, Transform content, string description, ref float y)
        {
            var s = Services.State;
            var m = s.missions.Find(x => x.description == description && x.completed) ?? s.weekly.Find(x => x.description == description && x.completed);
            var claimed = m != null && m.claimed;
            var row = Kit.OutlinedCard(content, new Vector2(0f, y - 70f), new Vector2(CardW, 140f), claimed ? Theme.PanelLight : Theme.Good, Theme.Inset, 5f, Ui.Top);
            row.name = "Mission done";
            Kit.Draw(row.transform, Icon.Check, new Vector2(-425f, 2f), 70f);
            Kit.Strong(row.transform, claimed ? "Mission claimed" : "Mission done", 30, claimed ? Theme.TextDim : Theme.Good, new Vector2(-70f, 28f), new Vector2(600f, 40f));
            Ui.Fit(Kit.Strong(row.transform, description, 36, Theme.Text, new Vector2(-70f, -18f), new Vector2(600f, 52f)), 24);
            if (!claimed)
            {
                Button claim = null;
                claim = Kit.Btn(row.transform, "Claim", Theme.Coin, new Vector2(362f, 4f), new Vector2(210f, 96f), () =>
                {
                    if (m != null) MissionsScreen.Claim(hub, m.id, claim);
                    else hub.Show(HubController.Tab.Missions);
                }, null, 46);
                claim.gameObject.AddComponent<Pulse>().amount = 0.04f;
            }
            y -= 162f;
        }

        /// <summary>The game that still pays the most diamonds today, other than the one just played.</summary>
        static GameDefinition NextGame(GameDefinition current)
        {
            GameDefinition best = null;
            var bestLeft = 0;
            foreach (var g in Services.Games)
            {
                if (g == current) continue;
                var left = Services.State.DiamondsLeft(g.id);
                if (left <= bestLeft) continue;
                best = g;
                bestLeft = left;
            }
            return best;
        }
    }
}
