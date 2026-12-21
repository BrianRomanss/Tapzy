using System;
using HyperSpace.Push;
using UnityEngine;

namespace Tapzy.Core
{
    /// <summary>
    /// Server pushes (HyperSpace Push package, Firebase Cloud Messaging): sends this phone's push id to the server
    /// for the signed-in player, turns a tapped push into a page to open (as <see cref="Reminders"/> does for local
    /// reminders), and shows pushes marked "toast" that arrive while the game is open.
    /// The server sends: a friend joined your room, your match is waiting, gift card decisions, weekly prizes, and
    /// the admin page's messages to everyone (functions/src/push.ts).
    /// </summary>
    public static class PushLink
    {
        const string SentKey = "tapzy.push.sent";
        static bool hooked;
        static string lastPlayer;

        /// <summary>A push to show as a toast in the open game.</summary>
        public static event Action<string> Toast;

        /// <summary>Hooks up. Called once by <see cref="Services.Ensure"/>.</summary>
        public static void Start()
        {
            if (hooked) return;
            hooked = true;
            Push.Start();
            Push.IdChanged += id =>
            {
                Debug.Log("Tapzy: push id " + id); // for test messages from the Firebase console
                Send();
            };
            Services.Changed += () =>
            {
                var player = Services.State?.playerId;
                if (player == lastPlayer) return;
                lastPlayer = player; // signed in, or switched account: tell the server whose phone this is
                Send();
            };
            Push.Opened += m => Reminders.OpenPage(m.Get("open", Reminders.OpenHome));
            if (Push.LastOpened != null) Reminders.OpenPage(Push.LastOpened.Get("open", Reminders.OpenHome));
            Push.Received += m =>
            {
                if (m.Get("toast") == "1" && !string.IsNullOrEmpty(m.Title)) Toast?.Invoke(m.Title);
            };
        }

        /// <summary>The key saved after the server took this phone's id for this player, so it is sent once.</summary>
        public static string SentFor(string playerId, string pushId, bool on) => playerId + "|" + pushId + "|" + (on ? 1 : 0);

        /// <summary>Tells the server about this phone, if anything changed since the last time it said yes.</summary>
        public static void Send()
        {
            var s = Services.State;
            if (Services.Backend == null || !Services.Backend.Online || s == null || string.IsNullOrEmpty(s.playerId) || string.IsNullOrEmpty(Push.Id)) return;
            var on = Push.Enabled;
            var key = SentFor(s.playerId, Push.Id, on);
            if (PlayerPrefs.GetString(SentKey, "") == key) return;
            Services.Backend.SetPushId(Push.Id, on, ok =>
            {
                if (!ok) return; // tried again on the next launch or account change
                PlayerPrefs.SetString(SentKey, key);
                PlayerPrefs.Save();
            });
        }

        /// <summary>The Profile switch, for server pushes. Off: the server forgets this phone, then FCM unregisters it.</summary>
        public static void SetEnabled(bool on)
        {
            if (on == Push.Enabled) return;
            if (on)
            {
                Push.Enabled = true;
                Send(); // and again if registering brings a new id
                return;
            }
            var s = Services.State;
            var id = Push.Id;
            if (Services.Backend != null && Services.Backend.Online && s != null && !string.IsNullOrEmpty(id))
                Services.Backend.SetPushId(id, false, ok =>
                {
                    if (!ok) return;
                    PlayerPrefs.SetString(SentKey, SentFor(s.playerId, id, false));
                    PlayerPrefs.Save();
                });
            Push.Enabled = false;
        }
    }
}
