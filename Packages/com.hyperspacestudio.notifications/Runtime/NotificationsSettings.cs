using UnityEngine;

namespace HyperSpace.Notifications
{
    /// <summary>
    /// The project's notification settings, kept at Assets/Resources/HyperSpaceNotificationsSettings.asset
    /// (made for you the first time the editor loads the package; menu: HyperSpace Studio > Notifications > Settings).
    /// With no asset the defaults below apply.
    /// </summary>
    public class NotificationsSettings : ScriptableObject
    {
        public const string ResourceName = "HyperSpaceNotificationsSettings";

        [Header("Android channel (shown in the phone's app settings)")]
        public string channelId = "reminders";
        public string channelName = "Reminders";
        public string channelDescription = "Daily rewards and other reminders";

        [Tooltip("Android small icon: a white shape on a transparent background. Empty: the app icon (Android draws it as a white silhouette).")]
        public Texture2D androidSmallIcon;
        [Tooltip("Android large icon, shown beside the text. Optional.")]
        public Texture2D androidLargeIcon;

        [Header("Behaviour")]
        [Tooltip("No notification fires in these hours (local time). One planned inside them moves to the end. Same start and end = no quiet hours.")]
        [Range(0, 23)] public int quietFromHour = 22;
        [Range(0, 23)] public int quietToHour = 9;
        [Tooltip("Planned reminders closer together than this are dropped (the earlier one wins). 0 = no limit.")]
        public int minMinutesBetween = 120;
        [Tooltip("At most this many planned reminders per calendar day. 0 = no limit.")]
        public int maxPerDay = 2;
        [Tooltip("When the game comes back to the front: cancel planned reminders (they are planned again when it leaves) and clear the ones on screen.")]
        public bool clearWhenOpened = true;
        [Tooltip("Ask for permission when the game starts. Off (better): call Notifications.RequestPermission at a good moment, e.g. after the first daily reward.")]
        public bool askPermissionOnStart;

        static NotificationsSettings cached;

        /// <summary>The project's settings, or the defaults when there is no asset.</summary>
        public static NotificationsSettings Load()
        {
            if (cached != null) return cached;
            cached = Resources.Load<NotificationsSettings>(ResourceName);
            if (cached == null) cached = CreateInstance<NotificationsSettings>();
            return cached;
        }
    }
}
