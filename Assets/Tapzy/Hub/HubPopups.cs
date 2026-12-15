using System;
using Tapzy.Core;
using Tapzy.UI;
using UnityEngine;
using UnityEngine.UI;

namespace Tapzy.Hub
{
    /// <summary>Popups over the hub: daily reward, game result, messages and confirmations.</summary>
    public static class HubPopups
    {
        public const string RulesText =
            "Tapzy is free to play.\n\n" +
            "• Only coins can be bought. Diamonds and Embers are never sold, in any pack or plan.\n" +
            "• Bought coins buy skins and items only. They never become diamonds, restore a calendar day or pay for a match or a spin.\n" +
            "• Nothing is ever staked: no game, match, room or spin has an entry fee.\n" +
            "• Rewards come from Tapzy. If you lose, you keep everything you had and still earn coins.\n" +
            "• Diamonds leave your wallet only as a gift card or a skin. They cannot be transferred, sold or cashed out.\n" +
            "• The daily spin pays coins only.\n" +
            "• Skins only change looks and sounds. A continue, undo or extra life makes that round pay coins only.\n" +
            "• Each game pays diamonds for wins up to its own daily limit. Pass and Play on one phone pays coins only.";

        public const string PrivacyText =
            "Draft. The final policy is published before release.\n\n" +
            "Tapzy stores your display name, your play history and, once you sign in, your phone number " +
            "or Google email address. It is kept on our servers (Google Firebase, in India) and is used to " +
            "run the game, prevent abuse and deliver rewards. " +
            "You can erase your data at any time with Delete my data in Profile.";

        static RectTransform Open(HubController hub, float height, out RectTransform panel)
        {
            var root = Ui.Fill(hub.PopupLayer, "Popup");
            Ui.Dim(root);
            var box = Kit.Card(root, Vector2.zero, new Vector2(960f, height));
            box.raycastTarget = true;
            panel = box.rectTransform;
            return root;
        }

        static void Close(RectTransform root) => UnityEngine.Object.Destroy(root.gameObject);

        // ---------- prize: the spin's result ----------

        public static void Prize(HubController hub, string title, string subtitle, Action closed)
        {
            var root = Open(hub, 640f, out var panel);
            Kit.Draw(panel, Icon.Coin, new Vector2(0f, 180f), 150f).gameObject.AddComponent<PopIn>();
            Ui.Label(panel, subtitle, 44, Theme.TextDim, new Vector2(0f, 60f), new Vector2(880f, 64f), bold: true, outline: false);
            Ui.Label(panel, title, 90, Theme.Coin, new Vector2(0f, -40f), new Vector2(880f, 120f), bold: true, outline: false);
            Kit.Btn(panel, "Collect", Theme.Good, new Vector2(0f, -210f), new Vector2(600f, 130f), () =>
            {
                Close(root);
                closed?.Invoke();
            }, null, 48);
        }

        // ---------- sign in with Google or a phone number ----------

