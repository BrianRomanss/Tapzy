using System;
using Tapzy.Core;
using Tapzy.UI;
using UnityEngine;

namespace Tapzy.Hub
{
    /// <summary>The player's name and account, their best scores, and the settings.</summary>
    public static class ProfilePage
    {
        const float CardW = 1000f;

        public static void Draw(HubController hub, RectTransform root)
        {
            var s = Services.State;
            Kit.Back(root, hub.Back);
            HubPages.Title(root, "Profile");
            var content = Ui.Scroll(Ui.Fill(root, "Body", 0f, 190f, 0f, 0f));
            var y = -10f;

            // who they are
            var guest = s.isGuest && Services.Backend.Online;
            var h = guest ? 390f : 250f;
            var me = Kit.Card(content, new Vector2(0f, y - h * 0.5f), new Vector2(CardW, h), null, Ui.Top).transform;
            var mid = h * 0.5f - 122f;
            Kit.Dot(me, Theme.Coin, new Vector2(-365f, mid), 206f);
            Kit.Face(me, s.displayName, new Vector2(-365f, mid), 190f);
            var field = Ui.Input(me, s.displayName, "Your name", new Vector2(110f, mid + 34f), new Vector2(700f, 112f), value =>
            {
                if (value == Services.State.displayName) return;
                Services.Backend.SetDisplayName(value, reply =>
                {
                    hub.Toast(reply.message);
                    Services.Apply(reply.state);
                });
            });
            field.GetComponent<UnityEngine.UI.Image>().color = Theme.Inset;
            field.textComponent.font = Ui.StrongFont;
            string account;
            if (!s.isGuest)
                account = (s.linkedGoogle ? "Signed in with Google" : "Signed in with your phone") + (string.IsNullOrEmpty(s.accountLabel) ? "" : ": " + s.accountLabel);
            else if (Services.Backend.Online) account = "Guest. Sign in to keep your progress and redeem.";
            else account = "Guest. Sign-in arrives when Tapzy goes online.";
            Ui.FitLine(Kit.Strong(me, account, 32, Theme.TextDim, new Vector2(110f, mid - 60f), new Vector2(700f, 50f)), 20);
            if (guest)
                Kit.Btn(me, "Sign in with Google or phone", Theme.Good, new Vector2(0f, -h * 0.5f + 88f), new Vector2(928f, 124f),
                    () => HubPopups.SignIn(hub, "Keep your coins, diamonds and scores safe, on any phone."), null, 46);
            y -= h + 24f;

            // best scores
            Heading(content, "Best scores", ref y);
            var games = GameCards.BoardsFirst();
            for (var i = 0; i < games.Count; i++)
            {
                var g = games[i];
                var card = Kit.Card(content, new Vector2(i % 2 == 0 ? -255f : 255f, y - 68f - i / 2 * 152f), new Vector2(490f, 136f), null, Ui.Top).transform;
                HubScreens.GameIcon(card, g, new Vector2(-174f, 3f), 104f);
                Ui.FitLine(Kit.Strong(card, GameCards.Name(g), 36, Theme.Text, new Vector2(56f, 28f), new Vector2(330f, 50f)), 24);
                var best = s.BestFor(g.id);
                if (best > 0) Ui.FitLine(Ui.Label(card, best.ToString("N0"), 42, Theme.Coin, new Vector2(56f, -22f), new Vector2(330f, 62f), TextAnchor.MiddleLeft, bold: true), 26);
                else Kit.Strong(card, "Not played yet", 30, Theme.TextDim, new Vector2(56f, -22f), new Vector2(330f, 46f));
            }
            y -= Mathf.CeilToInt(games.Count / 2f) * 152f + 14f;

            // switches
            Heading(content, "Settings", ref y);
            const float line = 116f;
            var box = Kit.Card(content, new Vector2(0f, y - line * 2f - 12f), new Vector2(CardW, line * 4f + 24f), null, Ui.Top).transform;
            var at = line * 1.5f + 4f;
            void Setting(Icon icon, string label, bool on, Action<Switch> flip)
            {
                Switch.Row(box, icon, label, on, new Vector2(0f, at), new Vector2(CardW - 20f, line - 8f), flip);
                at -= line;
                if (at > -line * 2f) Kit.Shape(box, Theme.Dark.Alpha(0.35f), new Vector2(0f, at + line * 0.5f), new Vector2(CardW - 90f, 4f), 2f);
            }
            Setting(Icon.Sound, "Sound", Services.SoundOn, w => Services.SoundOn = w.On);
            Setting(Icon.Music, "Music", Music.Enabled, w => Music.Enabled = w.On);
            Setting(Icon.Vibrate, "Vibration", Haptics.Enabled, w =>
            {
                Haptics.Enabled = w.On;
                if (w.On) Haptics.Medium();
            });
            // the phone may say no to notifications: the switch then slides back
            Setting(Icon.Bell, "Notifications", Reminders.On, w => Reminders.Toggle(message =>
            {
                hub.Toast(message);
                if (w != null) w.Set(Reminders.On);
            }));
            y -= line * 4f + 48f;

            Kit.IconLabelBtn(content, "Rules", Icon.Info, Theme.Panel, new Vector2(-255f, y - 60f), new Vector2(490f, 120f),
                () => HubPopups.Message(hub, "Rules", HubPopups.RulesText), Ui.Top, 42, true);
            Kit.IconLabelBtn(content, "Privacy", Icon.Lock, Theme.Panel, new Vector2(255f, y - 60f), new Vector2(490f, 120f),
                () => HubPopups.Message(hub, "Privacy", HubPopups.PrivacyText), Ui.Top, 42, true);
            y -= 146f;
            Kit.Btn(content, "Delete my data", Theme.Inset, new Vector2(0f, y - 50f), new Vector2(460f, 100f), () => HubPopups.Confirm(hub, "Delete everything?",
                "Your coins, diamonds, Embers, streak, skins and scores will be erased. This cannot be undone.", "Delete",
                () => Services.Backend.DeleteMyData(reply =>
                {
                    Services.Apply(reply.state);
                    hub.Toast(reply.message);
                })), Ui.Top, 38, Theme.Bad);
            y -= 130f;
            Ui.SetContentHeight(content, -y + 20f);
        }

        static void Heading(Transform content, string text, ref float y)
        {
            Ui.Label(content, text, 56, Theme.Coin, new Vector2(0f, y - 40f), new Vector2(CardW, 84f), TextAnchor.MiddleLeft, Ui.Top, true);
            y -= 92f;
        }
    }
}
