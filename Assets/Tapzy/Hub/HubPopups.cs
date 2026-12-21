using System;
using Tapzy.Contract;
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

        // keep in step with admin/privacy.html (the full policy, hosted with the admin page)
        public const string PrivacyText =
            "Draft. The full policy is published before release.\n\n" +
            "Tapzy stores your display name, your play history and, once you sign in, your phone number " +
            "or Google email address. It is kept on our servers (Google Firebase, in India) and is used to " +
            "run the game, prevent abuse and deliver rewards. Coin packs are paid through Google Play: we " +
            "never see your card details. Ads are shown by Google AdMob, which uses your phone's advertising ID.\n\n" +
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
            Ui.Fit(Ui.Label(panel, title, 70, Theme.Text, new Vector2(0f, 550f), new Vector2(880f, 90f), bold: true, outline: false), 40);
            Ui.Label(panel, body, 36, Theme.TextDim, new Vector2(0f, 20f), new Vector2(840f, 900f), TextAnchor.UpperLeft);
            Kit.Btn(panel, "OK", Theme.Primary, new Vector2(0f, -540f), new Vector2(560f, 130f), () => Close(root));
        }

        /// <summary>
        /// The last step before diamonds leave the wallet: the card, its price, the balance after, and an
        /// "I am 18 or older" box that must be ticked before the request can be sent.
        /// </summary>
        public static void Redeem(HubController hub, GiftCard card, int diamonds, Action onRequest)
        {
            var root = Open(hub, 1040f, out var panel);
            Kit.Draw(panel, Icon.Gift, new Vector2(0f, 380f), 120f);
            Ui.Label(panel, "₹" + card.rupees + " " + card.brand, 64, Theme.Text, new Vector2(0f, 250f), new Vector2(880f, 84f), bold: true, outline: false);
            Ui.Label(panel, Ui.Coins(card.price) + " diamonds now. " + Ui.Coins(Mathf.Max(0, diamonds - card.price)) + " left after.",
                38, Theme.TextDim, new Vector2(0f, 160f), new Vector2(860f, 60f));
            Ui.Label(panel, "We review every request and send the code within 3 days. If it is not approved, your diamonds come back.",
                32, Theme.TextDim, new Vector2(0f, 70f), new Vector2(820f, 110f));

            // the 18+ box: tapping it (or its label) toggles it, and the request button waits for it
            var adult = false;
            var box = Kit.Shape(panel, Theme.Inset, new Vector2(-330f, -60f), new Vector2(76f, 76f), 16f);
            var tick = Kit.Shape(box.transform, Theme.Good, Vector2.zero, new Vector2(48f, 48f), 10f);
            tick.gameObject.SetActive(false);
            Ui.Label(panel, "I am 18 or older", 42, Theme.Text, new Vector2(60f, -60f), new Vector2(640f, 76f), TextAnchor.MiddleLeft, bold: true, outline: false);
            UnityEngine.UI.Button request = null;
            Kit.Tap(Ui.Node(panel, "AdultToggle", new Vector2(0f, -60f), new Vector2(820f, 100f)), () =>
            {
                adult = !adult;
                tick.gameObject.SetActive(adult);
                request.interactable = adult;
                Haptics.Light();
            });

            request = Kit.Btn(panel, "Request gift card", Theme.Good, new Vector2(0f, -240f), new Vector2(640f, 130f), () =>
            {
                if (!adult) return;
                Close(root);
                onRequest?.Invoke();
            });
            request.interactable = false;
            Kit.Btn(panel, "Cancel", Theme.PanelLight, new Vector2(0f, -400f), new Vector2(640f, 120f), () => Close(root));
        }

        // ---------- online lobby (GDD: Quick Match, Private Room, reconnects) ----------

        /// <summary>Runs a callback every frame while a popup is open (the search timer).</summary>
        class Ticker : MonoBehaviour
        {
            public Action<float> tick;
            void Update() => tick?.Invoke(Time.unscaledDeltaTime);
        }

        /// <summary>
        /// Quick Match: searches for a player. After 20 seconds it offers a bot instead; the match is never
        /// secretly filled with a bot pretending to be a person (GDD).
        /// </summary>
        public static void Searching(HubController hub, GameDefinition game)
        {
            var root = Open(hub, 820f, out var panel);
            Kit.Draw(panel, Icon.Globe, new Vector2(0f, 270f), 120f).gameObject.AddComponent<Pulse>();
            Ui.Label(panel, "Finding a player...", 60, Theme.Text, new Vector2(0f, 140f), new Vector2(880f, 84f), bold: true, outline: false);
            var line = Ui.Label(panel, game.title + " · online 1v1", 36, Theme.TextDim, new Vector2(0f, 60f), new Vector2(860f, 56f));
            var botBtn = Kit.Btn(panel, "Play a bot instead", Theme.Coin, new Vector2(0f, -110f), new Vector2(640f, 130f), () =>
            {
                Services.Match.CancelSearch(game.id);
                Close(root);
                hub.StartGame(game, RoundMode.VsBot(BotLevel.Medium));
            });
            botBtn.gameObject.SetActive(false);
            Kit.Btn(panel, "Cancel", Theme.PanelLight, new Vector2(0f, -280f), new Vector2(640f, 120f), () =>
            {
                Services.Match.CancelSearch(game.id);
                Close(root);
            });

            var seconds = 0f;
            root.gameObject.AddComponent<Ticker>().tick = dt =>
            {
                seconds += dt;
                line.text = game.title + " · searching " + Mathf.FloorToInt(seconds) + " s";
                if (seconds >= MatchService.OfferBotAfterSeconds && !botBtn.gameObject.activeSelf)
                {
                    botBtn.gameObject.SetActive(true);
                    line.text = "No one is free right now. Keep waiting, or play a bot.";
                }
            };
            Services.Match.QuickMatch(game.id, reply =>
            {
                if (root == null) return;
                if (reply.Matched)
                {
                    Close(root);
                    // always the match's own game (the server only rejoins the same game, but never load a mismatch)
                    Services.Match.Play(Services.Catalogue.Find(reply.match.gameId) ?? game, reply.match);
                }
                else if (reply.status == "signin" || reply.status == "offline")
                {
                    Close(root);
                    hub.Toast(reply.message);
                }
            });
        }

        /// <summary>Private Room: make a 6-digit code for a friend, or type in theirs.</summary>
        public static void Room(HubController hub, GameDefinition game)
        {
            var root = Open(hub, 1000f, out var panel);
            Ui.Label(panel, "Private Room", 64, Theme.Text, new Vector2(0f, 400f), new Vector2(880f, 84f), bold: true, outline: false);
            Ui.Label(panel, "Play " + game.title + " with a friend. Wins here pay diamonds twice a day per friend.", 34, Theme.TextDim,
                new Vector2(0f, 300f), new Vector2(840f, 100f));

            Kit.Btn(panel, "Make a room", Theme.Good, new Vector2(0f, 150f), new Vector2(640f, 130f), () =>
            {
                Close(root);
                HostRoom(hub, game);
            });

            Ui.Label(panel, "or join with a code", 34, Theme.TextDim, new Vector2(0f, 30f), new Vector2(840f, 50f));
            var code = "";
            var field = Ui.Input(panel, "", "6-digit code", new Vector2(0f, -70f), new Vector2(640f, 120f), v => code = v, null, 6);
            field.contentType = InputField.ContentType.IntegerNumber;
            field.onValueChanged.AddListener(v => code = v);
            Kit.Btn(panel, "Join", Theme.Coin, new Vector2(0f, -220f), new Vector2(640f, 120f), () =>
            {
                if ((code ?? "").Trim().Length != 6)
                {
                    hub.Toast("Room codes have 6 digits.");
                    return;
                }
                Services.Match.JoinRoom(code, reply =>
                {
                    if (!reply.Matched)
                    {
                        hub.Toast(string.IsNullOrEmpty(reply.message) ? "Could not join that room." : reply.message);
                        return;
                    }
                    Close(root);
                    var g = Services.Catalogue.Find(reply.match.gameId) ?? game;
                    Services.Match.Play(g, reply.match);
                });
            });
            Kit.Btn(panel, "Cancel", Theme.PanelLight, new Vector2(0f, -380f), new Vector2(640f, 110f), () => Close(root));
        }

        static void HostRoom(HubController hub, GameDefinition game)
        {
            var root = Open(hub, 820f, out var panel);
            Ui.Label(panel, "Your room code", 48, Theme.TextDim, new Vector2(0f, 290f), new Vector2(880f, 70f), bold: true, outline: false);
            var codeText = Ui.Label(panel, "......", 120, Theme.Coin, new Vector2(0f, 160f), new Vector2(880f, 150f), bold: true, outline: false);
            var line = Ui.Label(panel, "Making a room...", 36, Theme.TextDim, new Vector2(0f, 40f), new Vector2(840f, 60f));
            string code = null;
            Kit.Btn(panel, "Copy code", Theme.PanelLight, new Vector2(0f, -110f), new Vector2(640f, 120f), () =>
            {
                if (code == null) return;
                GUIUtility.systemCopyBuffer = code;
                hub.Toast("Code copied: send it to your friend");
            });
            Kit.Btn(panel, "Cancel", Theme.PanelLight, new Vector2(0f, -270f), new Vector2(640f, 110f), () =>
            {
                Services.Match.CancelSearch(null);
                Close(root);
            });
            Services.Match.CreateRoom(game.id, room =>
            {
                if (root == null) return;
                if (!room.ok)
                {
                    line.text = string.IsNullOrEmpty(room.message) ? "Could not make a room." : room.message;
                    return;
                }
                code = room.code;
                codeText.text = room.code.Substring(0, 3) + " " + room.code.Substring(3);
                line.text = "Waiting for your friend to type it in...";
            }, match =>
            {
                if (root == null) return;
                Close(root);
                Services.Match.Play(game, match);
            });
        }

        static readonly System.Collections.Generic.HashSet<string> offeredRejoins = new System.Collections.Generic.HashSet<string>();

        /// <summary>A match is still running on the server (the app closed or the connection dropped): back in, or leave it.</summary>
        public static void Rejoin(HubController hub, MatchInfo match)
        {
            var game = Services.Catalogue.Find(match.gameId);
            if (game == null || !offeredRejoins.Add(match.matchId)) return; // asked once per match per session, not on every hub visit
            var opponent = "";
            for (var i = 0; i < match.names.Count; i++)
                if (i != match.seat) opponent = match.names[i];
            Confirm(hub, "Match in progress", game.title + " vs " + opponent + ". A bot has been covering your turns.",
                "Rejoin", () => Services.Match.Play(game, match));
        }

        /// <summary>Offered once, after a check-in: says why before the phone's own permission prompt.</summary>
        public static void OfferReminders(HubController hub)
        {
            if (!Reminders.ShouldOffer) return;
            var root = Open(hub, 760f, out var panel);
            Ui.Label(panel, "Turn on notifications?", 64, Theme.Text, new Vector2(0f, 270f), new Vector2(880f, 84f), bold: true);
            Ui.Label(panel, "We'll tell you when your daily coins are ready, before your streak runs out, and when a friend joins your room. Reminders stay quiet at night.",
                40, Theme.TextDim, new Vector2(0f, 110f), new Vector2(820f, 200f));
            Kit.Btn(panel, "Remind me", Theme.Good, new Vector2(0f, -110f), new Vector2(640f, 130f), () =>
            {
                Close(root);
                Reminders.Ask(ok => hub.Toast(ok ? "Notifications on. Change it any time in Profile." : "No notifications. You can turn them on in Profile."));
            });
            Kit.Btn(panel, "Not now", Theme.PanelLight, new Vector2(0f, -270f), new Vector2(640f, 120f), () =>
            {
                Close(root);
                Reminders.Decline();
            });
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