        /// <summary>
        /// Turns the guest into a Google or phone account. <paramref name="signedIn"/> runs after
        /// success, for example to carry on with the redemption that asked for it.
        /// </summary>
        public static void SignIn(HubController hub, string reason, Action signedIn = null)
        {
            if (!Services.Auth.CanSignIn)
            {
                Message(hub, "Sign in", "Sign-in opens when Tapzy goes online. Your coins are safe until then.");
                return;
            }

            var root = Open(hub, 1280f, out var panel);
            Ui.Label(panel, "Sign in", 72, Theme.Text, new Vector2(0f, 530f), new Vector2(880f, 96f), bold: true);
            Ui.Label(panel, reason, 36, Theme.TextDim, new Vector2(0f, 420f), new Vector2(860f, 110f));
            var body = Ui.Node(panel, "Body", new Vector2(0f, -40f), new Vector2(960f, 800f));
            var busy = false;
            Text status = null;

            void Say(string text, bool bad) => status.SetText(text, bad ? Theme.Bad : Theme.TextDim);

            void Done(SignInReply reply)
            {
                busy = false;
                if (root == null) return; // popup closed meanwhile
                if (reply.needsCode)
                {
                    CodeStep(reply.message);
                    return;
                }
                if (!reply.ok)
                {
                    Say(reply.message, true);
                    return;
                }
                Close(root);
                Sfx.Great();
                if (reply.switchedAccount) Message(hub, "Welcome back!", "This login already had a Tapzy account, so we loaded it. Your coins and scores from that account are back.");
                else hub.Toast(reply.message);
                signedIn?.Invoke();
            }

            void PhoneStep()
            {
                Ui.Clear(body);
                Ui.Btn(body, "Continue with Google", Theme.Primary, new Vector2(0f, 300f), new Vector2(800f, 140f), () =>
                {
                    if (busy) return;
                    busy = true;
                    Say("Opening Google…", false);
                    Services.Auth.SignInWithGoogle(Done);
                }, null, 48);

                Ui.Label(body, "or use your mobile number", 34, Theme.TextDim, new Vector2(0f, 170f), new Vector2(860f, 50f));
                Ui.Label(body, "+91", 48, Theme.Text, new Vector2(-340f, 70f), new Vector2(120f, 110f), bold: true);
                var phone = Ui.Input(body, "", "10-digit number", new Vector2(70f, 70f), new Vector2(660f, 110f), null, characterLimit: 14);
                phone.contentType = InputField.ContentType.IntegerNumber;
                phone.keyboardType = TouchScreenKeyboardType.PhonePad;

                Ui.Btn(body, "Send code", Theme.Good, new Vector2(0f, -70f), new Vector2(800f, 130f), () =>
                {
                    if (busy) return;
                    var number = Auth.NormaliseIndianMobile(phone.text);
                    if (number == null)
                    {
                        Say("Enter your 10-digit mobile number.", true);
                        return;
                    }
                    busy = true;
                    Say("Sending code…", false);
                    Services.Auth.SendPhoneCode(number, Done);
                }, null, 46);

                status = Ui.Label(body, "", 34, Theme.TextDim, new Vector2(0f, -190f), new Vector2(860f, 90f));
                Ui.Label(body, "We only use your number to sign you in and send rewards. SMS rates may apply.", 28, Theme.TextDim.Alpha(0.8f),
                    new Vector2(0f, -280f), new Vector2(860f, 70f));
            }

            void CodeStep(string sentMessage)
            {
                Ui.Clear(body);
                Ui.Label(body, sentMessage, 38, Theme.Text, new Vector2(0f, 300f), new Vector2(860f, 60f));
                var code = Ui.Input(body, "", "6-digit code", new Vector2(0f, 170f), new Vector2(600f, 120f), null, characterLimit: 6);
                code.contentType = InputField.ContentType.IntegerNumber;
                code.keyboardType = TouchScreenKeyboardType.NumberPad;
                code.textComponent.alignment = TextAnchor.MiddleCenter;
                ((Text)code.placeholder).alignment = TextAnchor.MiddleCenter;

                Ui.Btn(body, "Verify", Theme.Good, new Vector2(0f, 10f), new Vector2(800f, 130f), () =>
                {
                    if (busy) return;
                    if (code.text.Length != 6)
                    {
                        Say("Enter the 6-digit code from the SMS.", true);
                        return;
                    }
                    busy = true;
                    Say("Checking…", false);
                    Services.Auth.VerifyPhoneCode(code.text, Done);
                }, null, 46);
                Ui.Btn(body, "Change number", Theme.PanelLight, new Vector2(0f, -130f), new Vector2(600f, 100f), () =>
                {
                    busy = false;
                    PhoneStep();
                }, null, 36);
                status = Ui.Label(body, "Waiting for the SMS. Some phones fill the code in by themselves.", 32, Theme.TextDim,
                    new Vector2(0f, -250f), new Vector2(860f, 90f));
            }

            PhoneStep();
            Ui.Btn(panel, "Not now", Theme.PanelLight, new Vector2(0f, -540f), new Vector2(560f, 110f), () => Close(root), null, 40);
        }

        static void SetText(this Text label, string text, Color color)
        {
            if (label == null) return;
            label.text = text;
            label.color = color;
        }

        /// <summary>Messages the server saved for the player (prizes, gift card updates), one popup each.</summary>
        public static void Notices(HubController hub)
        {
            var notices = Services.State?.notices;
            if (notices == null || notices.Count == 0) return;
            // the server already forgot them; clear our copy so a scene reload doesn't repeat them
            var list = new System.Collections.Generic.List<string>(notices);
            notices.Clear();
            foreach (var text in list) Message(hub, "News", text);
        }

        // ---------- generic ----------

        public static void Message(HubController hub, string title, string body)
        {
            var root = Open(hub, 1300f, out var panel);
            Ui.Label(panel, title, 70, Theme.Text, new Vector2(0f, 550f), new Vector2(880f, 90f), bold: true, outline: false);
            Ui.Label(panel, body, 36, Theme.TextDim, new Vector2(0f, 20f), new Vector2(840f, 900f), TextAnchor.UpperLeft);
            Kit.Btn(panel, "OK", Theme.Primary, new Vector2(0f, -540f), new Vector2(560f, 130f), () => Close(root));
        }

        public static void Confirm(HubController hub, string title, string body, string yes, Action onYes)
        {
            var root = Open(hub, 760f, out var panel);
            Ui.Label(panel, title, 64, Theme.Text, new Vector2(0f, 270f), new Vector2(880f, 84f), bold: true);
            Ui.Label(panel, body, 40, Theme.TextDim, new Vector2(0f, 110f), new Vector2(820f, 200f));
            Kit.Btn(panel, yes, Theme.Bad, new Vector2(0f, -110f), new Vector2(640f, 130f), () =>
            {
                Close(root);
                onYes?.Invoke();
            });
            Kit.Btn(panel, "Cancel", Theme.PanelLight, new Vector2(0f, -270f), new Vector2(640f, 120f), () => Close(root));
        }
    }
}
