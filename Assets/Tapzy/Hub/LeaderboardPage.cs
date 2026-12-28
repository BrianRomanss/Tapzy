using Tapzy.Core;
using Tapzy.UI;
using UnityEngine;

namespace Tapzy.Hub
{
    /// <summary>This week's ranks for one game: the top three on a podium, the rest below, the player's own pinned at the bottom.</summary>
    public static class LeaderboardPage
    {
        const float CardW = 1000f;
        static readonly Color Silver = Theme.Hex("C9D1E4"), Bronze = Theme.Hex("E0935A");

        public static void Draw(HubController hub, RectTransform root, GameDefinition game)
        {
            var games = GameCards.BoardsFirst();
            if (games.Count == 0) return;
            var g = game != null ? game : games[0];
            Kit.Back(root, hub.Back);
            HubPages.Title(root, "Leaderboard", "Top " + Economy.LeaderboardWinners + " win " + Economy.LeaderboardReward.ToString("N0") + " coins every week", 800f);
            GameCards.Strip(root, g.id, new Vector2(0f, -262f), hub.Turn);

            var practice = !Services.Backend.Online;
            var list = Ui.Scroll(Ui.Fill(root, "List", 0f, 340f, 0f, practice ? 236f : 186f));
            var pinned = Ui.Node(root, "Pinned", new Vector2(0f, 98f), new Vector2(CardW, 140f), Ui.Bottom);
            if (practice)
                Kit.Label(pinned, "Practice board. Real players and prizes arrive when Tapzy goes online.", 28, Theme.TextDim, new Vector2(0f, 98f), new Vector2(CardW, 40f), TextAnchor.MiddleCenter);
            Services.Backend.GetLeaderboard(g.id, board =>
            {
                if (list == null) return; // rebuilt before the reply arrived
                Podium(list, g, board);
                var y = -634f;
                for (var i = 3; i < board.top.Count; i++)
                {
                    Row(list, board.top[i], new Vector2(0f, y - 54f));
                    y -= 118f;
                }
                Ui.SetContentHeight(list, -y + 20f);

                // the player's own rank
                var me = Kit.Card(pinned, Vector2.zero, new Vector2(CardW, 140f), Theme.Accent).transform;
                Kit.Face(me, Services.State.displayName, new Vector2(-260f, 4f), 98f);
                if (board.player != null)
                {
                    Ui.FitLine(Ui.Label(me, "#" + board.player.rank, 56, Theme.Coin, new Vector2(-400f, 4f), new Vector2(160f, 84f), bold: true), 30);
                    Ui.Label(me, "You", 48, Theme.Text, new Vector2(-10f, 4f), new Vector2(360f, 76f), TextAnchor.MiddleLeft, bold: true);
                    Ui.FitLine(Ui.Label(me, board.player.score.ToString("N0"), 48, Theme.Text, new Vector2(330f, 4f), new Vector2(290f, 76f), TextAnchor.MiddleRight, bold: true), 28);
                }
                else
                {
                    Ui.Label(me, "–", 56, Theme.TextDim, new Vector2(-400f, 4f), new Vector2(120f, 84f), bold: true);
                    Ui.FitLine(Kit.Strong(me, "Play to get a rank", 38, Theme.Text, new Vector2(28f, 4f), new Vector2(460f, 60f)), 26);
                    Kit.Btn(me, "Play", Theme.Good, new Vector2(365f, 4f), new Vector2(210f, 100f), () => hub.PlayGame(g), null, 48);
                }
            });
        }

        /// <summary>The top three on blocks of gold, silver and bronze, in the game's own colours.</summary>
        public static void Podium(Transform list, GameDefinition g, Leaderboard board)
        {
            var stage = GameCards.Stage(list, g, new Vector2(0f, -310f), new Vector2(CardW, 600f), new Vector2(0f, 60f)).transform;
            stage.name = "Podium";
            var name = Ui.Label(stage, GameCards.Name(g), 58, Theme.Text, new Vector2(0f, 246f), new Vector2(700f, 90f), bold: true);
            Ui.FitLine(name, 36);
            if (board.top.Count == 0)
            {
                Ui.Label(stage, "No scores yet this week", 52, Theme.Text, new Vector2(0f, 20f), new Vector2(880f, 80f), bold: true);
                Ui.Label(stage, "Be the first!", 44, Theme.Text, new Vector2(0f, -50f), new Vector2(880f, 70f), bold: true);
                return;
            }
            var height = new[] { 236f, 200f, 176f };
            var across = new[] { 0f, -312f, 312f };
            var colours = new[] { Theme.Coin, Silver, Bronze };
            for (var i = 0; i < 3 && i < board.top.Count; i++)
            {
                var e = board.top[i];
                var x = across[i];
                var h = height[i];
                var floor = -276f;
                var block = Kit.Plate(stage, colours[i], new Vector2(x, floor + h * 0.5f), new Vector2(296f, h), 26f, null, 8f).transform;
                Ui.FitLine(Kit.Strong(block, e.isPlayer ? "You" : e.name, 36, Theme.Dark, new Vector2(0f, h * 0.5f - 38f), new Vector2(262f, 50f), TextAnchor.MiddleCenter), 20);
                Ui.FitLine(Kit.Strong(block, e.score.ToString("N0"), 34, Theme.Dark.Alpha(0.75f), new Vector2(0f, h * 0.5f - 80f), new Vector2(262f, 46f), TextAnchor.MiddleCenter), 20);
                Ui.Label(block, (i + 1).ToString(), i == 0 ? 100 : 62, Theme.Text, new Vector2(0f, -h * 0.5f + (i == 0 ? 66f : 46f)), new Vector2(200f, 130f), bold: true);
                var size = i == 0 ? 168f : 140f;
                var at = new Vector2(x, floor + h + size * 0.5f + 4f);
                if (e.isPlayer) Kit.Dot(stage, Theme.Coin, at, size + 18f);
                Kit.Face(stage, e.name, at, size);
                if (i == 0)
                {
                    var crown = Kit.Draw(stage, Icon.Crown, at + new Vector2(0f, size * 0.5f + 14f), 92f);
                    crown.gameObject.AddComponent<Bob>().height = 4f;
                }
            }
        }

        static void Row(Transform list, LeaderboardEntry e, Vector2 pos)
        {
            var row = Kit.Card(list, pos, new Vector2(CardW, 108f), e.isPlayer ? Theme.Accent : (Color?)null, Ui.Top).transform;
            var wins = e.rank <= Economy.LeaderboardWinners;
            Ui.FitLine(Ui.Label(row, e.rank.ToString(), 44, wins ? Theme.Coin : Theme.TextDim, new Vector2(-430f, 4f), new Vector2(100f, 70f), bold: true), 26);
            Kit.Face(row, e.name, new Vector2(-324f, 3f), 80f);
            Ui.FitLine(Kit.Strong(row, e.isPlayer ? e.name + " (you)" : e.name, 40, Theme.Text, new Vector2(-24f, 3f), new Vector2(480f, 60f)), 24);
            Ui.FitLine(Ui.Label(row, e.score.ToString("N0"), 42, Theme.Text, new Vector2(350f, 4f), new Vector2(250f, 70f), TextAnchor.MiddleRight, bold: true), 26);
        }
    }
}
