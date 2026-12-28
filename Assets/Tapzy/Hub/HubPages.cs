using Tapzy.UI;
using UnityEngine;

namespace Tapzy.Hub
{
    /// <summary>
    /// What the full-screen pages share: their title and the balances at the top. Each page has its own file
    /// (CalendarPage, SpinPage, ResultPage, ModePage, LeaderboardPage, ProfilePage).
    /// </summary>
    public static class HubPages
    {
        /// <summary>A page's title beside its back button, with an optional line under it.</summary>
        public static void Title(Transform root, string title, string subtitle = null, float width = 560f)
        {
            var x = -390f + width * 0.5f;
            Ui.FitLine(Ui.Label(root, title, 80, Theme.Text, new Vector2(x, subtitle == null ? -100f : -82f), new Vector2(width, 100f), TextAnchor.MiddleLeft, Ui.Top, true), 50);
            if (subtitle != null)
                Ui.FitLine(Kit.Strong(root, subtitle, 34, Theme.TextDim, new Vector2(x, -150f), new Vector2(width, 46f), TextAnchor.MiddleLeft, Ui.Top), 24);
        }

        /// <summary>Coins and diamonds at a page's top right, where its rewards fly to.</summary>
        public static void Balances(HubController hub, Transform root)
        {
            hub.Purse.Pill(root, Icon.Coin, new Vector2(150f, -100f), new Vector2(250f, 86f), Ui.Top);
            hub.Purse.Pill(root, Icon.Diamond, new Vector2(400f, -100f), new Vector2(220f, 86f), Ui.Top);
        }
    }
}
