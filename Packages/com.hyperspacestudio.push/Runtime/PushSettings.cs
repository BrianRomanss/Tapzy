using System.Collections.Generic;
using UnityEngine;

namespace HyperSpace.Push
{
    /// <summary>
    /// The project's push settings, kept at Assets/Resources/HyperSpacePushSettings.asset (made for you the first
    /// time the editor loads the package; menu: HyperSpace Studio > Push > Settings). With no asset the defaults apply.
    /// </summary>
    public class PushSettings : ScriptableObject
    {
        public const string ResourceName = "HyperSpacePushSettings";

        [Tooltip("Register with FCM when the game starts (if the player has not switched push off).")]
        public bool registerOnStart = true;
        [Tooltip("Topics every phone with push on joins, e.g. \"all\" for messages to everyone.")]
        public List<string> topics = new List<string> { "all" };
        [Tooltip("Android: the notification channel FCM uses when a message names none. Create the channel in the game " +
                 "(the HyperSpace Notifications package does). Empty: FCM's own \"Miscellaneous\" channel.")]
        public string androidDefaultChannel = "";
        [Tooltip("Android: drawable used as the small icon when a message names none (e.g. hs_notify_small from HyperSpace Notifications). Empty: the app icon.")]
        public string androidDefaultIcon = "";

        static PushSettings cached;

        public static PushSettings Load()
        {
            if (cached != null) return cached;
            cached = Resources.Load<PushSettings>(ResourceName);
            if (cached == null) cached = CreateInstance<PushSettings>();
            return cached;
        }
    }
}
